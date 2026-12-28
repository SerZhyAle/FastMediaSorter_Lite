#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports SharpCompress.Archives
Imports SharpCompress.Common
Imports Sza.FileEngineKit

''' <summary>Plans all headers first, then reads solid containers in one forward pass.</summary>
Friend NotInheritable Class ArchiveExtractionReader
    Friend Const MaxPerEntryFileEngineItems As Integer = 32

    Friend Shared Function Extract(archivePath As String, ownedStage As String, ct As CancellationToken,
                                   Optional progress As Action(Of Integer, Long) = Nothing,
                                   Optional allowFileEngine As Boolean = True) As ArchiveExtractionPlan
        Dim ext As String = Path.GetExtension(archivePath).ToLowerInvariant()
        If Not {".zip", ".cbz", ".7z", ".rar", ".cbr"}.Contains(ext) Then Throw New ArchiveSafetyException(ArchiveFailure.Unsupported)
        If allowFileEngine AndAlso (ext = ".zip" OrElse ext = ".cbz") Then
            Dim enginePlan As ArchiveExtractionPlan = Nothing
            If TryExtractLocalZipViaFileEngine(archivePath, ownedStage, ct, progress, enginePlan) Then
                Return enginePlan
            End If
        End If
        Try
            Using file As New FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                Using archive As IArchive = ArchiveFactory.OpenArchive(file, ArchiveSession.ReaderOptionsForLegacyNames())
                    If archive.Type <> ArchiveType.Zip AndAlso archive.Type <> ArchiveType.SevenZip AndAlso archive.Type <> ArchiveType.Rar Then Throw New ArchiveSafetyException(ArchiveFailure.Unsupported)
                    If archive.IsEncrypted Then Throw New ArchiveSafetyException(ArchiveFailure.Encrypted)
                    If Not archive.IsComplete OrElse archive.Volumes.Count() <> 1 Then Throw New ArchiveSafetyException(ArchiveFailure.MultiVolume)
                    Dim headers As New List(Of ArchiveExtractionHeader)()
                    For Each entry As IArchiveEntry In archive.Entries
                        ct.ThrowIfCancellationRequested()
                        If headers.Count >= ArchiveExtractionPlan.MaxEntries Then Throw New ArchiveSafetyException(ArchiveFailure.EntryLimit)
                        headers.Add(Header(entry))
                    Next
                    Dim sequential As Boolean = archive.IsSolid OrElse archive.Type = ArchiveType.SevenZip
                    Dim plan As ArchiveExtractionPlan = ArchiveExtractionPlan.Create(headers, ownedStage, file.Length, sequential)
                    ArchiveExtractionPlan.RejectReparseAncestors(ownedStage)
                    PreflightSpace(ownedStage, plan.TotalBytes)
                    ' No destination entry has been written before the entire plan was accepted.
                    Dim index As Integer
                    Dim total As Long
                    Dim pending As Dictionary(Of String, ArchiveExtractionItem) = plan.Items.ToDictionary(Function(item) item.Header.Name, StringComparer.Ordinal)
                    Dim writeEntry As Action(Of IEntry, Func(Of Stream)) =
                        Sub(entry, openStream)
                            ct.ThrowIfCancellationRequested()
                            Dim actual As ArchiveExtractionHeader = Header(entry)
                            Dim item As ArchiveExtractionItem = Nothing
                            If Not pending.Remove(actual.Name, item) Then Throw New ArchiveSafetyException(ArchiveFailure.Broken)
                            If actual.Name <> item.Header.Name OrElse actual.IsDirectory <> item.Header.IsDirectory OrElse actual.IsLink OrElse actual.IsEncrypted OrElse actual.IsSplit Then Throw New ArchiveSafetyException(ArchiveFailure.Broken)
                            ArchiveExtractionPlan.RejectReparseAncestors(item.TargetPath)
                            If item.Header.IsDirectory Then
                                Directory.CreateDirectory(item.TargetPath)
                            Else
                                Directory.CreateDirectory(Path.GetDirectoryName(item.TargetPath))
                                Using source As Stream = openStream(), target As New FileStream(item.TargetPath, FileMode.CreateNew, FileAccess.Write, FileShare.None)
                                    Dim observed As ArchiveWriteRecord = VerifiedZipWriter.Digest(source, item.Header.Size, ct, target)
                                    item.Digest = observed
                                    If observed.Length <> item.Header.Size Then Throw New ArchiveSafetyException(ArchiveFailure.Broken)
                                    ' RAR streams enforce CRC/BLAKE2 themselves; its Crc property may expose BLAKE2 bytes.
                                    If archive.Type <> ArchiveType.Rar AndAlso CLng(observed.Crc32) <> (item.Header.Crc And &HFFFFFFFFL) Then Throw New ArchiveSafetyException(ArchiveFailure.Verification)
                                    total = VerifiedZipWriter.CheckedAdd(total, observed.Length)
                                    If total > ArchiveSession.Default_Max_Cache_Bytes Then Throw New ArchiveSafetyException(ArchiveFailure.TotalSizeLimit)
                                End Using
                            End If
                            index += 1
                            progress?.Invoke(index, total)
                        End Sub
                    If sequential Then
                        Using reader As SharpCompress.Readers.IReader = archive.ExtractAllEntries()
                            While reader.MoveToNextEntry()
                                writeEntry(reader.Entry, Function() reader.OpenEntryStream())
                            End While
                        End Using
                    Else
                        For Each entry As IArchiveEntry In archive.Entries
                            writeEntry(entry, Function() entry.OpenEntryStream())
                        Next
                    End If
                    If pending.Count <> 0 OrElse index <> plan.Items.Count OrElse total <> plan.TotalBytes Then Throw New ArchiveSafetyException(ArchiveFailure.Broken)
                    Return plan
                End Using
            End Using
        Catch ex As OperationCanceledException
            Throw
        Catch ex As ArchiveSafetyException
            Throw
        Catch ex As SharpCompress.Common.CryptographicException
            Throw New ArchiveSafetyException(ArchiveFailure.Encrypted)
        Catch ex As Exception When TypeOf ex Is InvalidDataException OrElse TypeOf ex Is SharpCompress.Common.SharpCompressException OrElse TypeOf ex Is EndOfStreamException
            Throw New ArchiveSafetyException(ArchiveFailure.Broken)
        End Try
    End Function

    Private Shared Function TryExtractLocalZipViaFileEngine(
        archivePath As String,
        ownedStage As String,
        ct As CancellationToken,
        progress As Action(Of Integer, Long),
        ByRef resultPlan As ArchiveExtractionPlan) As Boolean

        resultPlan = Nothing
        Dim preHeaders As New List(Of ArchiveExtractionHeader)()
        Dim compressedArchiveBytes As Long = 0L

        ' Header-only pre-screen (reads zero entry payloads): live FileDO 1.2 archive list --json
        ' omits externalAttributes/isLink/encrypted/split and archive extract writes Unix symlinks
        ' as regular files, so security metadata is collected before FileDO runs and before any write.
        Try
            Using file As New FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                compressedArchiveBytes = file.Length
                Using archive As IArchive = ArchiveFactory.OpenArchive(file, ArchiveSession.ReaderOptionsForLegacyNames())
                    If archive.Type <> ArchiveType.Zip Then Return False
                    If archive.IsEncrypted Then Throw New ArchiveSafetyException(ArchiveFailure.Encrypted)
                    If Not archive.IsComplete OrElse archive.Volumes.Count() <> 1 Then Throw New ArchiveSafetyException(ArchiveFailure.MultiVolume)
                    For Each entry As IArchiveEntry In archive.Entries
                        ct.ThrowIfCancellationRequested()
                        If preHeaders.Count >= ArchiveExtractionPlan.MaxEntries Then Throw New ArchiveSafetyException(ArchiveFailure.EntryLimit)
                        Dim hdr As ArchiveExtractionHeader = Header(entry)
                        If hdr.IsEncrypted Then Throw New ArchiveSafetyException(ArchiveFailure.Encrypted)
                        If hdr.IsSplit Then Throw New ArchiveSafetyException(ArchiveFailure.MultiVolume)
                        If hdr.IsLink Then Throw New ArchiveSafetyException(ArchiveFailure.Link)
                        preHeaders.Add(hdr)
                    Next
                End Using
            End Using
        Catch ex As OperationCanceledException
            Throw
        Catch ex As ArchiveSafetyException
            Throw
        Catch ex As SharpCompress.Common.CryptographicException
            Throw New ArchiveSafetyException(ArchiveFailure.Encrypted)
        Catch ex As Exception When TypeOf ex Is InvalidDataException OrElse TypeOf ex Is SharpCompress.Common.SharpCompressException OrElse TypeOf ex Is EndOfStreamException
            Throw New ArchiveSafetyException(ArchiveFailure.Broken)
        End Try

        Dim listResult As FileEngineArchiveListResult = Nothing
        If Not FileEngineBridge.TryListArchive(archivePath, ct, listResult) Then Return False
        If listResult Is Nothing OrElse listResult.RawResult Is Nothing Then Return False
        If Not listResult.RawResult.Succeeded Then
            If listResult.RawResult.OutcomeKind = FileEngineOutcomeKind.Stopped Then
                Throw New OperationCanceledException()
            End If
            If listResult.RawResult.OutcomeKind = FileEngineOutcomeKind.TargetMissing OrElse
               listResult.RawResult.OutcomeKind = FileEngineOutcomeKind.AccessDenied OrElse
               listResult.RawResult.OutcomeKind = FileEngineOutcomeKind.IoOrNetworkError Then
                Throw FileEngineBridge.ToException(listResult.RawResult, archivePath, ct:=ct, lookupHolders:=False)
            End If
            Throw New ArchiveSafetyException(ArchiveFailure.Broken)
        End If

        If listResult.Entries.Count <> preHeaders.Count Then Return False
        Dim preByKey As New Dictionary(Of String, ArchiveExtractionHeader)(StringComparer.Ordinal)
        For Each pre As ArchiveExtractionHeader In preHeaders
            Dim key As String = NormalizeZipKey(pre.Name, pre.IsDirectory)
            If Not preByKey.TryAdd(key, pre) Then Return False
        Next

        Dim mergedHeaders As New List(Of ArchiveExtractionHeader)(listResult.Entries.Count)
        For Each listed As FileEngineArchiveEntry In listResult.Entries
            Dim key As String = NormalizeZipKey(listed.Path, listed.IsDirectory)
            Dim pre As ArchiveExtractionHeader = Nothing
            If Not preByKey.TryGetValue(key, pre) OrElse pre.IsDirectory <> listed.IsDirectory Then Return False
            mergedHeaders.Add(New ArchiveExtractionHeader With {
                .Name = listed.Path,
                .IsDirectory = listed.IsDirectory,
                .IsLink = pre.IsLink,
                .IsEncrypted = pre.IsEncrypted,
                .IsSplit = pre.IsSplit,
                .Size = listed.UncompressedSize,
                .CompressedSize = listed.CompressedSize,
                .Crc = listed.Crc32
            })
        Next

        Dim plan As ArchiveExtractionPlan = ArchiveExtractionPlan.Create(mergedHeaders, ownedStage, compressedArchiveBytes, solid:=False)
        ArchiveExtractionPlan.RejectReparseAncestors(ownedStage)
        PreflightSpace(ownedStage, plan.TotalBytes)

        Dim testResult As FileEngineArchiveTestResult = Nothing
        If FileEngineBridge.TryTestArchive(archivePath, ct, testResult) AndAlso testResult IsNot Nothing Then
            If testResult.RawResult IsNot Nothing AndAlso testResult.RawResult.OutcomeKind = FileEngineOutcomeKind.Stopped Then
                Throw New OperationCanceledException()
            End If
            If Not testResult.Passed Then Throw New ArchiveSafetyException(ArchiveFailure.Verification)
        End If

        Dim stageExisted As Boolean = Directory.Exists(ownedStage)
        Dim index As Integer = 0
        Dim filesExtracted As Integer = 0
        Dim total As Long = 0L

        If plan.Items.Count <= MaxPerEntryFileEngineItems Then
            For Each item As ArchiveExtractionItem In plan.Items
                ct.ThrowIfCancellationRequested()
                ArchiveExtractionPlan.RejectReparseAncestors(item.TargetPath)
                If item.Header.IsDirectory Then
                    Directory.CreateDirectory(item.TargetPath)
                Else
                    Dim parentDir As String = Path.GetDirectoryName(item.TargetPath)
                    If Not String.IsNullOrEmpty(parentDir) Then Directory.CreateDirectory(parentDir)
                    Dim extractResult As FileEngineArchiveExtractResult = Nothing
                    If Not FileEngineBridge.TryExtractArchiveEntry(archivePath, item.Header.Name, item.TargetPath, ct, extractResult) Then
                        If filesExtracted = 0 Then
                            If Not stageExisted AndAlso Directory.Exists(ownedStage) Then
                                Try
                                    Directory.Delete(ownedStage, True)
                                Catch
                                End Try
                            End If
                            Return False
                        End If
                        Throw New ArchiveSafetyException(ArchiveFailure.Broken)
                    End If
                    ThrowIfExtractFailed(extractResult)
                    Dim observed As ArchiveWriteRecord = DigestExtractedFile(item.TargetPath, item.Header, ct)
                    item.Digest = observed
                    total = VerifiedZipWriter.CheckedAdd(total, observed.Length)
                    If total > ArchiveSession.Default_Max_Cache_Bytes Then Throw New ArchiveSafetyException(ArchiveFailure.TotalSizeLimit)
                    filesExtracted += 1
                End If
                index += 1
                progress?.Invoke(index, total)
            Next
        Else
            Dim bulkResult As FileEngineArchiveExtractResult = Nothing
            If Not FileEngineBridge.TryExtractArchiveToDirectory(
                archivePath, ownedStage, ArchiveExtractionPlan.MaxEntries, ArchiveSession.Default_Max_Cache_Bytes, ct, bulkResult) Then
                Return False
            End If
            ThrowIfExtractFailed(bulkResult)
            If bulkResult.RefusedEntries > 0L Then Throw New ArchiveSafetyException(ArchiveFailure.UnsafeName)
            If bulkResult.BrokenEntries > 0L Then Throw New ArchiveSafetyException(ArchiveFailure.Verification)

            For Each item As ArchiveExtractionItem In plan.Items
                ct.ThrowIfCancellationRequested()
                ArchiveExtractionPlan.RejectReparseAncestors(item.TargetPath)
                If item.Header.IsDirectory Then
                    Directory.CreateDirectory(item.TargetPath)
                Else
                    If Not File.Exists(item.TargetPath) Then Throw New ArchiveSafetyException(ArchiveFailure.Broken)
                    Dim observed As ArchiveWriteRecord = DigestExtractedFile(item.TargetPath, item.Header, ct)
                    item.Digest = observed
                    total = VerifiedZipWriter.CheckedAdd(total, observed.Length)
                    If total > ArchiveSession.Default_Max_Cache_Bytes Then Throw New ArchiveSafetyException(ArchiveFailure.TotalSizeLimit)
                End If
                index += 1
                progress?.Invoke(index, total)
            Next
        End If

        If index <> plan.Items.Count OrElse total <> plan.TotalBytes Then Throw New ArchiveSafetyException(ArchiveFailure.Broken)
        resultPlan = plan
        Return True
    End Function

    Private Shared Function NormalizeZipKey(entryName As String, isDirectory As Boolean) As String
        Dim normalized As String = If(entryName, "").Replace("\"c, "/"c)
        If isDirectory Then normalized = normalized.TrimEnd("/"c)
        Return normalized
    End Function

    Private Shared Sub ThrowIfExtractFailed(extractResult As FileEngineArchiveExtractResult)
        If extractResult Is Nothing Then Throw New ArchiveSafetyException(ArchiveFailure.Broken)
        If extractResult.Succeeded Then Return
        If extractResult.RawResult IsNot Nothing Then
            If extractResult.RawResult.OutcomeKind = FileEngineOutcomeKind.Stopped Then
                Throw New OperationCanceledException()
            End If
            If extractResult.RawResult.OutcomeKind = FileEngineOutcomeKind.VolumeFull Then
                Throw New ArchiveSafetyException(ArchiveFailure.Space)
            End If
        End If
        If extractResult.BrokenEntries > 0L Then Throw New ArchiveSafetyException(ArchiveFailure.Verification)
        Throw New ArchiveSafetyException(ArchiveFailure.Broken)
    End Sub

    Private Shared Function DigestExtractedFile(targetPath As String, header As ArchiveExtractionHeader, ct As CancellationToken) As ArchiveWriteRecord
        Using target As New FileStream(targetPath, FileMode.Open, FileAccess.Read, FileShare.Read)
            Dim observed As ArchiveWriteRecord = VerifiedZipWriter.Digest(target, header.Size, ct)
            If observed.Length <> header.Size Then Throw New ArchiveSafetyException(ArchiveFailure.Broken)
            If CLng(observed.Crc32) <> (header.Crc And &HFFFFFFFFL) Then Throw New ArchiveSafetyException(ArchiveFailure.Verification)
            Return observed
        End Using
    End Function

    Private Shared Function Header(entry As IEntry) As ArchiveExtractionHeader
        Dim attributes As Integer = entry.Attrib.GetValueOrDefault()
        Dim unixType As Integer = (attributes >> 16) And &HF000
        Dim rar As SharpCompress.Common.Rar.RarEntry = TryCast(entry, SharpCompress.Common.Rar.RarEntry)
        Return New ArchiveExtractionHeader With {.Name = entry.Key, .IsDirectory = entry.IsDirectory,
            .IsLink = Not String.IsNullOrEmpty(entry.LinkTarget) OrElse (attributes And CInt(FileAttributes.ReparsePoint)) <> 0 OrElse
                      (attributes And &HF000) = &HA000 OrElse (rar IsNot Nothing AndAlso rar.IsRedir) OrElse
                      (unixType <> 0 AndAlso unixType <> &H8000 AndAlso unixType <> &H4000),
            .IsEncrypted = entry.IsEncrypted, .IsSplit = entry.IsSplitAfter OrElse entry.VolumeIndexFirst <> entry.VolumeIndexLast,
            .Size = entry.Size, .CompressedSize = entry.CompressedSize, .Crc = If(rar Is Nothing, entry.Crc, -1)}
    End Function

    Friend Shared Sub PreflightSpace(stage As String, bytes As Long)
        If bytes < 0 Then Return
        Dim drive As New DriveInfo(Path.GetPathRoot(Path.GetFullPath(stage)))
        If drive.IsReady AndAlso drive.AvailableFreeSpace < bytes Then Throw New ArchiveSafetyException(ArchiveFailure.Space)
    End Sub
End Class
#End If
