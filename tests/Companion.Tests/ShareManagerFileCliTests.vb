Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports FastMediaSorterCompanion
Imports FastMediaSorterCompanion.AppCommands
Imports Xunit
Imports Sza.AppCommandsKit

''' <summary>
''' Unit tests for <see cref="ShareManagerFileCli"/> (FMSWIN-0801):
''' unambiguous/ambiguous device matching, CLI argument validation, and wait timeout calculation.
''' </summary>
Public Class ShareManagerFileCliTests

    Private Shared Function ParseKit(words As String(), ByRef parsed As AppParsedCommand) As AppCommandRefusal
        Dim result As AppCommandParseResult = AppCommandParser.Parse(
            ShareManagerCommandTable.BuildForParse(), words, AppCommandsProtocol.FmsParseOptions)
        parsed = result.Parsed
        Return result.Refusal
    End Function

    Private Shared Function Dev(id As String, name As String, Optional product As String = "fms-windows") As ExchangeDeviceRecord
        Return New ExchangeDeviceRecord("{}", id, name, product, "1.0", "Windows", New String() {"file-inbox"}, "online", "")
    End Function

    <Fact>
    Public Sub ResolveTargetDevice_follows_id_exact_name_and_substring_precedence_and_excludes_self()
        Dim ownId As String = ExchangeIds.NewId()
        Dim phoneId As String = ExchangeIds.NewId()
        Dim tabletId As String = ExchangeIds.NewId()
        Dim desktopId As String = ExchangeIds.NewId()
        Dim list As New List(Of ExchangeDeviceRecord) From {
            Dev(ownId, "My Laptop"),
            Dev(phoneId, "Galaxy Phone"),
            Dev(tabletId, "Kitchen Tablet"),
            Dev(desktopId, "Kitchen Desktop")
        }

        ' Self excluded even if queried by exact own ID or name
        Assert.Equal(FileTargetMatchKind.NotFound, ShareManagerFileCli.ResolveTargetDevice(list, ownId, ownId).Kind)
        Assert.Equal(FileTargetMatchKind.NotFound, ShareManagerFileCli.ResolveTargetDevice(list, ownId, "My Laptop").Kind)

        ' Exact ID
        Dim byId As FileTargetResolution = ShareManagerFileCli.ResolveTargetDevice(list, ownId, phoneId)
        Assert.Equal(FileTargetMatchKind.Matched, byId.Kind)
        Assert.Equal(phoneId, byId.Device.DeviceId)

        ' Exact display name (case-insensitive)
        Dim byExactName As FileTargetResolution = ShareManagerFileCli.ResolveTargetDevice(list, ownId, "galaxy phone")
        Assert.Equal(FileTargetMatchKind.Matched, byExactName.Kind)
        Assert.Equal(phoneId, byExactName.Device.DeviceId)

        ' Unambiguous substring
        Dim bySub As FileTargetResolution = ShareManagerFileCli.ResolveTargetDevice(list, ownId, "Tab")
        Assert.Equal(FileTargetMatchKind.Matched, bySub.Kind)
        Assert.Equal(tabletId, bySub.Device.DeviceId)

        ' Ambiguous substring names all matching candidates
        Dim amb As FileTargetResolution = ShareManagerFileCli.ResolveTargetDevice(list, ownId, "Kitchen")
        Assert.Equal(FileTargetMatchKind.Ambiguous, amb.Kind)
        Assert.Equal(2, amb.Candidates.Count)
        Dim summary As String = amb.FormatCandidates()
        Assert.Contains("Kitchen Tablet - " & ProductNames.Full & " (" & tabletId & ")", summary)
        Assert.Contains("Kitchen Desktop - " & ProductNames.Full & " (" & desktopId & ")", summary)

        ' Ambiguous exact duplicate names
        Dim dupList As New List(Of ExchangeDeviceRecord) From {
            Dev(phoneId, "Work PC"),
            Dev(tabletId, "work pc")
        }
        Dim dupAmb As FileTargetResolution = ShareManagerFileCli.ResolveTargetDevice(dupList, ownId, "Work PC")
        Assert.Equal(FileTargetMatchKind.Ambiguous, dupAmb.Kind)
        Assert.Equal(2, dupAmb.Candidates.Count)
    End Sub

    <Fact>
    Public Sub ValidateArguments_accepts_repeated_file_options_and_enforces_limits_paths_timeout_and_id()
        Dim tmpDir As String = Path.Combine(Path.GetTempPath(), "fms-filecli-test-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tmpDir)
        Try
            Dim f1 As String = Path.Combine(tmpDir, "a.txt")
            Dim f2 As String = Path.Combine(tmpDir, "b.txt")
            File.WriteAllText(f1, "1")
            File.WriteAllText(f2, "2")

            Dim parsed As AppParsedCommand = Nothing
            Assert.Null(ParseKit({"file", "send", "--device", "Phone", "--file", "a.txt", "--file", f2, "--wait", "--timeout", "120"}, parsed))

            Dim refusal As AppCommandRefusal = Nothing
            Assert.True(ShareManagerFileCli.ValidateArguments(parsed, refusal, tmpDir))
            Assert.Null(refusal)
            Assert.Equal(150000L, ShareManagerFileCli.ClientWaitBoundMs(parsed))

            ' Missing file refused
            Dim missingParsed As AppParsedCommand = Nothing
            Assert.Null(ParseKit({"file", "send", "--device", "Phone", "--file", "missing.txt"}, missingParsed))
            Assert.False(ShareManagerFileCli.ValidateArguments(missingParsed, refusal, tmpDir))
            Assert.Equal("--file", refusal.OffendingWord)

            ' Directory refused
            Dim dirParsed As AppParsedCommand = Nothing
            Assert.Null(ParseKit({"file", "send", "--device", "Phone", "--file", tmpDir}, dirParsed))
            Assert.False(ShareManagerFileCli.ValidateArguments(dirParsed, refusal, tmpDir))
            Assert.Equal("--file", refusal.OffendingWord)

            ' >100 --file refused
            Dim manyArgs As New List(Of String) From {"file", "send", "--device", "Phone"}
            For i As Integer = 1 To 101
                manyArgs.Add("--file")
                manyArgs.Add("a.txt")
            Next
            Dim manyParsed As AppParsedCommand = Nothing
            Assert.Null(ParseKit(manyArgs.ToArray(), manyParsed))
            Assert.False(ShareManagerFileCli.ValidateArguments(manyParsed, refusal, tmpDir))
            Assert.Equal("--file", refusal.OffendingWord)

            ' Out-of-range timeout refused
            Dim badTimeoutParsed As AppParsedCommand = Nothing
            Assert.Null(ParseKit({"file", "send", "--device", "Phone", "--file", "a.txt", "--timeout", "0"}, badTimeoutParsed))
            Assert.False(ShareManagerFileCli.ValidateArguments(badTimeoutParsed, refusal, tmpDir))
            Assert.Equal("--timeout", refusal.OffendingWord)

            ' file cancel ID validation
            Dim tid As String = ExchangeIds.NewId()
            Dim cancelOk As AppParsedCommand = Nothing
            Assert.Null(ParseKit({"file", "cancel", tid}, cancelOk))
            Assert.True(ShareManagerFileCli.ValidateArguments(cancelOk, refusal, tmpDir))

            Dim cancelBad As AppParsedCommand = Nothing
            Assert.Null(ParseKit({"file", "cancel", "short"}, cancelBad))
            Assert.False(ShareManagerFileCli.ValidateArguments(cancelBad, refusal, tmpDir))
            Assert.Equal("transfer-id", refusal.OffendingWord)
        Finally
            Try : Directory.Delete(tmpDir, True) : Catch : End Try
        End Try
    End Sub

End Class
