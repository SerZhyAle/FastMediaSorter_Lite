#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Text.Json
Imports System.Security.AccessControl
Imports System.Security.Principal

''' <summary>Why a settings file was refused, where the person is told more than "damaged"
''' (SETTINGS-BACKUP 2.2 rule 3).</summary>
Friend Enum SettingsDocumentFault
    TooLarge
    RepeatedKey
    NewerVersion
End Enum

''' <summary>A refusal with a <see cref="SettingsDocumentFault"/>. A <see cref="FormatException"/>, like every
''' other refusal of the document.</summary>
Friend NotInheritable Class SettingsDocumentException
    Inherits FormatException

    Friend Sub New(fault As SettingsDocumentFault, Optional key As String = "")
        MyBase.New("Refused settings document: " & fault.ToString() & ".")
        Me.Fault = fault
        Me.Key = key
    End Sub

    Friend ReadOnly Property Fault As SettingsDocumentFault
    ''' <summary>The repeated key, as the file writes it; empty for the other faults.</summary>
    Friend ReadOnly Property Key As String
End Class

''' <summary>
''' A settings file as it was read: the model it describes, which preferences it really supplies and which of
''' its keys this program does not import. Reading refuses a document that is too large, too deep, not valid
''' text, names a key twice or comes from a newer version - before anything is changed
''' (SETTINGS-BACKUP 2.2 rules 3 and 4).
''' </summary>
Friend NotInheritable Class SettingsDocument

    ''' <summary>The largest file taken. A full personal export is a few megabytes; the document records are
    ''' capped at 8 MiB of characters each, which JSON escaping can multiply.</summary>
    Friend Const MaxBytes As Integer = 64 * 1024 * 1024
    ''' <summary>The deepest nesting taken; the format itself needs two levels.</summary>
    Friend Const MaxDepth As Integer = 32
    Friend Const SchemaVersion As Integer = 1

    Private Sub New(preferences As ModernViewerPreferences, supplied As HashSet(Of String), skipped As List(Of String))
        Me.Preferences = preferences
        Me.Supplied = supplied
        Me.Skipped = skipped
    End Sub

    ''' <summary>The factory values with the file's values over them, normalized.</summary>
    Friend ReadOnly Property Preferences As ModernViewerPreferences
    ''' <summary>The names of the preferences the file gives a value to, a factory value included.</summary>
    Friend ReadOnly Property Supplied As HashSet(Of String)
    ''' <summary>Keys of the file that are not imported: unknown ones, and known ones written as null.</summary>
    Friend ReadOnly Property Skipped As IReadOnlyList(Of String)

    Friend Shared Function ReadText(path As String) As String
        Return ReadText(path, MaxBytes)
    End Function

    ''' <summary>The text of a settings file, never more than <paramref name="limit"/> bytes of it. UTF-8, or
    ''' UTF-16 with its byte order mark; a byte sequence that is not valid text throws.</summary>
    Friend Shared Function ReadText(path As String, limit As Integer) As String
        Using stream As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
            If stream.Length > limit Then Throw New SettingsDocumentException(SettingsDocumentFault.TooLarge)
            Using held As New MemoryStream()
                Dim chunk(81919) As Byte
                Do
                    Dim count As Integer = stream.Read(chunk, 0, chunk.Length)
                    If count = 0 Then Exit Do
                    ' Checked again while reading: the length asked above is not a promise.
                    If held.Length + count > limit Then Throw New SettingsDocumentException(SettingsDocumentFault.TooLarge)
                    held.Write(chunk, 0, count)
                Loop
                Return Decode(held.ToArray())
            End Using
        End Using
    End Function

    Private Shared Function Decode(bytes As Byte()) As String
        Dim text As Encoding = New UTF8Encoding(False, True)
        Dim start As Integer = 0
        If bytes.Length >= 3 AndAlso bytes(0) = &HEF AndAlso bytes(1) = &HBB AndAlso bytes(2) = &HBF Then
            start = 3
        ElseIf bytes.Length >= 2 AndAlso bytes(0) = &HFF AndAlso bytes(1) = &HFE Then
            text = New UnicodeEncoding(False, False, True)
            start = 2
        ElseIf bytes.Length >= 2 AndAlso bytes(0) = &HFE AndAlso bytes(1) = &HFF Then
            text = New UnicodeEncoding(True, False, True)
            start = 2
        End If
        Return text.GetString(bytes, start, bytes.Length - start)
    End Function

    Friend Shared Function Parse(json As String) As SettingsDocument
        Return Parse(json, MaxBytes)
    End Function

    Friend Shared Function Parse(json As String, limit As Integer) As SettingsDocument
        If json Is Nothing Then Throw New ArgumentNullException(NameOf(json))
        If json.Length > limit OrElse Encoding.UTF8.GetByteCount(json) > limit Then Throw New SettingsDocumentException(SettingsDocumentFault.TooLarge)
        Using parsed As JsonDocument = JsonDocument.Parse(json, New JsonDocumentOptions With {.MaxDepth = MaxDepth})
            Dim root As JsonElement = parsed.RootElement
            RefuseRepeatedKeys(root)
            If root.ValueKind <> JsonValueKind.Object Then Throw Unsupported()
            Dim stated As JsonElement
            Dim version As Integer
            If Not root.TryGetProperty("SchemaVersion", stated) OrElse stated.ValueKind <> JsonValueKind.Number OrElse
               Not stated.TryGetInt32(version) Then Throw Unsupported()
            If version > SchemaVersion Then Throw New SettingsDocumentException(SettingsDocumentFault.NewerVersion)
            Dim body As JsonElement
            If version <> SchemaVersion OrElse Not root.TryGetProperty("Preferences", body) OrElse
               body.ValueKind <> JsonValueKind.Object Then Throw Unsupported()

            ' A value of the wrong type or out of the number's range throws here.
            Dim model As ModernViewerPreferences = JsonSerializer.Deserialize(Of ModernViewerPreferences)(body.GetRawText())
            model.Normalize()

            Dim known As New HashSet(Of String)(ModernViewerPreferences.WritableProperties().Select(Function(item) item.Name), StringComparer.Ordinal)
            Dim supplied As New HashSet(Of String)(StringComparer.Ordinal)
            Dim skipped As New List(Of String)()
            For Each member As JsonProperty In root.EnumerateObject()
                If member.Name <> "SchemaVersion" AndAlso member.Name <> "Preferences" Then skipped.Add(member.Name)
            Next
            For Each member As JsonProperty In body.EnumerateObject()
                If known.Contains(member.Name) AndAlso member.Value.ValueKind <> JsonValueKind.Null Then
                    supplied.Add(member.Name)
                Else
                    skipped.Add(member.Name)
                End If
            Next
            Return New SettingsDocument(model, supplied, skipped)
        End Using
    End Function

    Private Shared Function Unsupported() As FormatException
        Return New FormatException("Unsupported settings document.")
    End Function

    ''' <summary>Two members of one object with the same name would leave one of the values silently lost.
    ''' Names compare as the format reads them: case-sensitive, after unescaping.</summary>
    Private Shared Sub RefuseRepeatedKeys(element As JsonElement)
        If element.ValueKind = JsonValueKind.Object Then
            Dim names As New HashSet(Of String)(StringComparer.Ordinal)
            For Each member As JsonProperty In element.EnumerateObject()
                If Not names.Add(member.Name) Then Throw New SettingsDocumentException(SettingsDocumentFault.RepeatedKey, member.Name)
                RefuseRepeatedKeys(member.Value)
            Next
        ElseIf element.ValueKind = JsonValueKind.Array Then
            For Each item As JsonElement In element.EnumerateArray()
                RefuseRepeatedKeys(item)
            Next
        End If
    End Sub

End Class

''' <summary>
''' What an imported settings file would do, worked out BEFORE anything is asked or written
''' (103, 105 L12). Both candidate results are normalized, so a preview never shows an
''' out-of-range number the live model could not take. Replace starts from the factory values,
''' Merge from the current ones; both take every preference the file supplies, a factory value
''' included, and both keep the personal records the file does not carry (SETTINGS-BACKUP 2.2
''' rule 3).
''' </summary>
Friend Module SettingsImportPlan

    ''' <summary>The most characters of a value or a key one preview line shows.</summary>
    Friend Const ShownLimit As Integer = 60

    Friend NotInheritable Class Plan
        ''' <summary>current -> replaced: what "replace" changes.</summary>
        Friend ReadOnly Property ReplaceChanges As List(Of String)
        ''' <summary>current -> merged: what "merge" changes.</summary>
        Friend ReadOnly Property MergeChanges As List(Of String)
        ''' <summary>The model "replace" would apply (normalized).</summary>
        Friend ReadOnly Property Replaced As ModernViewerPreferences
        ''' <summary>The model "merge" would apply (normalized).</summary>
        Friend ReadOnly Property Merged As ModernViewerPreferences
        ''' <summary>Keys of the file that are not imported.</summary>
        Friend ReadOnly Property Skipped As IReadOnlyList(Of String)

        Friend Sub New(replaceChanges As List(Of String), mergeChanges As List(Of String),
                       replaced As ModernViewerPreferences, merged As ModernViewerPreferences, skipped As IReadOnlyList(Of String))
            Me.ReplaceChanges = replaceChanges
            Me.MergeChanges = mergeChanges
            Me.Replaced = replaced
            Me.Merged = merged
            Me.Skipped = skipped
        End Sub
    End Class

    Friend Function Build(current As ModernViewerPreferences, document As SettingsDocument) As Plan
        ' Compared against the NORMALIZED current profile (a clone: the live one is not touched), so a
        ' difference listed here is a real one and not a stored value that normalization would move.
        Dim baseline As ModernViewerPreferences = Clone(current)
        baseline.Normalize()
        Dim replaced As ModernViewerPreferences = ReplaceWith(baseline, document)
        Dim merged As ModernViewerPreferences = Merge(baseline, document)
        Return New Plan(Describe(baseline, replaced), Describe(baseline, merged), replaced, merged, document.Skipped)
    End Function

    Friend Function ReplaceWith(current As ModernViewerPreferences, document As SettingsDocument) As ModernViewerPreferences
        Return Overlay(New ModernViewerPreferences(), current, document)
    End Function

    Friend Function Merge(current As ModernViewerPreferences, document As SettingsDocument) As ModernViewerPreferences
        Return Overlay(Clone(current), current, document)
    End Function

    ''' <summary>Puts what the document supplies over <paramref name="target"/>. A personal record the document
    ''' does not carry - absent, or blank as a shareable export writes it - stays as <paramref name="current"/>
    ''' has it: no import erases data the file never held.</summary>
    Private Function Overlay(target As ModernViewerPreferences, current As ModernViewerPreferences,
                             document As SettingsDocument) As ModernViewerPreferences
        Dim blank As New ModernViewerPreferences()
        For Each prop As Reflection.PropertyInfo In ModernViewerPreferences.WritableProperties()
            Dim personal As Boolean = ModernViewerPreferences.PersonalDataNames.Contains(prop.Name)
            Dim carried As Boolean = document.Supplied.Contains(prop.Name) AndAlso
                Not (personal AndAlso Equals(prop.GetValue(document.Preferences), prop.GetValue(blank)))
            If carried Then
                prop.SetValue(target, prop.GetValue(document.Preferences))
            ElseIf personal Then
                prop.SetValue(target, prop.GetValue(current))
            End If
        Next
        target.Normalize()
        Return target
    End Function

    Friend Function Clone(source As ModernViewerPreferences) As ModernViewerPreferences
        Dim copy As New ModernViewerPreferences()
        For Each prop As Reflection.PropertyInfo In ModernViewerPreferences.WritableProperties()
            prop.SetValue(copy, prop.GetValue(source))
        Next
        Return copy
    End Function

    Friend Function Describe(current As ModernViewerPreferences, after As ModernViewerPreferences) As List(Of String)
        Dim changes As New List(Of String)()
        For Each prop As Reflection.PropertyInfo In ModernViewerPreferences.WritableProperties()
            Dim before As Object = prop.GetValue(current)
            Dim updated As Object = prop.GetValue(after)
            If Equals(before, updated) Then Continue For
            changes.Add(prop.Name & ": " & Shown(Convert.ToString(before)) & " -> " & Shown(Convert.ToString(updated)))
        Next
        Return changes
    End Function

    ''' <summary>A value or a key from a file, made safe for one preview line: no line breaks, control or
    ''' direction characters, and cut at <see cref="ShownLimit"/>.</summary>
    Friend Function Shown(text As String) As String
        Dim source As String = If(text, "")
        Dim length As Integer = Math.Min(source.Length, ShownLimit)
        If length < source.Length AndAlso Char.IsHighSurrogate(source(length - 1)) Then length -= 1
        Dim line As String = New String(source.Take(length).Select(
            Function(c) If(Char.IsControl(c) OrElse Char.GetUnicodeCategory(c) = Globalization.UnicodeCategory.Format, " "c, c)).ToArray())
        Return If(length < source.Length, line & "..", line)
    End Function

End Module

''' <summary>
''' The pre-import rollback copy of the CURRENT profile (057.S14-3). It holds folder paths and
''' video positions, so it lives only in the app-private folder - never beside the file being
''' imported, and never in a shared TEMP: if private storage is unavailable the import does not
''' happen. A file is created exclusively (an earlier backup is never overwritten), flushed, read
''' back and compared before the import may change anything. Only a file this call created is
''' ever deleted. Retention is deliberately not decided here (Q105-1): nothing is expired.
''' </summary>
Friend Module SettingsImportBackupStore

    Friend Const MaxNameAttempts As Integer = 3

    Friend Function DefaultDirectory() As String
        Return Path.Combine(AppPaths.LocalAppDataRoot(), "settings-backups")
    End Function

    ''' <summary>Creates the backup and returns its full path. Throws (and leaves no partial file
    ''' of its own) when it cannot be created, written, flushed or read back identical.</summary>
    Friend Function Create(current As ModernViewerPreferences, directory As String,
                           Optional openNew As Func(Of String, Stream) = Nothing,
                           Optional readAll As Func(Of String, String) = Nothing,
                           Optional nextName As Func(Of String) = Nothing,
                           Optional protectDirectory As Action(Of String) = Nothing) As String
        If current Is Nothing Then Throw New ArgumentNullException(NameOf(current))
        If String.IsNullOrEmpty(directory) Then Throw New ArgumentException("No backup directory.", NameOf(directory))

        Dim open As Func(Of String, Stream) = If(openNew, AddressOf OpenExclusive)
        Dim read As Func(Of String, String) = If(readAll, Function(path As String) SettingsDocument.ReadText(path))

        Dim protect As Action(Of String) = If(protectDirectory, AddressOf EnsurePrivateDirectory)
        protect(directory)
        ' ExportJson normalizes its receiver. Snapshot a clone so even a later write,
        ' flush or read-back failure cannot change the live preferences.
        Dim expected As String = SettingsImportPlan.Clone(current).ExportJson(includePersonalData:=True)
        Dim timestamp As String = DateTime.Now.ToString("yyyyMMdd-HHmmss", Globalization.CultureInfo.InvariantCulture)
        Dim name As Func(Of String) = If(nextName, Function() "settings-backup-" & timestamp & "-" & Guid.NewGuid().ToString("N") & ".fms-settings.json")

        Dim created As String = Nothing
        Dim stream As Stream = Nothing
        For attempt As Integer = 1 To MaxNameAttempts
            Dim leaf As String = name()
            If String.IsNullOrEmpty(leaf) OrElse Path.GetFileName(leaf) <> leaf Then Throw New IOException("Invalid backup name.")
            Dim candidate As String = Path.Combine(directory, leaf)
            Try
                stream = open(candidate)
                created = candidate
                Exit For
            Catch ex As IOException When File.Exists(candidate)
                ' The name was taken by someone else: never overwritten, try another.
            End Try
        Next
        If created Is Nothing Then Throw New IOException("A backup file name could not be reserved.")

        Try
            Using stream
                Dim bytes As Byte() = New UTF8Encoding(False).GetBytes(expected)
                stream.Write(bytes, 0, bytes.Length)
                stream.Flush()
                If TypeOf stream Is FileStream Then DirectCast(stream, FileStream).Flush(True)
            End Using

            ' Read back and compare: a backup that cannot be restored is worse than none.
            Dim restored As ModernViewerPreferences = ModernViewerPreferences.FromJson(read(created))
            If Not String.Equals(restored.ExportJson(includePersonalData:=True), expected, StringComparison.Ordinal) Then
                Throw New IOException("The backup does not read back identical to the profile.")
            End If
            Return created
        Catch
            Try
                If File.Exists(created) Then File.Delete(created)
            Catch
            End Try
            Throw
        End Try
    End Function

    Friend Function OpenExclusive(path As String) As Stream
        Using identity As WindowsIdentity = WindowsIdentity.GetCurrent()
            Dim owner As SecurityIdentifier = identity.User
            If owner Is Nothing Then Throw New UnauthorizedAccessException("No backup owner.")
            Dim security As New FileSecurity()
            security.SetAccessRuleProtection(True, False)
            security.AddAccessRule(New FileSystemAccessRule(owner, FileSystemRights.FullControl, AccessControlType.Allow))
            Return FileSystemAclExtensions.Create(New FileInfo(path), FileMode.CreateNew,
                FileSystemRights.WriteData Or FileSystemRights.ReadData Or FileSystemRights.ReadAttributes Or FileSystemRights.Synchronize,
                FileShare.None, 4096, FileOptions.None, security)
        End Using
    End Function

    ''' <summary>Protect before writing personal data; refuse existing permissive or redirected
    ''' directories rather than modifying their owners' access policy.</summary>
    Friend Sub EnsurePrivateDirectory(path As String)
        Dim fullPath As String = System.IO.Path.GetFullPath(path)
        Dim root As String = System.IO.Path.GetPathRoot(fullPath)
        Dim format As String = New DriveInfo(root).DriveFormat
        If Not String.Equals(format, "NTFS", StringComparison.OrdinalIgnoreCase) AndAlso
           Not String.Equals(format, "ReFS", StringComparison.OrdinalIgnoreCase) Then
            Throw New IOException("Private backups require a filesystem with Windows access controls.")
        End If
        Using identity As WindowsIdentity = WindowsIdentity.GetCurrent()
            Dim owner As SecurityIdentifier = identity.User
            If owner Is Nothing Then Throw New UnauthorizedAccessException("No backup owner.")
            Dim systemSid As New SecurityIdentifier(WellKnownSidType.LocalSystemSid, Nothing)
            If Not System.IO.Directory.Exists(fullPath) Then
                Dim security As New DirectorySecurity()
                security.SetAccessRuleProtection(True, False)
                Dim inherit As InheritanceFlags = InheritanceFlags.ContainerInherit Or InheritanceFlags.ObjectInherit
                security.AddAccessRule(New FileSystemAccessRule(owner, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow))
                security.AddAccessRule(New FileSystemAccessRule(systemSid, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow))
                FileSystemAclExtensions.Create(New DirectoryInfo(fullPath), security)
            End If
            If (File.GetAttributes(fullPath) And FileAttributes.ReparsePoint) <> 0 Then Throw New IOException("The backup directory is redirected.")
            Dim actual As DirectorySecurity = New DirectoryInfo(fullPath).GetAccessControl(AccessControlSections.Access)
            If Not actual.AreAccessRulesProtected Then Throw New UnauthorizedAccessException("The backup directory is not private.")
            Dim ownerAllowed As Boolean = False
            For Each rule As FileSystemAccessRule In actual.GetAccessRules(True, True, GetType(SecurityIdentifier))
                If rule.AccessControlType <> AccessControlType.Allow Then Continue For
                If Not rule.IdentityReference.Equals(owner) AndAlso Not rule.IdentityReference.Equals(systemSid) Then
                    Throw New UnauthorizedAccessException("The backup directory grants access to another account.")
                End If
                If rule.IdentityReference.Equals(owner) Then ownerAllowed = True
            Next
            If Not ownerAllowed Then Throw New UnauthorizedAccessException("The backup owner has no access.")
        End Using
    End Sub

    ''' <summary>Restores through the ordinary validated import, never a registry or file swap.</summary>
    Friend Function Restore(backupPath As String) As ModernViewerPreferences
        Return ModernViewerPreferences.FromJson(SettingsDocument.ReadText(backupPath))
    End Function

End Module
#End If
