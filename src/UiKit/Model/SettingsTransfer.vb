Imports System.Collections.ObjectModel
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports Sza.UiKit.Host

Namespace Model

    ''' <summary>How a row's value is written in a settings file.</summary>
    Friend Enum TransferKind
        Flag = 0       ' true / false
        Text = 1       ' a string
        Whole = 2      ' a whole number (Integer or Integer?)
        Number = 3     ' a decimal number
    End Enum

    ''' <summary>What a row made of a value read from a file: refused, taken as it is, or taken at the nearest allowed value.</summary>
    Friend NotInheritable Class TransferFitResult
        Friend Sub New(ok As Boolean, value As Object, note As String)
            Me.Ok = ok
            Me.Value = value
            Me.Note = note
        End Sub

        Friend ReadOnly Property Ok As Boolean
        Friend ReadOnly Property Value As Object
        Friend ReadOnly Property Note As String
    End Class

    ''' <summary>The untyped handle a row gives to the export and the import: read, write, default, compare, check.</summary>
    Friend NotInheritable Class TransferAdapter

        Private ReadOnly _read As Func(Of Object)
        Private ReadOnly _write As Action(Of Object)
        Private ReadOnly _default As Func(Of Object)
        Private ReadOnly _same As Func(Of Object, Object, Boolean)
        Private ReadOnly _fit As Func(Of Object, TransferFitResult)
        Private ReadOnly _show As Func(Of Object, IKitResetStrings, String)

        Friend Sub New(row As SettingBase, kind As TransferKind, allowsNothing As Boolean,
                       read As Func(Of Object), write As Action(Of Object), defaultValue As Func(Of Object),
                       same As Func(Of Object, Object, Boolean), fit As Func(Of Object, TransferFitResult),
                       show As Func(Of Object, IKitResetStrings, String))
            Me.Row = row
            Me.Kind = kind
            Me.AllowsNothing = allowsNothing
            _read = read
            _write = write
            _default = defaultValue
            _same = same
            _fit = fit
            _show = show
        End Sub

        Friend ReadOnly Property Row As SettingBase
        Friend ReadOnly Property Kind As TransferKind
        Friend ReadOnly Property AllowsNothing As Boolean
        Friend ReadOnly Property HasDefault As Boolean
            Get
                Return _default IsNot Nothing
            End Get
        End Property

        Friend Function ReadValue() As Object
            Return _read.Invoke()
        End Function

        Friend Sub WriteValue(value As Object)
            _write.Invoke(value)
        End Sub

        Friend Function DefaultValue() As Object
            Return _default.Invoke()
        End Function

        Friend Function Same(a As Object, b As Object) As Boolean
            Return _same.Invoke(a, b)
        End Function

        Friend Function Fit(value As Object) As TransferFitResult
            Return _fit.Invoke(value)
        End Function

        Friend Function Show(value As Object, words As IKitResetStrings) As String
            Return _show.Invoke(value, words)
        End Function
    End Class

    ''' <summary>One page of the host's settings as a settings file knows it: the stable id it is stored under, the title the
    ''' person sees in the preview, and the page itself.</summary>
    Public NotInheritable Class TransferPart

        Public Sub New(id As String, title As String, page As SettingsPage)
            If String.IsNullOrEmpty(id) Then Throw New ArgumentException("A part needs an id.", NameOf(id))
            If page Is Nothing Then Throw New ArgumentNullException(NameOf(page))
            Me.Id = id
            Me.Title = If(title, id)
            Me.Page = page
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Title As String
        Public ReadOnly Property Page As SettingsPage
    End Class

    ''' <summary>The rows of a page that take part in a settings file, in the drawn order.</summary>
    Friend NotInheritable Class TransferRows

        Private Sub New()
        End Sub

        Friend Shared Function ForPart(part As TransferPart, installed As IInstalledParts) As List(Of TransferAdapter)
            Dim result As New List(Of TransferAdapter)()
            Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
            For Each group As SettingGroup In ModelWalk.Groups(part.Page)
                If ModelWalk.StateOf(group, installed).State <> PartState.Ready Then Continue For
                For Each row As SettingBase In ModelWalk.Rows(group)
                    If row Is Nothing OrElse String.IsNullOrEmpty(row.Id) Then Continue For
                    If ModelWalk.StateOf(row, installed).State <> PartState.Ready Then Continue For
                    Dim adapter As TransferAdapter = Nothing
                    Try
                        adapter = row.TransferAdapter()
                    Catch
                    End Try
                    If adapter Is Nothing OrElse Not seen.Add(row.Id) Then Continue For
                    result.Add(adapter)
                Next
            Next
            Return result
        End Function
    End Class

    ''' <summary>Why a settings file was refused as a whole; nothing was changed.</summary>
    Public Enum SettingsDocumentFault
        Unreadable = 0      ' the file could not be read
        TooLarge = 1        ' over 1 MiB
        NotUtf8 = 2         ' bytes that are not UTF-8
        Malformed = 3       ' not JSON
        TooDeep = 4         ' nesting over 8 levels
        DuplicateKey = 5    ' a name twice in one object
        NotObject = 6       ' the root is not an object
        WrongFormat = 7     ' not a "sza-settings-backup" file
        NewerVersion = 8    ' written by a newer major version
        Incomplete = 9      ' a required field is missing or of the wrong type
    End Enum

    Public NotInheritable Class SettingsDocumentException
        Inherits Exception

        Friend Sub New(fault As SettingsDocumentFault, Optional detail As String = "")
            MyBase.New("Settings file refused: " & fault.ToString())
            Me.Fault = fault
            Me.Detail = If(detail, "")
        End Sub

        Public ReadOnly Property Fault As SettingsDocumentFault
        ''' <summary>The key or limit the refusal is about, else empty.</summary>
        Public ReadOnly Property Detail As String
    End Class

    Public Enum SkipReason
        OtherProduct = 0     ' a subtree of another product
        UnknownSetting = 1   ' a key of "settings" this program does not carry
        UnknownPart = 2      ' a page the program does not have
        UnknownRow = 3       ' a row the page does not have (or does not share)
        BadValue = 4         ' a value of the wrong type or one the row does not offer; the local value stays
        Clamped = 5          ' a number outside the allowed range, taken at the nearest end
    End Enum

    ''' <summary>One thing of a file that is not taken as written, to be told in the preview.</summary>
    Public NotInheritable Class SkippedItem

        Friend Sub New(reason As SkipReason, subject As String)
            Me.Reason = reason
            Me.Subject = If(subject, "")
        End Sub

        Public ReadOnly Property Reason As SkipReason
        ''' <summary>What it is about: a product id, a key, "part/row".</summary>
        Public ReadOnly Property Subject As String
    End Class

    ''' <summary>A settings file read and checked as a whole. SETTINGS-BACKUP 0.2 rule 3: UTF-8 with or without a BOM, at
    ''' most 1 MiB, nesting at most 8 (the root is 1), no repeated name in an object, an object root, "format" =
    ''' "sza-settings-backup", "version.major" at most 1, "settings" an object. Anything else wrong refuses the whole file
    ''' before anything is read from it. Unknown producers, unknown keys and other products' subtrees are skipped and told.</summary>
    Public NotInheritable Class SettingsDocument

        Public Const FormatId As String = "sza-settings-backup"
        Public Const MajorVersion As Integer = 1
        Public Const MinorVersion As Integer = 0
        Public Const MaxBytes As Integer = 1048576
        Public Const MaxDepth As Integer = 8

        Private ReadOnly _parts As New Dictionary(Of String, Dictionary(Of String, JsonElement))(StringComparer.Ordinal)
        Private ReadOnly _skipped As New List(Of SkippedItem)()

        Private Sub New()
        End Sub

        Public Property Producer As String = ""
        Public Property ExportedAt As String = ""
        Public Property Minor As Integer

        Public ReadOnly Property Skipped As IReadOnlyList(Of SkippedItem)
            Get
                Return _skipped
            End Get
        End Property

        Friend ReadOnly Property Parts As Dictionary(Of String, Dictionary(Of String, JsonElement))
            Get
                Return _parts
            End Get
        End Property

        ''' <summary>Reads a file; <paramref name="ownProducer"/> picks the subtree of "extensions" that is this program's.</summary>
        Public Shared Function ReadFile(path As String, ownProducer As String) As SettingsDocument
            Dim bytes As Byte()
            Try
                Dim info As New FileInfo(path)
                If info.Length > MaxBytes Then Throw New SettingsDocumentException(SettingsDocumentFault.TooLarge, CStr(MaxBytes))
                bytes = File.ReadAllBytes(path)
            Catch ex As SettingsDocumentException
                Throw
            Catch ex As Exception
                Throw New SettingsDocumentException(SettingsDocumentFault.Unreadable)
            End Try
            Return Parse(bytes, ownProducer)
        End Function

        Public Shared Function Parse(bytes As Byte(), ownProducer As String) As SettingsDocument
            If bytes Is Nothing Then Throw New SettingsDocumentException(SettingsDocumentFault.Malformed)
            If bytes.Length > MaxBytes Then Throw New SettingsDocumentException(SettingsDocumentFault.TooLarge, CStr(MaxBytes))

            Dim start As Integer = 0
            If bytes.Length >= 3 AndAlso bytes(0) = &HEF AndAlso bytes(1) = &HBB AndAlso bytes(2) = &HBF Then start = 3
            Dim body As Byte() = bytes
            If start > 0 Then
                body = New Byte(bytes.Length - start - 1) {}
                Buffer.BlockCopy(bytes, start, body, 0, body.Length)
            End If

            Try
                Call New UTF8Encoding(False, True).GetString(body)
            Catch ex As ArgumentException
                Throw New SettingsDocumentException(SettingsDocumentFault.NotUtf8)
            End Try

            Dim doc As JsonDocument = Nothing
            Try
                doc = JsonDocument.Parse(body, New JsonDocumentOptions With {.MaxDepth = 128})
            Catch ex As JsonException
                Throw New SettingsDocumentException(SettingsDocumentFault.Malformed)
            End Try

            Using doc
                Scan(doc.RootElement, 1)
                Return Read(doc.RootElement, ownProducer)
            End Using
        End Function

        ''' <summary>Walks the whole tree for the two refusals the parser does not make: nesting over <see cref="MaxDepth"/> (the
        ''' root is 1) and a name repeated in one object (the parser keeps both and enumerates both).</summary>
        Private Shared Sub Scan(element As JsonElement, depth As Integer)
            Select Case element.ValueKind
                Case JsonValueKind.Object
                    If depth > MaxDepth Then Throw New SettingsDocumentException(SettingsDocumentFault.TooDeep, CStr(MaxDepth))
                    Dim names As New HashSet(Of String)(StringComparer.Ordinal)
                    For Each member As JsonProperty In element.EnumerateObject()
                        If Not names.Add(member.Name) Then
                            Throw New SettingsDocumentException(SettingsDocumentFault.DuplicateKey, Shown(member.Name))
                        End If
                        Scan(member.Value, depth + 1)
                    Next
                Case JsonValueKind.Array
                    If depth > MaxDepth Then Throw New SettingsDocumentException(SettingsDocumentFault.TooDeep, CStr(MaxDepth))
                    For Each item As JsonElement In element.EnumerateArray()
                        Scan(item, depth + 1)
                    Next
            End Select
        End Sub

        Private Shared Function Read(root As JsonElement, ownProducer As String) As SettingsDocument
            If root.ValueKind <> JsonValueKind.Object Then Throw New SettingsDocumentException(SettingsDocumentFault.NotObject)

            Dim format As JsonElement
            If Not root.TryGetProperty("format", format) OrElse format.ValueKind <> JsonValueKind.String Then
                Throw New SettingsDocumentException(SettingsDocumentFault.WrongFormat)
            End If
            If Not String.Equals(format.GetString(), FormatId, StringComparison.Ordinal) Then
                Throw New SettingsDocumentException(SettingsDocumentFault.WrongFormat, format.GetString())
            End If

            Dim version As JsonElement
            If Not root.TryGetProperty("version", version) OrElse version.ValueKind <> JsonValueKind.Object Then
                Throw New SettingsDocumentException(SettingsDocumentFault.Incomplete, "version")
            End If
            Dim major As JsonElement
            Dim majorValue As Integer
            If Not version.TryGetProperty("major", major) OrElse major.ValueKind <> JsonValueKind.Number OrElse
               Not major.TryGetInt32(majorValue) OrElse majorValue < 1 Then
                Throw New SettingsDocumentException(SettingsDocumentFault.Incomplete, "version.major")
            End If
            If majorValue > MajorVersion Then
                Throw New SettingsDocumentException(SettingsDocumentFault.NewerVersion, CStr(majorValue))
            End If

            Dim settings As JsonElement
            If Not root.TryGetProperty("settings", settings) OrElse settings.ValueKind <> JsonValueKind.Object Then
                Throw New SettingsDocumentException(SettingsDocumentFault.Incomplete, "settings")
            End If

            Dim result As New SettingsDocument()
            Dim minor As JsonElement
            Dim minorValue As Integer
            If version.TryGetProperty("minor", minor) AndAlso minor.ValueKind = JsonValueKind.Number AndAlso
               minor.TryGetInt32(minorValue) Then result.Minor = minorValue

            Dim text As JsonElement
            If root.TryGetProperty("producer", text) AndAlso text.ValueKind = JsonValueKind.String Then
                result.Producer = Shown(text.GetString())
            End If
            If root.TryGetProperty("exportedAt", text) AndAlso text.ValueKind = JsonValueKind.String Then
                result.ExportedAt = Shown(text.GetString())
            End If

            ' the kit carries no key of the shared registry: every one of them is told and left alone
            For Each member As JsonProperty In settings.EnumerateObject()
                result._skipped.Add(New SkippedItem(SkipReason.UnknownSetting, "settings." & Shown(member.Name)))
            Next

            Dim extensions As JsonElement
            If root.TryGetProperty("extensions", extensions) AndAlso extensions.ValueKind = JsonValueKind.Object Then
                For Each product As JsonProperty In extensions.EnumerateObject()
                    If String.Equals(product.Name, ownProducer, StringComparison.Ordinal) Then
                        result.ReadOwn(product.Value)
                    Else
                        result._skipped.Add(New SkippedItem(SkipReason.OtherProduct, Shown(product.Name)))
                    End If
                Next
            End If
            Return result
        End Function

        Private Sub ReadOwn(own As JsonElement)
            If own.ValueKind <> JsonValueKind.Object Then
                _skipped.Add(New SkippedItem(SkipReason.BadValue, "extensions"))
                Return
            End If
            For Each part As JsonProperty In own.EnumerateObject()
                If part.Value.ValueKind <> JsonValueKind.Object Then
                    _skipped.Add(New SkippedItem(SkipReason.BadValue, Shown(part.Name)))
                    Continue For
                End If
                Dim rows As New Dictionary(Of String, JsonElement)(StringComparer.Ordinal)
                For Each row As JsonProperty In part.Value.EnumerateObject()
                    rows(row.Name) = row.Value.Clone()
                Next
                _parts(part.Name) = rows
            Next
        End Sub

        ''' <summary>A name or text from a file, made safe to show: control and format characters become spaces, the length is cut.</summary>
        Friend Shared Function Shown(text As String) As String
            If text Is Nothing Then Return ""
            Dim sb As New StringBuilder(Math.Min(text.Length, 64))
            For Each c As Char In text
                If sb.Length >= 64 Then
                    sb.Append("..")
                    Exit For
                End If
                Dim category As UnicodeCategory = Char.GetUnicodeCategory(c)
                sb.Append(If(Char.IsControl(c) OrElse category = UnicodeCategory.Format, " "c, c))
            Next
            Return sb.ToString()
        End Function
    End Class

    ''' <summary>"Export all settings": the rows of the host's pages that are declared <see cref="SettingBase.Portable"/>,
    ''' written as the shared "sza-settings-backup" envelope (SETTINGS-BACKUP 0.2) under <c>extensions.&lt;producer&gt;</c>,
    ''' page by page. Window positions, program copies, caches, histories and passwords are never declared, so never written.</summary>
    Public NotInheritable Class SettingsExport

        ''' <summary>The categories the file never carries; informational, the reader keeps its own allowlist.</summary>
        Public Shared ReadOnly ExcludedCategories As String() = {
            "credentials", "passwords", "pins", "tokens", "privateKeys", "deviceKeys", "serverConnections",
            "secretUrls", "localPaths", "folderHandles", "history", "trash", "installState",
            "windowPlacement", "caches", "programCopies"
        }

        Private Sub New()
        End Sub

        ''' <summary>How many rows an export would write.</summary>
        Public Shared Function Count(parts As IReadOnlyList(Of TransferPart), installed As IInstalledParts) As Integer
            Dim total As Integer = 0
            If parts Is Nothing Then Return 0
            For Each part As TransferPart In parts
                total += TransferRows.ForPart(part, installed).Count
            Next
            Return total
        End Function

        ''' <summary>The file text (UTF-8 once written, with no BOM).</summary>
        Public Shared Function Write(parts As IReadOnlyList(Of TransferPart), producer As String, installed As IInstalledParts,
                                     Optional exportedAtUtc As DateTime? = Nothing) As String
            If String.IsNullOrEmpty(producer) Then Throw New ArgumentException("A producer id is required.", NameOf(producer))
            Dim stamp As DateTime = If(exportedAtUtc.HasValue, exportedAtUtc.Value.ToUniversalTime(), DateTime.UtcNow)

            Using buffer As New MemoryStream()
                Using writer As New Utf8JsonWriter(buffer, New JsonWriterOptions With {.Indented = True})
                    writer.WriteStartObject()
                    writer.WriteString("format", SettingsDocument.FormatId)
                    writer.WriteStartObject("version")
                    writer.WriteNumber("major", SettingsDocument.MajorVersion)
                    writer.WriteNumber("minor", SettingsDocument.MinorVersion)
                    writer.WriteEndObject()
                    writer.WriteString("producer", producer)
                    writer.WriteString("exportedAt", stamp.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture))
                    writer.WriteStartArray("excludedCategories")
                    For Each category As String In ExcludedCategories
                        writer.WriteStringValue(category)
                    Next
                    writer.WriteEndArray()

                    writer.WriteStartObject("settings")
                    writer.WriteEndObject()

                    writer.WriteStartObject("extensions")
                    writer.WriteStartObject(producer)
                    If parts IsNot Nothing Then
                        For Each part As TransferPart In parts
                            WritePart(writer, part, installed)
                        Next
                    End If
                    writer.WriteEndObject()
                    writer.WriteEndObject()
                    writer.WriteEndObject()
                End Using
                Return Encoding.UTF8.GetString(buffer.ToArray())
            End Using
        End Function

        Private Shared Sub WritePart(writer As Utf8JsonWriter, part As TransferPart, installed As IInstalledParts)
            Dim rows As List(Of TransferAdapter) = TransferRows.ForPart(part, installed)
            If rows.Count = 0 Then Return
            writer.WriteStartObject(part.Id)
            For Each adapter As TransferAdapter In rows
                Dim value As Object = Nothing
                Try
                    value = adapter.ReadValue()
                Catch
                    Continue For
                End Try
                writer.WritePropertyName(adapter.Row.Id)
                Select Case adapter.Kind
                    Case TransferKind.Flag
                        writer.WriteBooleanValue(CBool(value))
                    Case TransferKind.Text
                        writer.WriteStringValue(If(CStr(value), ""))
                    Case TransferKind.Whole
                        If value Is Nothing Then writer.WriteNullValue() Else writer.WriteNumberValue(CInt(value))
                    Case Else
                        writer.WriteNumberValue(CDec(value))
                End Select
            Next
            writer.WriteEndObject()
        End Sub

        ''' <summary>The bytes to put in the file: UTF-8, no BOM.</summary>
        Public Shared Function Bytes(text As String) As Byte()
            Return New UTF8Encoding(False).GetBytes(If(text, ""))
        End Function
    End Class

    Public Enum TransferMode
        ''' <summary>What the file does not mention stays as it is.</summary>
        Merge = 0
        ''' <summary>What the file does not mention (or holds unusably) returns to its stated default.</summary>
        Replace = 1
    End Enum

    ''' <summary>One row an import would write.</summary>
    Public NotInheritable Class TransferChange

        Friend Sub New(part As TransferPart, adapter As TransferAdapter, current As Object, value As Object,
                       currentText As String, newText As String, replaceOnly As Boolean)
            Me.Part = part
            Me.Adapter = adapter
            Me.Current = current
            Me.Value = value
            Me.CurrentText = currentText
            Me.NewText = newText
            Me.ReplaceOnly = replaceOnly
        End Sub

        Friend ReadOnly Property Part As TransferPart
        Friend ReadOnly Property Adapter As TransferAdapter
        Friend ReadOnly Property Current As Object
        Friend ReadOnly Property Value As Object
        Public ReadOnly Property PartId As String
            Get
                Return Part.Id
            End Get
        End Property
        Public ReadOnly Property RowId As String
            Get
                Return Adapter.Row.Id
            End Get
        End Property
        Public ReadOnly Property Caption As String
            Get
                Return Adapter.Row.Caption
            End Get
        End Property
        Public ReadOnly Property CurrentText As String
        Public ReadOnly Property NewText As String
        ''' <summary>True = only a Replace writes it: the file does not hold the row (or holds it unusably) and the row is
        ''' away from its default.</summary>
        Public ReadOnly Property ReplaceOnly As Boolean
    End Class

    ''' <summary>A page that the file speaks of and an import would change.</summary>
    Public NotInheritable Class TransferPartInfo

        Friend Sub New(id As String, title As String, mergeCount As Integer, replaceOnlyCount As Integer)
            Me.Id = id
            Me.Title = title
            Me.MergeCount = mergeCount
            Me.ReplaceOnlyCount = replaceOnlyCount
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Title As String
        ''' <summary>The rows a Merge writes on this page.</summary>
        Public ReadOnly Property MergeCount As Integer
        ''' <summary>The rows only a Replace writes on this page, over those of a Merge.</summary>
        Public ReadOnly Property ReplaceOnlyCount As Integer

        Public Function CountFor(mode As TransferMode) As Integer
            Return If(mode = TransferMode.Replace, MergeCount + ReplaceOnlyCount, MergeCount)
        End Function
    End Class

    ''' <summary>The preview of an import, built before anything is written: what each page would change, and what of the
    ''' file is left alone and why.</summary>
    Public NotInheritable Class SettingsImportPlan

        Private ReadOnly _document As SettingsDocument
        Private ReadOnly _changes As List(Of TransferChange)
        Private ReadOnly _parts As List(Of TransferPartInfo)
        Private ReadOnly _skipped As List(Of SkippedItem)

        Private Sub New(document As SettingsDocument, changes As List(Of TransferChange),
                        parts As List(Of TransferPartInfo), skipped As List(Of SkippedItem))
            _document = document
            _changes = changes
            _parts = parts
            _skipped = skipped
        End Sub

        Public ReadOnly Property Producer As String
            Get
                Return _document.Producer
            End Get
        End Property

        Public ReadOnly Property ExportedAt As String
            Get
                Return _document.ExportedAt
            End Get
        End Property

        ''' <summary>Every change of every mode, in the drawn order.</summary>
        Public ReadOnly Property Changes As IReadOnlyList(Of TransferChange)
            Get
                Return _changes
            End Get
        End Property

        ''' <summary>The pages with something to change.</summary>
        Public ReadOnly Property Parts As IReadOnlyList(Of TransferPartInfo)
            Get
                Return _parts
            End Get
        End Property

        Public ReadOnly Property Skipped As IReadOnlyList(Of SkippedItem)
            Get
                Return _skipped
            End Get
        End Property

        ''' <summary>The changes <paramref name="mode"/> writes on the ticked pages (Nothing = every page).</summary>
        Public Function Selected(mode As TransferMode, partIds As IEnumerable(Of String)) As IReadOnlyList(Of TransferChange)
            Dim ticked As HashSet(Of String) = Nothing
            If partIds IsNot Nothing Then ticked = New HashSet(Of String)(partIds, StringComparer.Ordinal)
            Dim result As New List(Of TransferChange)()
            For Each change As TransferChange In _changes
                If ticked IsNot Nothing AndAlso Not ticked.Contains(change.PartId) Then Continue For
                If change.ReplaceOnly AndAlso mode <> TransferMode.Replace Then Continue For
                result.Add(change)
            Next
            Return New ReadOnlyCollection(Of TransferChange)(result)
        End Function

        ''' <summary>Compares the file with the live values. Nothing is written.</summary>
        Public Shared Function Build(parts As IReadOnlyList(Of TransferPart), document As SettingsDocument,
                                     installed As IInstalledParts, Optional words As IKitResetStrings = Nothing) As SettingsImportPlan
            If document Is Nothing Then Throw New ArgumentNullException(NameOf(document))
            Dim w As IKitResetStrings = If(words, KitResetWords.Instance)
            Dim changes As New List(Of TransferChange)()
            Dim infos As New List(Of TransferPartInfo)()
            Dim skipped As New List(Of SkippedItem)(document.Skipped)
            Dim known As New HashSet(Of String)(StringComparer.Ordinal)

            If parts IsNot Nothing Then
                For Each part As TransferPart In parts
                    known.Add(part.Id)
                    Dim fileRows As Dictionary(Of String, JsonElement) = Nothing
                    If Not document.Parts.TryGetValue(part.Id, fileRows) Then Continue For

                    Dim merge As Integer = 0
                    Dim replaceOnly As Integer = 0
                    Dim usedKeys As New HashSet(Of String)(StringComparer.Ordinal)
                    For Each adapter As TransferAdapter In TransferRows.ForPart(part, installed)
                        Dim rowId As String = adapter.Row.Id
                        Dim element As JsonElement = Nothing
                        Dim usable As Boolean = False
                        Dim incoming As Object = Nothing
                        If fileRows.TryGetValue(rowId, element) Then
                            usedKeys.Add(rowId)
                            Dim note As String = Nothing
                            usable = TryDecode(adapter, element, incoming, note)
                            If Not usable Then
                                skipped.Add(New SkippedItem(SkipReason.BadValue, SettingsDocument.Shown(part.Id & "/" & rowId)))
                            ElseIf note IsNot Nothing Then
                                skipped.Add(New SkippedItem(SkipReason.Clamped, SettingsDocument.Shown(part.Id & "/" & rowId)))
                            End If
                        End If

                        Dim current As Object = Nothing
                        Try
                            current = adapter.ReadValue()
                        Catch
                            Continue For
                        End Try

                        If usable Then
                            If Not adapter.Same(current, incoming) Then
                                changes.Add(New TransferChange(part, adapter, current, incoming,
                                                               adapter.Show(current, w), adapter.Show(incoming, w), False))
                                merge += 1
                            End If
                        ElseIf adapter.HasDefault Then
                            Dim target As Object = Nothing
                            Try
                                target = adapter.DefaultValue()
                            Catch
                                Continue For
                            End Try
                            If Not adapter.Same(current, target) Then
                                changes.Add(New TransferChange(part, adapter, current, target,
                                                               adapter.Show(current, w), adapter.Show(target, w), True))
                                replaceOnly += 1
                            End If
                        End If
                    Next

                    For Each key As String In fileRows.Keys
                        If Not usedKeys.Contains(key) Then
                            skipped.Add(New SkippedItem(SkipReason.UnknownRow, SettingsDocument.Shown(part.Id & "/" & key)))
                        End If
                    Next
                    If merge + replaceOnly > 0 Then infos.Add(New TransferPartInfo(part.Id, part.Title, merge, replaceOnly))
                Next
            End If

            For Each id As String In document.Parts.Keys
                If Not known.Contains(id) Then skipped.Add(New SkippedItem(SkipReason.UnknownPart, SettingsDocument.Shown(id)))
            Next
            Return New SettingsImportPlan(document, changes, infos, skipped)
        End Function

        Private Shared Function TryDecode(adapter As TransferAdapter, element As JsonElement,
                                          ByRef value As Object, ByRef note As String) As Boolean
            Dim raw As Object = Nothing
            Select Case adapter.Kind
                Case TransferKind.Flag
                    If element.ValueKind = JsonValueKind.True Then
                        raw = True
                    ElseIf element.ValueKind = JsonValueKind.False Then
                        raw = False
                    Else
                        Return False
                    End If
                Case TransferKind.Text
                    If element.ValueKind <> JsonValueKind.String Then Return False
                    raw = element.GetString()
                Case TransferKind.Whole
                    If element.ValueKind = JsonValueKind.Null AndAlso adapter.AllowsNothing Then
                        raw = Nothing
                    Else
                        Dim whole As Integer
                        If element.ValueKind <> JsonValueKind.Number OrElse Not element.TryGetInt32(whole) Then Return False
                        raw = whole
                    End If
                Case Else
                    Dim number As Decimal
                    If element.ValueKind <> JsonValueKind.Number OrElse Not element.TryGetDecimal(number) Then Return False
                    raw = number
            End Select

            Dim fitted As TransferFitResult
            Try
                fitted = adapter.Fit(raw)
            Catch
                Return False
            End Try
            If fitted Is Nothing OrElse Not fitted.Ok Then Return False
            value = fitted.Value
            note = fitted.Note
            Return True
        End Function
    End Class

    ''' <summary>What an import wrote, and the way back. The snapshot of every written row is taken before the first write;
    ''' a write that throws rolls the earlier ones back, so an import is all or nothing. Undo writes every written row back,
    ''' once.</summary>
    Public NotInheritable Class SettingsImportUndo

        Private ReadOnly _written As IReadOnlyList(Of TransferChange)
        Private _used As Boolean

        Private Sub New(written As IReadOnlyList(Of TransferChange), failed As Boolean)
            _written = written
            Me.Failed = failed
        End Sub

        ''' <summary>True = a write was refused and everything was put back; nothing of the file is in effect.</summary>
        Public ReadOnly Property Failed As Boolean

        Public ReadOnly Property Count As Integer
            Get
                Return _written.Count
            End Get
        End Property

        Public ReadOnly Property IsUsed As Boolean
            Get
                Return _used
            End Get
        End Property

        ''' <summary>Writes the chosen changes. Never throws.</summary>
        Public Shared Function Apply(plan As SettingsImportPlan, mode As TransferMode,
                                     partIds As IEnumerable(Of String)) As SettingsImportUndo
            If plan Is Nothing Then Throw New ArgumentNullException(NameOf(plan))
            Dim chosen As IReadOnlyList(Of TransferChange) = plan.Selected(mode, partIds)

            ' the snapshot comes first; when it cannot be taken nothing has been touched
            Dim before As New List(Of Object)(chosen.Count)
            Try
                For Each change As TransferChange In chosen
                    before.Add(change.Adapter.ReadValue())
                Next
            Catch ex As Exception
                Diagnostics.Trace.TraceError("Settings import snapshot: {0}: {1}", ex.GetType().Name, ex.Message)
                Return New SettingsImportUndo(New ReadOnlyCollection(Of TransferChange)(New List(Of TransferChange)()), True)
            End Try

            Dim done As New List(Of TransferChange)()
            Dim failed As Boolean = False
            For i As Integer = 0 To chosen.Count - 1
                Try
                    chosen(i).Adapter.WriteValue(chosen(i).Value)
                    done.Add(chosen(i))
                    Notify(chosen(i))
                Catch ex As Exception
                    Diagnostics.Trace.TraceError("Settings import {0}: {1}: {2}", chosen(i).RowId, ex.GetType().Name, ex.Message)
                    failed = True
                    Exit For
                End Try
            Next

            If failed Then
                For i As Integer = done.Count - 1 To 0 Step -1
                    Try
                        done(i).Adapter.WriteValue(before(i))
                        Notify(done(i))
                    Catch ex As Exception
                        Diagnostics.Trace.TraceError("Settings import rollback {0}: {1}: {2}", done(i).RowId, ex.GetType().Name, ex.Message)
                    End Try
                Next
                Return New SettingsImportUndo(New ReadOnlyCollection(Of TransferChange)(New List(Of TransferChange)()), True)
            End If

            Dim result As New SettingsImportUndo(New ReadOnlyCollection(Of TransferChange)(done), False)
            result._before = before
            Return result
        End Function

        Private _before As List(Of Object)

        ''' <summary>Puts every written row back as it was; once only. Returns how many came back.</summary>
        Public Function Undo() As Integer
            If _used OrElse _before Is Nothing Then Return 0
            _used = True
            Dim restored As Integer = 0
            For i As Integer = _written.Count - 1 To 0 Step -1
                Try
                    _written(i).Adapter.WriteValue(_before(i))
                    restored += 1
                    Notify(_written(i))
                Catch ex As Exception
                    Diagnostics.Trace.TraceError("Settings import undo {0}: {1}: {2}", _written(i).RowId, ex.GetType().Name, ex.Message)
                End Try
            Next
            Return restored
        End Function

        Private Shared Sub Notify(change As TransferChange)
            Dim page As SettingsPage = change.Part.Page
            If page Is Nothing OrElse page.AfterCommit Is Nothing Then Return
            Try
                page.AfterCommit.Invoke(change.RowId)
            Catch ex As Exception
                Diagnostics.Trace.TraceError("Settings import after-commit {0}: {1}: {2}", change.RowId, ex.GetType().Name, ex.Message)
            End Try
        End Sub
    End Class

End Namespace
