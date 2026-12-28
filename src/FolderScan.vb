Option Strict On

Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Threading
#If Not NETFRAMEWORK Then
Imports Sza.FileEngineKit
#End If

''' <summary>
''' The folder scan both viewers run - LocalProvider.ListEntries on the mainline,
''' Main_Form.EnumerateConfiguredFiles on the x86 fallback - in one place (audit 048, A-07).
'''
''' The ROOT is not allowed to fail quietly. The scan used to return an empty list when the
''' root did not exist and to swallow every exception of its enumeration, so a sleeping NAS,
''' a deleted folder or a typo in the folder box read as "the folder is empty" - and went
''' into the recent-folders list - while an enumeration that died half-way (an SMB session
''' dropped mid-scan) handed back a TRUNCATED list as if it were the whole folder. Done spec
''' S3 Б-23 had introduced is_Read_Error precisely to tell those apart; the scan defeated it.
''' Now the root's failure reaches the caller, which classifies it (PathFailure).
'''
''' Subfolders of a recursive scan keep the old rule for failures that are about the child -
''' denied, gone, a path too long: it is skipped, just like Explorer's own scan. A TRANSPORT
''' failure of a child is not about it and fails the scan (audit 057, S01-5).
''' </summary>
Public Module FolderScan

    ''' <summary>
    ''' Every file of <paramref name="root"/> (and, when asked, of its subfolders). Recursive
    ''' scans deliberately do not use AllDirectories: Windows lets a junction or symlink
    ''' point back to an ancestor (or outside the selected tree), and blindly enumerating it
    ''' can loop forever - reparse directories are therefore leaves.
    ''' </summary>
    ''' <returns>An empty list for an empty root path; never an empty list for a root that
    ''' could not be read.</returns>
    ''' <exception cref="DirectoryNotFoundException">The root does not exist.</exception>
    ''' <exception cref="IOException">The root could not be enumerated (a transport failure,
    ''' classified by the caller).</exception>
    ''' <exception cref="UnauthorizedAccessException">The root may not be listed.</exception>
    Public Function EnumerateFiles(root As String, include_Subfolders As Boolean,
                                   ct As CancellationToken) As List(Of FileInfo)
        Dim result As New List(Of FileInfo)()
        If String.IsNullOrEmpty(root) Then Return result
        ct.ThrowIfCancellationRequested()

#If Not NETFRAMEWORK Then
        Dim engineFiles As List(Of FileInfo) = Nothing
        If TryEnumerateFilesViaFileEngine(root, include_Subfolders, ct, engineFiles) Then
            Return engineFiles
        End If
#End If

        ' Directory.Exists answers False for a missing folder AND for one it could not ask
        ' about; the enumeration below says which, with the exception the caller classifies.
        ' The explicit check stays only so a missing root is a DirectoryNotFoundException on
        ' both runtimes whatever the enumeration's own wording.
        If Not Directory.Exists(root) Then
            ' Let the real enumeration speak first: it throws the precise exception (access
            ' denied, network path not found) where there is one.
            Dim probe As New DirectoryInfo(root)
            For Each ignored As FileInfo In probe.EnumerateFiles("*", SearchOption.TopDirectoryOnly)
                Exit For
            Next
            Throw New DirectoryNotFoundException("Folder not found: " & root)
        End If

        Return ScanTree(root, include_Subfolders, ct, RealLister)
    End Function

    ''' <summary>
    ''' What the scan needs from the file system, as a seam (audit 057, S01-5): no real
    ''' volume drops an SMB session on demand half-way through a tree, so the rule "which
    ''' child failure is skipped" could not be tested against a real folder.
    ''' </summary>
    Friend Interface IDirectoryLister
        ''' <summary>True when <paramref name="directory"/> is a junction or symlink.</summary>
        Function IsReparsePoint(directory As String) As Boolean
        ''' <summary>The files directly inside <paramref name="directory"/>, lazily.</summary>
        Function ListFiles(directory As String) As IEnumerable(Of FileInfo)
        ''' <summary>The full paths of the subfolders directly inside
        ''' <paramref name="directory"/> that are NOT reparse points, lazily.</summary>
        Function ListSubdirectories(directory As String) As IEnumerable(Of String)
    End Interface

    ''' <summary>The lister over the real file system - DirectoryInfo, as the scan always used.</summary>
    Private NotInheritable Class FileSystemLister
        Implements IDirectoryLister

        Public Function IsReparsePoint(directory As String) As Boolean Implements IDirectoryLister.IsReparsePoint
            Return (New DirectoryInfo(directory).Attributes And FileAttributes.ReparsePoint) <> 0
        End Function

        Public Function ListFiles(directory As String) As IEnumerable(Of FileInfo) Implements IDirectoryLister.ListFiles
            Return New DirectoryInfo(directory).EnumerateFiles("*", SearchOption.TopDirectoryOnly)
        End Function

        Public Iterator Function ListSubdirectories(directory As String) As IEnumerable(Of String) Implements IDirectoryLister.ListSubdirectories
            For Each child As DirectoryInfo In New DirectoryInfo(directory).EnumerateDirectories("*", SearchOption.TopDirectoryOnly)
                If (child.Attributes And FileAttributes.ReparsePoint) = 0 Then Yield child.FullName
            Next
        End Function
    End Class

    Private ReadOnly RealLister As IDirectoryLister = New FileSystemLister()

    ''' <summary>
    ''' The walk itself, over any lister. The root's existence has already been settled by
    ''' the caller; every failure of the ROOT still reaches the caller.
    ''' </summary>
    Friend Function ScanTree(root As String, include_Subfolders As Boolean,
                             ct As CancellationToken, lister As IDirectoryLister) As List(Of FileInfo)
        Dim result As New List(Of FileInfo)()

        If Not include_Subfolders Then
            ' No catch: a failure here - at the first entry or half-way - is the ROOT's.
            For Each f As FileInfo In lister.ListFiles(root)
                ct.ThrowIfCancellationRequested()
                result.Add(f)
            Next
            Return result
        End If

        Dim pending As New Stack(Of String)()
        pending.Push(root)
        While pending.Count > 0
            ct.ThrowIfCancellationRequested()
            Dim directory As String = pending.Pop()
            Dim is_Root As Boolean = String.Equals(directory, root, StringComparison.OrdinalIgnoreCase)
            Try
                If Not is_Root AndAlso lister.IsReparsePoint(directory) Then Continue While
                ' Added one by one: a subfolder that fails half-way keeps the files already read.
                For Each f As FileInfo In lister.ListFiles(directory)
                    ct.ThrowIfCancellationRequested()
                    result.Add(f)
                Next
                For Each child As String In lister.ListSubdirectories(directory)
                    pending.Push(child)
                Next
            Catch ex As Exception When Not is_Root AndAlso IsSkippableChildFailure(ex)
                Debug.WriteLine("Skipping unreadable directory: " & directory)
            End Try
        End While
        Return result
    End Function

    ''' <summary>
    ''' May a SUBFOLDER's failure be skipped, Explorer-style (audit 057, S01-5)? Only when it
    ''' is about that subfolder: denied, gone since it was listed, a path too long, locked.
    ''' A transport failure is not about the child - it is the session under the whole tree
    ''' dropping - and skipping it handed back a truncated tree as the whole one, with the
    ''' counter, End and the recent-folders list all describing it. It fails the scan, so
    ''' GetFiles reports it as the read error it is (the rule 048 A-07 set for the root).
    ''' </summary>
    Friend Function IsSkippableChildFailure(ex As Exception) As Boolean
        If Not (TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException) Then Return False
        Return PathFailure.Classify(ex) <> PathFailureKind.Transport
    End Function

#If Not NETFRAMEWORK Then
    Private Function TryEnumerateFilesViaFileEngine(root As String, includeSubfolders As Boolean,
                                                    ct As CancellationToken,
                                                    ByRef files As List(Of FileInfo)) As Boolean
        files = Nothing
        Dim listRes As FileEngineListResult = Nothing
        If Not FileEngineBridge.TryListFiles(root, includeSubfolders, ct, listRes) Then Return False

        Dim raw As FileEngineExecutionResult = listRes.RawResult
        If raw Is Nothing Then Return False

        If ct.IsCancellationRequested OrElse raw.OutcomeKind = FileEngineOutcomeKind.Stopped Then
            Throw New OperationCanceledException(ct)
        End If
        If raw.OutcomeKind = FileEngineOutcomeKind.TargetMissing Then
            Throw New DirectoryNotFoundException("Folder not found: " & root)
        End If
        If raw.OutcomeKind = FileEngineOutcomeKind.BadArgument Then
            Return False
        End If
        If raw.OutcomeKind = FileEngineOutcomeKind.IoOrNetworkError Then
            Throw FileEngineBridge.ToException(raw, root, ct:=ct, lookupHolders:=False)
        End If
        If listRes.Truncated Then
            Return False
        End If

        If raw.OutcomeKind = FileEngineOutcomeKind.AccessDenied Then
            If Not includeSubfolders OrElse IsRootUnreadable(root, listRes.Root, listRes.UnreadablePaths) Then
                Throw New UnauthorizedAccessException("file-engine:AccessDenied:permission")
            End If
        ElseIf listRes.Incomplete OrElse Not raw.Succeeded Then
            Return False
        End If

        Dim basePath As String = If(String.IsNullOrWhiteSpace(listRes.Root), root, listRes.Root)
        Dim collected As New List(Of FileInfo)(listRes.RelativePaths.Count)
        For Each rel As String In listRes.RelativePaths
            ct.ThrowIfCancellationRequested()
            If String.IsNullOrWhiteSpace(rel) Then Continue For
            Dim normalizedRel As String = rel.Replace("/"c, "\"c).TrimStart("\"c)
            If normalizedRel.Length = 0 OrElse HasParentTraversalSegment(normalizedRel) Then Continue For
            collected.Add(New FileInfo(Path.Combine(basePath, normalizedRel)))
        Next
        files = collected
        Return True
    End Function

    Private Function IsRootUnreadable(requestedRoot As String, reportedRoot As String,
                                      unreadablePaths As IReadOnlyList(Of String)) As Boolean
        If unreadablePaths Is Nothing OrElse unreadablePaths.Count = 0 Then Return True
        Dim normRequested As String = NormalizeDirForCompare(requestedRoot)
        Dim normReported As String = NormalizeDirForCompare(reportedRoot)
        For Each entry As String In unreadablePaths
            If String.IsNullOrWhiteSpace(entry) Then Return True
            Dim trimmed As String = entry.Trim()
            If String.Equals(trimmed, ".", StringComparison.Ordinal) Then Return True
            Dim normEntry As String = NormalizeDirForCompare(trimmed)
            If normEntry.Length > 0 AndAlso
               (String.Equals(normEntry, normRequested, StringComparison.OrdinalIgnoreCase) OrElse
                (normReported.Length > 0 AndAlso String.Equals(normEntry, normReported, StringComparison.OrdinalIgnoreCase))) Then
                Return True
            End If
        Next
        Return False
    End Function

    Private Function NormalizeDirForCompare(pathText As String) As String
        If String.IsNullOrWhiteSpace(pathText) Then Return ""
        Dim normalized As String = pathText.Trim().Replace("/"c, "\"c)
        If normalized.Length > 3 Then normalized = normalized.TrimEnd("\"c)
        Return normalized
    End Function

    Private Function HasParentTraversalSegment(relativePath As String) As Boolean
        Dim parts As String() = relativePath.Split("\"c)
        For i As Integer = 0 To parts.Length - 1
            If String.Equals(parts(i), "..", StringComparison.Ordinal) Then Return True
        Next
        Return False
    End Function
#End If

End Module
