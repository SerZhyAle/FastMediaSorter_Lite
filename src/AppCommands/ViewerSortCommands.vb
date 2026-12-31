#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports Microsoft.VisualBasic
Imports Sza.AppCommandsKit

' FMSWIN-1233 (APP-COMMANDS): pure mainline-only helpers for the viewer's shared sort destinations
' (`sort destinations`, `sort set`) and bounded recent sort history (`sort history`).
' Linked into Lite.Tests; whole-file #If Not NETFRAMEWORK so the net48 x86 fallback is untouched.
Namespace AppCommands

    ''' <summary>One completed move or copy performed through a recipient sort slot.</summary>
    Friend NotInheritable Class SortHistoryEntry
        Friend Property TimestampUtc As DateTimeOffset
        Friend Property Operation As String = String.Empty
        Friend Property Slot As Integer
        Friend Property Key As String = String.Empty
        Friend Property Source As String = String.Empty
        Friend Property Destination As String = String.Empty
        Friend Property DestinationFolder As String = String.Empty
    End Class

    ''' <summary>
    ''' Bounded JSONL persistence and in-memory ring buffer for recent completed sort moves/copies.
    ''' Recording from the UI thread never performs disk I/O: entries append to memory immediately and
    ''' flush on a serialized background task. Shutdown calls <see cref="FlushPending"/>.
    ''' </summary>
    Friend Module SortHistoryStore

        Friend Const HistoryFileName As String = "sort-history.jsonl"
        Friend Const MaxEntries As Integer = 200
        Friend Const CompactThreshold As Integer = 250
        Friend Const MutexName As String = "Local\SZA.FastMediaSorter.SortHistory"
        Private Const MutexTimeoutMs As Integer = 2000
        Private Const SchemaVersion As Integer = 1

        Private ReadOnly _sync As New Object()
        Private _initialized As Boolean
        Private ReadOnly _entries As New List(Of SortHistoryEntry)()
        Private ReadOnly _pendingWrites As New Queue(Of SortHistoryEntry)()
        Private _writerTask As Task = Task.CompletedTask
        Private _writerActive As Boolean

        Friend Function DefaultHistoryFilePath() As String
            Return Path.Combine(AppPaths.LocalAppDataRoot(), HistoryFileName)
        End Function

        Friend Function FormatLine(entry As SortHistoryEntry) As String
            Dim o As AppJsonValue = AppCommandsProtocol.JsonObj()
            o.Add("v", AppJsonValue.Number(CLng(SchemaVersion)))
            o.Add("timestamp", AppJsonValue.Text(entry.TimestampUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)))
            o.Add("operation", AppJsonValue.Text(If(entry.Operation, String.Empty)))
            o.Add("slot", AppJsonValue.Number(CLng(entry.Slot)))
            o.Add("key", AppJsonValue.Text(If(entry.Key, String.Empty)))
            o.Add("source", AppJsonValue.Text(If(entry.Source, String.Empty)))
            o.Add("destination", AppJsonValue.Text(If(entry.Destination, String.Empty)))
            o.Add("destinationFolder", AppJsonValue.Text(If(entry.DestinationFolder, String.Empty)))
            Return AppCommandsProtocol.ToJsonLine(o)
        End Function

        Friend Function TryParseLine(line As String, ByRef entry As SortHistoryEntry) As Boolean
            entry = Nothing
            If String.IsNullOrWhiteSpace(line) Then Return False
            Dim parsed As AppJsonValue = Nothing
            If Not AppJson.TryParse(line, parsed) OrElse parsed Is Nothing OrElse parsed.Kind <> AppJsonKind.Object Then Return False

            Dim op As String = AppCommandsProtocol.GetString(parsed, "operation")
            If Not String.Equals(op, "move", StringComparison.Ordinal) AndAlso
               Not String.Equals(op, "copy", StringComparison.Ordinal) Then
                Return False
            End If

            Dim slot As Integer = AppCommandsProtocol.GetInt(parsed, "slot", 0)
            If slot < 1 OrElse slot > 10 Then Return False

            Dim tsText As String = AppCommandsProtocol.GetString(parsed, "timestamp")
            Dim ts As DateTimeOffset
            If Not ViewerSortCommands.TryParseIsoTimestamp(tsText, ts) Then Return False

            Dim source As String = If(AppCommandsProtocol.GetString(parsed, "source"), String.Empty)
            Dim destination As String = If(AppCommandsProtocol.GetString(parsed, "destination"), String.Empty)
            If source.Length = 0 OrElse destination.Length = 0 Then Return False

            Dim key As String = AppCommandsProtocol.GetString(parsed, "key")
            Dim expectedKey As String = ViewerSortCommands.KeyDigitOf(slot)
            If String.IsNullOrEmpty(key) Then key = expectedKey

            Dim destFolder As String = AppCommandsProtocol.GetString(parsed, "destinationFolder")
            If destFolder Is Nothing Then destFolder = ViewerSortCommands.FolderOfDestination(destination)

            entry = New SortHistoryEntry With {
                .TimestampUtc = ts.ToUniversalTime(),
                .Operation = op,
                .Slot = slot,
                .Key = key,
                .Source = source,
                .Destination = destination,
                .DestinationFolder = destFolder
            }
            Return True
        End Function

        ''' <summary>
        ''' Appends one completed sort move/copy to the in-memory ring buffer and schedules a serialized
        ''' background write. Safe to call on the UI thread (no disk I/O).
        ''' </summary>
        Friend Sub RecordCompleted(sourcePath As String, destinationPath As String, slotKey As String,
                                   isCopy As Boolean, Optional timestampUtc As DateTimeOffset? = Nothing)
            If String.IsNullOrWhiteSpace(sourcePath) OrElse String.IsNullOrWhiteSpace(destinationPath) Then Return
            Dim slot As Integer
            Dim normalizedKey As String = String.Empty
            If Not ViewerSortCommands.TryParseSlotKey(slotKey, slot, normalizedKey) Then Return

            Dim entry As New SortHistoryEntry With {
                .TimestampUtc = If(timestampUtc.HasValue, timestampUtc.Value.ToUniversalTime(), DateTimeOffset.UtcNow),
                .Operation = If(isCopy, "copy", "move"),
                .Slot = slot,
                .Key = normalizedKey,
                .Source = sourcePath,
                .Destination = destinationPath,
                .DestinationFolder = ViewerSortCommands.FolderOfDestination(destinationPath)
            }

            SyncLock _sync
                EnsureLoadedLocked()
                _entries.Add(entry)
                If _entries.Count > MaxEntries Then
                    _entries.RemoveRange(0, _entries.Count - MaxEntries)
                End If
                _pendingWrites.Enqueue(entry)
                If Not _writerActive Then
                    _writerActive = True
                    _writerTask = Task.Run(AddressOf DrainPendingWrites)
                End If
            End SyncLock
        End Sub

        ''' <summary>Waits for queued background history writes to finish (called during viewer teardown).</summary>
        Friend Sub FlushPending(Optional timeoutMs As Integer = 2000)
            Dim t As Task
            SyncLock _sync
                t = _writerTask
            End SyncLock
            If t Is Nothing OrElse t.IsCompleted Then Return
            Try
                t.Wait(Math.Max(0, timeoutMs))
            Catch ex As Exception
                ' Teardown must not throw.
            End Try
        End Sub

        ''' <summary>Reads newest-first entries: live ring buffer when initialized without an override path, otherwise disk.</summary>
        Friend Function ReadLiveOrFile(Optional historyFilePath As String = Nothing) As List(Of SortHistoryEntry)
            If String.IsNullOrEmpty(historyFilePath) Then
                SyncLock _sync
                    If _initialized Then
                        Dim copy As New List(Of SortHistoryEntry)(_entries.Count)
                        For i As Integer = _entries.Count - 1 To 0 Step -1
                            copy.Add(_entries(i))
                        Next
                        Return copy
                    End If
                End SyncLock
                Return ReadEntriesFromFile(DefaultHistoryFilePath(), MaxEntries)
            End If
            Return ReadEntriesFromFile(historyFilePath, MaxEntries)
        End Function

        Private Sub EnsureLoadedLocked()
            If _initialized Then Return
            _initialized = True
            Dim loadedNewestFirst As List(Of SortHistoryEntry) = ReadEntriesFromFile(DefaultHistoryFilePath(), MaxEntries)
            _entries.Clear()
            For i As Integer = loadedNewestFirst.Count - 1 To 0 Step -1
                _entries.Add(loadedNewestFirst(i))
            Next
        End Sub

        Private Sub DrainPendingWrites()
            Dim targetPath As String = DefaultHistoryFilePath()
            Do
                Dim nextEntry As SortHistoryEntry = Nothing
                SyncLock _sync
                    If _pendingWrites.Count = 0 Then
                        _writerActive = False
                        Return
                    End If
                    nextEntry = _pendingWrites.Dequeue()
                End SyncLock
                Try
                    AppendEntryToFile(targetPath, nextEntry, MaxEntries)
                Catch ex As Exception
                    Try
                        AppFileLogger.LogException("Sort history: persist failed", ex)
                    Catch
                    End Try
                End Try
            Loop
        End Sub

        Friend Function ReadEntriesFromFile(filePath As String, Optional maxCount As Integer = MaxEntries) As List(Of SortHistoryEntry)
            Dim result As New List(Of SortHistoryEntry)()
            If String.IsNullOrEmpty(filePath) OrElse Not File.Exists(filePath) Then Return result
            Dim valid As New List(Of SortHistoryEntry)()
            Try
                Using fs As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                    Using sr As New StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks:=True)
                        Dim line As String = sr.ReadLine()
                        While line IsNot Nothing
                            Dim entry As SortHistoryEntry = Nothing
                            If TryParseLine(line, entry) Then valid.Add(entry)
                            line = sr.ReadLine()
                        End While
                    End Using
                End Using
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                Return result
            End Try

            Dim cap As Integer = If(maxCount <= 0, MaxEntries, maxCount)
            Dim startIdx As Integer = Math.Max(0, valid.Count - cap)
            For i As Integer = valid.Count - 1 To startIdx Step -1
                result.Add(valid(i))
            Next
            Return result
        End Function

        Friend Sub AppendEntryToFile(filePath As String, entry As SortHistoryEntry,
                                     Optional maxCount As Integer = MaxEntries,
                                     Optional compactAt As Integer = CompactThreshold)
            If String.IsNullOrEmpty(filePath) OrElse entry Is Nothing Then Return
            Dim dir As String = Path.GetDirectoryName(filePath)
            If Not String.IsNullOrEmpty(dir) Then Directory.CreateDirectory(dir)

            Dim cap As Integer = If(maxCount <= 0, MaxEntries, maxCount)
            Dim threshold As Integer = If(compactAt <= 0, Math.Max(cap, CompactThreshold), Math.Max(cap, compactAt))
            Dim utf8NoBom As New UTF8Encoding(False)

            WithHistoryMutex(
                Sub()
                    Dim line As String = FormatLine(entry) & ControlChars.Lf
                    File.AppendAllText(filePath, line, utf8NoBom)

                    Dim totalLines As Integer = 0
                    Dim parsed As New List(Of SortHistoryEntry)()
                    Using fs As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                        Using sr As New StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks:=True)
                            Dim raw As String = sr.ReadLine()
                            While raw IsNot Nothing
                                If Not String.IsNullOrWhiteSpace(raw) Then
                                    totalLines += 1
                                    Dim parsedEntry As SortHistoryEntry = Nothing
                                    If TryParseLine(raw, parsedEntry) Then parsed.Add(parsedEntry)
                                End If
                                raw = sr.ReadLine()
                            End While
                        End Using
                    End Using

                    If totalLines > threshold Then
                        Dim startIdx As Integer = Math.Max(0, parsed.Count - cap)
                        Dim sb As New StringBuilder()
                        For i As Integer = startIdx To parsed.Count - 1
                            sb.Append(FormatLine(parsed(i))).Append(ControlChars.Lf)
                        Next
                        Sza.AtomicFile.AtomicFile.WriteAllBytes(filePath, utf8NoBom.GetBytes(sb.ToString()))
                    End If
                End Sub)
        End Sub

        Private Sub WithHistoryMutex(action As Action)
            Using gate As New Mutex(False, MutexName)
                Dim acquired As Boolean = False
                Try
                    Try
                        acquired = gate.WaitOne(MutexTimeoutMs)
                    Catch ex As AbandonedMutexException
                        acquired = True
                    End Try
                    If Not acquired Then
                        Throw New IOException("Timed out waiting for sort history lock.")
                    End If
                    action.Invoke()
                Finally
                    If acquired Then
                        Try
                            gate.ReleaseMutex()
                        Catch
                        End Try
                    End If
                End Try
            End Using
        End Sub

    End Module

    ''' <summary>
    ''' Pure validation, settings read/write (closed-viewer oneshot), and JSON response builders
    ''' for <c>sort destinations</c>, <c>sort set</c>, and <c>sort history</c>.
    ''' </summary>
    Friend Module ViewerSortCommands

        Friend Const DestinationsVerb As String = "sort destinations"
        Friend Const SetVerb As String = "sort set"
        Friend Const HistoryVerb As String = "sort history"
        Friend Const DefaultHistoryLimit As Integer = 50
        Friend Const MaxHistoryLimit As Integer = 200
        Friend Const HistoryJsonByteBudget As Integer = 48 * 1024
        Friend Const DestinationsMutexName As String = "Local\SZA.FastMediaSorter.SortDestinations"
        Private Const DestinationsMutexTimeoutMs As Integer = 2000

        Friend Function TryParseSlotKey(key As String, ByRef slot As Integer, ByRef normalizedKey As String) As Boolean
            slot = 0
            normalizedKey = String.Empty
            If String.IsNullOrEmpty(key) Then Return False
            Dim trimmed As String = key.Trim()
            If trimmed.Length <> 1 Then Return False
            Dim ch As Char = trimmed(0)
            If ch = "0"c Then
                slot = 10
                normalizedKey = "0"
                Return True
            End If
            If ch >= "1"c AndAlso ch <= "9"c Then
                slot = AscW(ch) - AscW("0"c)
                normalizedKey = trimmed
                Return True
            End If
            Return False
        End Function

        Friend Function KeyDigitOf(slot As Integer) As String
            If slot = 10 Then Return "0"
            Return slot.ToString(CultureInfo.InvariantCulture)
        End Function

        Friend Function SettingKeyOf(slot As Integer) As String
            Return "MoveOn" & KeyDigitOf(slot)
        End Function

        Friend Function FolderOfDestination(destination As String) As String
            If String.IsNullOrEmpty(destination) Then Return String.Empty
            If destination.IndexOf("://", StringComparison.Ordinal) >= 0 Then
                Dim idx As Integer = destination.LastIndexOf("/"c)
                If idx >= 0 Then Return destination.Substring(0, idx)
                Return destination
            End If
            Try
                Dim dir As String = Path.GetDirectoryName(destination)
                Return If(dir, String.Empty)
            Catch
                Return String.Empty
            End Try
        End Function

        Friend Function TryResolveTargetPath(workingDir As String, rawPath As String, ByRef resolved As String) As Boolean
            resolved = Nothing
            If String.IsNullOrWhiteSpace(rawPath) Then Return False
            Dim trimmed As String = rawPath.Trim()
            For Each ch As Char In trimmed
                If Char.IsControl(ch) Then Return False
            Next
            If OpenTargets.Classify(trimmed) = OpenTargetClass.Internal Then Return False
            If ResourceLocator.IsLocator(trimmed) Then
                resolved = trimmed
                Return True
            End If
            If trimmed.IndexOf("://", StringComparison.Ordinal) >= 0 Then
                Return False
            End If
            Try
                Dim fullPath As String
                If Path.IsPathFullyQualified(trimmed) Then
                    fullPath = Path.GetFullPath(trimmed)
                Else
                    Dim baseDir As String = If(String.IsNullOrWhiteSpace(workingDir), Environment.CurrentDirectory, workingDir)
                    fullPath = Path.GetFullPath(Path.Combine(baseDir, trimmed))
                End If
                resolved = SlotHealthPolicy.NormalizeSlotPath(fullPath)
                Return Not String.IsNullOrEmpty(resolved)
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse
                                       TypeOf ex Is PathTooLongException
                resolved = Nothing
                Return False
            End Try
        End Function

        Friend Function TryParseIsoTimestamp(value As String, ByRef resultUtc As DateTimeOffset) As Boolean
            resultUtc = DateTimeOffset.MinValue
            If String.IsNullOrWhiteSpace(value) Then Return False
            Dim trimmed As String = value.Trim()
            If trimmed.IndexOf("T"c) < 0 AndAlso trimmed.IndexOf("t"c) < 0 AndAlso trimmed.IndexOf(" "c) < 0 Then
                Return False
            End If
            Dim hasOffset As Boolean = trimmed.EndsWith("Z", StringComparison.OrdinalIgnoreCase) OrElse
                                       System.Text.RegularExpressions.Regex.IsMatch(trimmed, "[+-]\d{2}:\d{2}$")
            Dim styles As DateTimeStyles = If(hasOffset, DateTimeStyles.RoundtripKind, DateTimeStyles.AssumeUniversal Or DateTimeStyles.AdjustToUniversal)
            Dim parsed As DateTimeOffset
            If Not DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, styles, parsed) Then Return False
            resultUtc = parsed.ToUniversalTime()
            Return True
        End Function

        Friend Function TryParseHistoryOptions(parsed As AppParsedCommand, ByRef limit As Integer,
                                               ByRef sinceUtc As DateTimeOffset?, ByRef refusal As AppCommandRefusal) As Boolean
            limit = DefaultHistoryLimit
            sinceUtc = Nothing
            refusal = Nothing
            If parsed Is Nothing Then Return True

            If parsed.Has("last") Then
                Dim rawLast As String = parsed.Value("last")
                Dim n As Integer
                If Not Integer.TryParse(rawLast, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, n) OrElse
                   n < 1 OrElse n > MaxHistoryLimit Then
                    refusal = AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--last", parsed.Command, AppExitCode.Usage)
                    Return False
                End If
                limit = n
            End If

            If parsed.Has("since") Then
                Dim rawSince As String = parsed.Value("since")
                Dim ts As DateTimeOffset
                If Not TryParseIsoTimestamp(rawSince, ts) Then
                    refusal = AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--since", parsed.Command, AppExitCode.Usage)
                    Return False
                End If
                sinceUtc = ts
            End If

            Return True
        End Function

        Friend Function ValidateArguments(parsed As AppParsedCommand, workingDir As String, ByRef refusal As AppCommandRefusal) As Boolean
            refusal = Nothing
            If parsed Is Nothing OrElse parsed.Command Is Nothing Then Return True

            Select Case parsed.Command.Name
                Case SetVerb
                    Dim slot As Integer
                    Dim key As String = String.Empty
                    If Not TryParseSlotKey(parsed.Value("slot"), slot, key) Then
                        refusal = AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--slot", parsed.Command, AppExitCode.Usage)
                        Return False
                    End If
                    If parsed.Has("path") Then
                        Dim resolved As String = Nothing
                        If Not TryResolveTargetPath(workingDir, parsed.Value("path"), resolved) Then
                            refusal = AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailBadValue, "--path", parsed.Command, AppExitCode.Usage)
                            Return False
                        End If
                    End If
                    Return True
                Case HistoryVerb
                    Dim limit As Integer
                    Dim sinceUtc As DateTimeOffset? = Nothing
                    Return TryParseHistoryOptions(parsed, limit, sinceUtc, refusal)
                Case Else
                    Return True
            End Select
        End Function

        Friend Function DestinationsData(slotsByIndex As IReadOnlyList(Of String)) As AppJsonValue
            Dim items As AppJsonValue = AppCommandsProtocol.JsonArr()
            Dim configuredCount As Integer = 0
            For slot As Integer = 1 To 10
                Dim raw As String = String.Empty
                If slotsByIndex IsNot Nothing AndAlso slotsByIndex.Count >= slot Then
                    raw = If(slotsByIndex(slot - 1), String.Empty)
                End If
                Dim normalized As String = SlotHealthPolicy.NormalizeSlotPath(raw)
                Dim configured As Boolean = Not String.IsNullOrWhiteSpace(normalized)
                If configured Then configuredCount += 1

                Dim row As AppJsonValue = AppCommandsProtocol.JsonObj()
                row.Add("slot", AppJsonValue.Number(CLng(slot)))
                row.Add("key", AppJsonValue.Text(KeyDigitOf(slot)))
                row.Add("settingKey", AppJsonValue.Text(SettingKeyOf(slot)))
                row.Add("path", AppJsonValue.Text(normalized))
                row.Add("configured", AppJsonValue.Flag(configured))
                items.Add(row)
            Next

            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("slots", items)
            data.Add("configuredCount", AppJsonValue.Number(CLng(configuredCount)))
            Return data
        End Function

        Friend Function DestinationsResponse(requestId As String, slotsByIndex As IReadOnlyList(Of String)) As AppCommandResponse
            Dim data As AppJsonValue = DestinationsData(slotsByIndex)
            Dim count As Integer = AppCommandsProtocol.GetInt(data, "configuredCount", 0)
            Return AppCommandsProtocol.DoneResponse(requestId,
                Localization.TF("Настроено папок сортировки: {0} из 10.", count), data)
        End Function

        Friend Function ReadDestinationsFromSettingsResponse(requestId As String) As AppCommandResponse
            Dim slots(9) As String
            For slot As Integer = 1 To 10
                Dim keyDigit As String = KeyDigitOf(slot)
                Dim raw As String = Interaction.GetSetting(App_name, Second_App_Name, "MoveOn" & keyDigit, "")
                slots(slot - 1) = SlotHealthPolicy.NormalizeSlotPath(raw)
            Next
            Return DestinationsResponse(requestId, slots)
        End Function

        Friend Function SetSlotData(slot As Integer, normalizedPath As String, changed As Boolean) As AppJsonValue
            Dim clean As String = SlotHealthPolicy.NormalizeSlotPath(normalizedPath)
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("slot", AppJsonValue.Number(CLng(slot)))
            data.Add("key", AppJsonValue.Text(KeyDigitOf(slot)))
            data.Add("settingKey", AppJsonValue.Text(SettingKeyOf(slot)))
            data.Add("path", AppJsonValue.Text(clean))
            data.Add("configured", AppJsonValue.Flag(Not String.IsNullOrWhiteSpace(clean)))
            data.Add("changed", AppJsonValue.Flag(changed))
            Return data
        End Function

        Friend Function SetSlotResponse(requestId As String, slot As Integer, normalizedPath As String, changed As Boolean) As AppCommandResponse
            Dim clean As String = SlotHealthPolicy.NormalizeSlotPath(normalizedPath)
            Dim key As String = KeyDigitOf(slot)
            Dim message As String = If(String.IsNullOrWhiteSpace(clean),
                Localization.TF("Папка сортировки для клавиши {0} очищена.", key),
                Localization.TF("Папка сортировки для клавиши {0} обновлена.", key))
            Return AppCommandsProtocol.DoneResponse(requestId, message, SetSlotData(slot, clean, changed))
        End Function

        Friend Function SetDestinationInSettingsResponse(requestId As String, parsed As AppParsedCommand, workingDir As String) As AppCommandResponse
            Dim refusal As AppCommandRefusal = Nothing
            If Not ValidateArguments(parsed, workingDir, refusal) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, refusal.Reason, AppCommandsText.ForRefusal(refusal))
            End If

            Dim slot As Integer
            Dim keyDigit As String = String.Empty
            TryParseSlotKey(parsed.Value("slot"), slot, keyDigit)

            Dim targetPath As String = String.Empty
            If Not parsed.Flag("clear") Then
                TryResolveTargetPath(workingDir, parsed.Value("path"), targetPath)
            End If

            Dim changed As Boolean = False
            Try
                Using gate As New Mutex(False, DestinationsMutexName)
                    Dim acquired As Boolean = False
                    Try
                        Try
                            acquired = gate.WaitOne(DestinationsMutexTimeoutMs)
                        Catch ex As AbandonedMutexException
                            acquired = True
                        End Try
                        If Not acquired Then
                            Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Busy, AppCommandsText.ForReason(AppCommandReason.Busy))
                        End If

                        Dim previousRaw As String = Interaction.GetSetting(App_name, Second_App_Name, "MoveOn" & keyDigit, "")
                        Dim previousNormalized As String = SlotHealthPolicy.NormalizeSlotPath(previousRaw)
                        changed = Not String.Equals(previousNormalized, targetPath, StringComparison.Ordinal)
                        Interaction.SaveSetting(App_name, Second_App_Name, "MoveOn" & keyDigit, targetPath)
                    Finally
                        If acquired Then
                            Try
                                gate.ReleaseMutex()
                            Catch
                            End Try
                        End If
                    End Try
                End Using
            Catch ex As Exception When TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException OrElse
                                       TypeOf ex Is System.Security.SecurityException
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error], AppCommandsText.ForReason(AppCommandReason.[Error]))
            End Try

            Return SetSlotResponse(requestId, slot, targetPath, changed)
        End Function

        Friend Function HistoryData(entriesNewestFirst As IReadOnlyList(Of SortHistoryEntry), limit As Integer,
                                      sinceUtc As DateTimeOffset?, Optional byteBudget As Integer = HistoryJsonByteBudget) As AppJsonValue
            Dim items As AppJsonValue = AppCommandsProtocol.JsonArr()
            Dim truncated As Boolean = False
            Dim cap As Integer = Math.Max(1, Math.Min(MaxHistoryLimit, limit))
            Dim budget As Integer = Math.Max(256, byteBudget)
            Dim usedBytes As Integer = 64 ' wrapper JSON overhead

            If entriesNewestFirst IsNot Nothing Then
                For Each entry As SortHistoryEntry In entriesNewestFirst
                    If entry Is Nothing Then Continue For
                    If sinceUtc.HasValue AndAlso entry.TimestampUtc <= sinceUtc.Value Then Continue For
                    If items.Items.Count >= cap Then Exit For

                    Dim row As AppJsonValue = AppCommandsProtocol.JsonObj()
                    row.Add("timestamp", AppJsonValue.Text(entry.TimestampUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)))
                    row.Add("operation", AppJsonValue.Text(entry.Operation))
                    row.Add("slot", AppJsonValue.Number(CLng(entry.Slot)))
                    row.Add("key", AppJsonValue.Text(entry.Key))
                    row.Add("source", AppJsonValue.Text(entry.Source))
                    row.Add("destination", AppJsonValue.Text(entry.Destination))
                    row.Add("destinationFolder", AppJsonValue.Text(entry.DestinationFolder))

                    Dim itemBytes As Integer = Encoding.UTF8.GetByteCount(AppCommandsProtocol.ToJsonLine(row)) + 1
                    If items.Items.Count > 0 AndAlso usedBytes + itemBytes > budget Then
                        truncated = True
                        Exit For
                    End If
                    If usedBytes + itemBytes > budget Then
                        truncated = True
                        Exit For
                    End If
                    usedBytes += itemBytes
                    items.Add(row)
                Next
            End If

            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("entries", items)
            data.Add("count", AppJsonValue.Number(CLng(items.Items.Count)))
            data.Add("truncated", AppJsonValue.Flag(truncated))
            Return data
        End Function

        Friend Function HistoryResponse(requestId As String, parsed As AppParsedCommand,
                                        Optional historyFilePath As String = Nothing,
                                        Optional useLiveStore As Boolean = False) As AppCommandResponse
            Dim limit As Integer
            Dim sinceUtc As DateTimeOffset? = Nothing
            Dim refusal As AppCommandRefusal = Nothing
            If Not TryParseHistoryOptions(parsed, limit, sinceUtc, refusal) Then
                Return AppCommandsProtocol.ReasonResponse(requestId, refusal.Reason, AppCommandsText.ForRefusal(refusal))
            End If

            Dim entries As List(Of SortHistoryEntry) = If(useLiveStore,
                SortHistoryStore.ReadLiveOrFile(Nothing),
                SortHistoryStore.ReadEntriesFromFile(If(String.IsNullOrEmpty(historyFilePath), SortHistoryStore.DefaultHistoryFilePath(), historyFilePath),
                                                     SortHistoryStore.MaxEntries))
            Dim data As AppJsonValue = HistoryData(entries, limit, sinceUtc)
            Dim count As Integer = AppCommandsProtocol.GetInt(data, "count", 0)
            Return AppCommandsProtocol.DoneResponse(requestId,
                Localization.TF("Записей истории сортировки: {0}.", count), data)
        End Function

    End Module

End Namespace
#End If
