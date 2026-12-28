#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports Xunit
Imports fmsl.AppCommands

''' <summary>FMSWIN-1233: unit tests for the viewer's local sort destination and history CLI verbs.</summary>
Public Class ViewerSortCommandsTests

    Private Shared Function ParseOk(ParamArray args As String()) As ParsedCommand
        Dim parsed As ParsedCommand = Nothing
        Dim refusal As ParseRefusal = CommandLineParser.Parse(args, ViewerCommandTable.Build(), parsed)
        Assert.True(refusal Is Nothing, "refused: " & If(refusal Is Nothing, "", refusal.Detail & " " & refusal.Token))
        Return parsed
    End Function

    Private Shared Function ParseFail(ParamArray args As String()) As ParseRefusal
        Dim parsed As ParsedCommand = Nothing
        Dim refusal As ParseRefusal = CommandLineParser.Parse(args, ViewerCommandTable.Build(), parsed)
        Assert.NotNull(refusal)
        Return refusal
    End Function

    Private Shared Function Req(command As String, ParamArray args As String()) As CommandRequest
        Dim r As New CommandRequest With {.Command = command, .Origin = "cli", .RequestId = Guid.NewGuid().ToString("D")}
        If args IsNot Nothing Then r.Args.AddRange(args)
        Return r
    End Function

    <Fact>
    Public Sub Manifest_DeclaresThreeLocalSortVerbsInVersion115()
        Dim manifest As CommandManifest = ViewerCommandTable.Build()
        Assert.Equal("1.19", manifest.CliVersion)
        Assert.Equal("1.15", ViewerCommandTable.SortSince)

        Dim dest As CommandSpec = manifest.Find("sort destinations")
        Assert.NotNull(dest)
        Assert.Equal("1.15", dest.Since)
        Assert.Equal("oneshot", dest.ColdStart)
        Assert.Equal(CommandRisk.ReadsUserData, dest.Risk)
        Assert.Null(dest.Remote)
        Assert.True(dest.Idempotent)
        Assert.True(ViewerCommandTable.IgnoresBusy(dest.Name))

        Dim setSpec As CommandSpec = manifest.Find("sort set")
        Assert.NotNull(setSpec)
        Assert.Equal("1.15", setSpec.Since)
        Assert.Equal("oneshot", setSpec.ColdStart)
        Assert.Equal(CommandRisk.WritesUserData, setSpec.Risk)
        Assert.Null(setSpec.Remote)
        Assert.True(setSpec.Idempotent)
        Assert.False(ViewerCommandTable.IgnoresBusy(setSpec.Name))
        Assert.Equal({"1", "2", "3", "4", "5", "6", "7", "8", "9", "0"},
                     setSpec.Args.Single(Function(a) a.Name = "slot").Values)
        Assert.Single(setSpec.OneOf)
        Assert.Equal({"path", "clear"}, setSpec.OneOf(0))

        Dim hist As CommandSpec = manifest.Find("sort history")
        Assert.NotNull(hist)
        Assert.Equal("1.15", hist.Since)
        Assert.Equal("oneshot", hist.ColdStart)
        Assert.Equal(CommandRisk.ReadsUserData, hist.Risk)
        Assert.Null(hist.Remote)
        Assert.True(hist.Idempotent)
        Assert.True(ViewerCommandTable.IgnoresBusy(hist.Name))
    End Sub

    <Fact>
    Public Sub Sort_Word_Is_Reserved_First_Word()
        Assert.True(ViewerCommandTable.IsCommandLine({"sort", "destinations"}))
        Assert.True(ViewerCommandTable.IsCommandLine({"sort", "set", "--slot", "1", "--clear"}))
        Assert.True(ViewerCommandTable.IsCommandLine({"sort", "history"}))
    End Sub

    <Fact>
    Public Sub AllowAppCommands_Gates_All_Three_Sort_Verbs()
        Dim manifest As CommandManifest = ViewerCommandTable.Build()
        Assert.Equal(CommandReasons.SwitchOff, CommandDispatch.Decide(Req("sort destinations"), manifest, False, False, False).RefusalReason)
        Assert.Equal(CommandReasons.SwitchOff, CommandDispatch.Decide(Req("sort set", "--slot", "1", "--clear"), manifest, False, False, False).RefusalReason)
        Assert.Equal(CommandReasons.SwitchOff, CommandDispatch.Decide(Req("sort history"), manifest, False, False, False).RefusalReason)

        Assert.Null(CommandDispatch.Decide(Req("sort destinations"), manifest, True, False, False).RefusalReason)
        Assert.Null(CommandDispatch.Decide(Req("sort set", "--slot", "1", "--clear"), manifest, True, False, False).RefusalReason)
        Assert.Null(CommandDispatch.Decide(Req("sort history"), manifest, True, False, False).RefusalReason)
    End Sub

    <Fact>
    Public Sub Parser_And_Validator_Check_Slot_Path_And_History_Options()
        Assert.Equal(CommandLineParser.DetailBadValue, ParseFail("sort", "set", "--slot", "10", "--clear").Detail)
        Assert.Equal(CommandLineParser.DetailMissingArgument, ParseFail("sort", "set", "--slot", "1").Detail)
        Assert.Equal(CommandLineParser.DetailExtraValue, ParseFail("sort", "set", "--slot", "1", "--path", "C:\a", "--clear").Detail)

        Dim refusal As ParseRefusal = Nothing
        Dim workDir As String = Path.GetTempPath().TrimEnd("\"c)
        Assert.True(ViewerSortCommands.ValidateArguments(ParseOk("sort", "set", "--slot", "0", "--path", "sub\dest"), workDir, refusal))
        Assert.False(ViewerSortCommands.ValidateArguments(ParseOk("sort", "set", "--slot", "1", "--path", "   "), workDir, refusal))
        Assert.False(ViewerSortCommands.ValidateArguments(ParseOk("sort", "set", "--slot", "1", "--path", "::fms-show-window::"), workDir, refusal))
        Assert.False(ViewerSortCommands.ValidateArguments(ParseOk("sort", "set", "--slot", "1", "--path", "C:\bad" & vbLf & "path"), workDir, refusal))

        Dim resolved As String = Nothing
        Assert.True(ViewerSortCommands.TryResolveTargetPath(workDir, "relative\folder", resolved))
        Assert.Equal(Path.GetFullPath(Path.Combine(workDir, "relative\folder")), resolved)
        Assert.True(ViewerSortCommands.TryResolveTargetPath(workDir, "sftp://user@host:22/photos", resolved))
        Assert.Equal("sftp://user@host:22/photos", resolved)

        Assert.False(ViewerSortCommands.ValidateArguments(ParseOk("sort", "history", "--last", "0"), workDir, refusal))
        Assert.False(ViewerSortCommands.ValidateArguments(ParseOk("sort", "history", "--last", "201"), workDir, refusal))
        Assert.False(ViewerSortCommands.ValidateArguments(ParseOk("sort", "history", "--since", "not-a-timestamp"), workDir, refusal))
        Assert.True(ViewerSortCommands.ValidateArguments(ParseOk("sort", "history", "--last", "25", "--since", "2026-12-25T10:00:00Z"), workDir, refusal))
    End Sub

    <Fact>
    Public Sub DestinationsData_Maps_Hotkey_Order_And_MoveOn0_For_Slot_10()
        Dim slots(9) As String
        slots(0) = "D:\Keep "
        slots(9) = "D:\Archive"

        Dim data As JsonObject = ViewerSortCommands.DestinationsData(slots)
        Assert.Equal(2, data.GetInt("configuredCount", -1))

        Dim listObj As Object = Nothing
        Assert.True(data.TryGet("slots", listObj))
        Dim list = DirectCast(listObj, List(Of Object))
        Assert.Equal(10, list.Count)

        Dim first = DirectCast(list(0), JsonObject)
        Assert.Equal(1, first.GetInt("slot", 0))
        Assert.Equal("1", first.GetString("key"))
        Assert.Equal("MoveOn1", first.GetString("settingKey"))
        Assert.Equal("D:\Keep", first.GetString("path"))
        Assert.True(first.GetBool("configured", False))

        Dim last = DirectCast(list(9), JsonObject)
        Assert.Equal(10, last.GetInt("slot", 0))
        Assert.Equal("0", last.GetString("key"))
        Assert.Equal("MoveOn0", last.GetString("settingKey"))
        Assert.Equal("D:\Archive", last.GetString("path"))
        Assert.True(last.GetBool("configured", False))
    End Sub

    <Fact>
    Public Sub SetSlotData_Reports_Cleared_And_Updated_State()
        Dim updated As JsonObject = ViewerSortCommands.SetSlotData(10, "D:\Zero", True)
        Assert.Equal(10, updated.GetInt("slot", 0))
        Assert.Equal("0", updated.GetString("key"))
        Assert.Equal("MoveOn0", updated.GetString("settingKey"))
        Assert.Equal("D:\Zero", updated.GetString("path"))
        Assert.True(updated.GetBool("configured", False))
        Assert.True(updated.GetBool("changed", False))

        Dim cleared As JsonObject = ViewerSortCommands.SetSlotData(3, "", False)
        Assert.Equal(3, cleared.GetInt("slot", 0))
        Assert.Equal("3", cleared.GetString("key"))
        Assert.Equal("MoveOn3", cleared.GetString("settingKey"))
        Assert.Equal("", cleared.GetString("path"))
        Assert.False(cleared.GetBool("configured", True))
        Assert.False(cleared.GetBool("changed", True))
    End Sub

    <Fact>
    Public Sub SortHistoryStore_RoundTrips_Ignores_Malformed_Compacts_Filters_And_Truncates()
        Dim tempDir As String = Path.Combine(Path.GetTempPath(), "fms-sort-hist-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tempDir)
        Dim histFile As String = Path.Combine(tempDir, "sort-history.jsonl")
        Try
            Dim baseTime As New DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero)
            File.WriteAllText(histFile, "{bad json" & ControlChars.Lf & "{}" & ControlChars.Lf, New UTF8Encoding(False))

            For i As Integer = 1 To 12
                Dim entry As New SortHistoryEntry With {
                    .TimestampUtc = baseTime.AddMinutes(i),
                    .Operation = If(i Mod 2 = 0, "copy", "move"),
                    .Slot = If(i = 12, 10, ((i - 1) Mod 9) + 1),
                    .Key = ViewerSortCommands.KeyDigitOf(If(i = 12, 10, ((i - 1) Mod 9) + 1)),
                    .Source = "C:\in\photo_" & i.ToString() & ".jpg",
                    .Destination = "D:\out\photo_" & i.ToString() & ".jpg",
                    .DestinationFolder = "D:\out"
                }
                SortHistoryStore.AppendEntryToFile(histFile, entry, maxCount:=5, compactAt:=6)
            Next

            ' The file is trimmed only when it passes compactAt, so it holds up to 6 lines; the reader applies the cap.
            Assert.True(File.ReadAllLines(histFile).Length <= 6)
            Dim readBack As List(Of SortHistoryEntry) = SortHistoryStore.ReadEntriesFromFile(histFile, maxCount:=5)
            Assert.Equal(5, readBack.Count)
            Assert.Equal("C:\in\photo_12.jpg", readBack(0).Source)
            Assert.Equal("0", readBack(0).Key)
            Assert.Equal("copy", readBack(0).Operation)
            Assert.True(readBack(0).TimestampUtc > readBack(1).TimestampUtc)

            Dim sinceData As JsonObject = ViewerSortCommands.HistoryData(readBack, 50, baseTime.AddMinutes(10))
            Assert.Equal(2, sinceData.GetInt("count", -1))
            Assert.False(sinceData.GetBool("truncated", True))

            Dim tinyBudgetData As JsonObject = ViewerSortCommands.HistoryData(readBack, 50, Nothing, byteBudget:=350)
            Assert.True(tinyBudgetData.GetBool("truncated", False))
            Assert.True(tinyBudgetData.GetInt("count", 0) >= 1)
            Assert.True(tinyBudgetData.GetInt("count", 99) < readBack.Count)
        Finally
            Try
                If Directory.Exists(tempDir) Then Directory.Delete(tempDir, recursive:=True)
            Catch
            End Try
        End Try
    End Sub

    <Fact>
    Public Sub SortHistoryStore_CompactWritesByteIdenticalUtf8NoBomLf()
        Dim tempDir As String = Path.Combine(Path.GetTempPath(), "fms-sort-hist-bytes-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tempDir)
        Dim histFile As String = Path.Combine(tempDir, "sort-history.jsonl")
        Try
            Dim utf8NoBom As New UTF8Encoding(False)
            Dim t0 As New DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero)
            Dim e1 As New SortHistoryEntry With {.TimestampUtc = t0, .Operation = "move", .Slot = 1, .Key = "1", .Source = "C:\in\1.jpg", .Destination = "D:\out\1.jpg", .DestinationFolder = "D:\out"}
            Dim e2 As New SortHistoryEntry With {.TimestampUtc = t0.AddMinutes(1), .Operation = "copy", .Slot = 2, .Key = "2", .Source = "C:\in\2.jpg", .Destination = "D:\out\2.jpg", .DestinationFolder = "D:\out"}
            Dim e3 As New SortHistoryEntry With {.TimestampUtc = t0.AddMinutes(2), .Operation = "move", .Slot = 3, .Key = "3", .Source = "C:\in\3.jpg", .Destination = "D:\out\3.jpg", .DestinationFolder = "D:\out"}
            File.WriteAllText(histFile, SortHistoryStore.FormatLine(e1) & ControlChars.Lf & SortHistoryStore.FormatLine(e2) & ControlChars.Lf, utf8NoBom)

            ' totalLines = 3 > threshold = Math.Max(2, 2) = 2 forces compaction through AtomicFile.WriteAllBytes.
            SortHistoryStore.AppendEntryToFile(histFile, e3, maxCount:=2, compactAt:=2)

            Dim expected As Byte() = utf8NoBom.GetBytes(
                SortHistoryStore.FormatLine(e2) & ControlChars.Lf &
                SortHistoryStore.FormatLine(e3) & ControlChars.Lf)
            Assert.Equal(expected, File.ReadAllBytes(histFile))
            Assert.Empty(Directory.GetFiles(tempDir, "*.tmp"))
        Finally
            Try
                If Directory.Exists(tempDir) Then Directory.Delete(tempDir, recursive:=True)
            Catch
            End Try
        End Try
    End Sub

    <Fact>
    Public Sub SortHistoryStore_CompactRetriesTransientLockAndLeavesNoTemp()
        Dim tempDir As String = Path.Combine(Path.GetTempPath(), "fms-sort-hist-retry-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tempDir)
        Dim histFile As String = Path.Combine(tempDir, "sort-history.jsonl")
        Try
            Dim utf8NoBom As New UTF8Encoding(False)
            Dim t0 As New DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero)
            Dim e1 As New SortHistoryEntry With {.TimestampUtc = t0, .Operation = "move", .Slot = 1, .Key = "1", .Source = "C:\in\1.jpg", .Destination = "D:\out\1.jpg", .DestinationFolder = "D:\out"}
            Dim e2 As New SortHistoryEntry With {.TimestampUtc = t0.AddMinutes(1), .Operation = "copy", .Slot = 2, .Key = "2", .Source = "C:\in\2.jpg", .Destination = "D:\out\2.jpg", .DestinationFolder = "D:\out"}
            Dim e3 As New SortHistoryEntry With {.TimestampUtc = t0.AddMinutes(2), .Operation = "move", .Slot = 3, .Key = "3", .Source = "C:\in\3.jpg", .Destination = "D:\out\3.jpg", .DestinationFolder = "D:\out"}
            File.WriteAllText(histFile, SortHistoryStore.FormatLine(e1) & ControlChars.Lf & SortHistoryStore.FormatLine(e2) & ControlChars.Lf, utf8NoBom)

            Dim locked As New ManualResetEventSlim(False)
            Dim release As New ManualResetEventSlim(False)
            Dim holder As Task = Task.Run(
                Sub()
                    Using fs As New FileStream(histFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                        locked.Set()
                        release.Wait(2000)
                    End Using
                End Sub)
            Assert.True(locked.Wait(2000))
            Dim releaser As Task = Task.Run(
                Sub()
                    Thread.Sleep(120)
                    release.Set()
                End Sub)

            ' totalLines = 3 > threshold = 2 forces compaction replace while FileShare.ReadWrite blocks rename briefly.
            SortHistoryStore.AppendEntryToFile(histFile, e3, maxCount:=2, compactAt:=2)
            Task.WaitAll(holder, releaser)

            Dim lines As List(Of SortHistoryEntry) = SortHistoryStore.ReadEntriesFromFile(histFile, maxCount:=5)
            Assert.Equal(2, lines.Count)
            Assert.Equal("C:\in\3.jpg", lines(0).Source)
            Assert.Equal("C:\in\2.jpg", lines(1).Source)
            Assert.Empty(Directory.GetFiles(tempDir, "*.tmp"))
        Finally
            Try
                If Directory.Exists(tempDir) Then Directory.Delete(tempDir, recursive:=True)
            Catch
            End Try
        End Try
    End Sub

    <Fact>
    Public Sub SortHistoryStore_CompactOnPersistentLockThrowsKeepsValidLinesAndLeaksNoTemp()
        Dim tempDir As String = Path.Combine(Path.GetTempPath(), "fms-sort-hist-lock-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tempDir)
        Dim histFile As String = Path.Combine(tempDir, "sort-history.jsonl")
        Try
            Dim utf8NoBom As New UTF8Encoding(False)
            Dim t0 As New DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero)
            Dim e1 As New SortHistoryEntry With {.TimestampUtc = t0, .Operation = "move", .Slot = 1, .Key = "1", .Source = "C:\in\1.jpg", .Destination = "D:\out\1.jpg", .DestinationFolder = "D:\out"}
            Dim e2 As New SortHistoryEntry With {.TimestampUtc = t0.AddMinutes(1), .Operation = "copy", .Slot = 2, .Key = "2", .Source = "C:\in\2.jpg", .Destination = "D:\out\2.jpg", .DestinationFolder = "D:\out"}
            Dim e3 As New SortHistoryEntry With {.TimestampUtc = t0.AddMinutes(2), .Operation = "move", .Slot = 3, .Key = "3", .Source = "C:\in\3.jpg", .Destination = "D:\out\3.jpg", .DestinationFolder = "D:\out"}
            File.WriteAllText(histFile, SortHistoryStore.FormatLine(e1) & ControlChars.Lf & SortHistoryStore.FormatLine(e2) & ControlChars.Lf, utf8NoBom)

            ' FileShare.ReadWrite lets AppendAllText succeed (3 lines > threshold 2) while blocking AtomicFile's rename.
            Using holder As New FileStream(histFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                Dim ex As Exception = Xunit.Record.Exception(Sub() SortHistoryStore.AppendEntryToFile(histFile, e3, maxCount:=2, compactAt:=2))
                Assert.NotNull(ex)
                Assert.True(TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException)
            End Using

            Assert.Equal(3, SortHistoryStore.ReadEntriesFromFile(histFile, maxCount:=5).Count)
            Assert.Empty(Directory.GetFiles(tempDir, "*.tmp"))
        Finally
            Try
                If Directory.Exists(tempDir) Then Directory.Delete(tempDir, recursive:=True)
            Catch
            End Try
        End Try
    End Sub

End Class
#End If
