Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Text
Imports Xunit
Imports fmsl.AppCommands

''' <summary>
''' FMSWIN-0630: the pure model of the two REMOTE-CONTROL 0.12 verbs - <c>device screenshot</c> (rule 26: the capture-time
''' PNG name inside the received-files folder) and <c>device exec</c> (rule 27: the required UTF-8-bounded command text,
''' the 10-to-600-second timeout and the combined output cut to rule 5's 65536-byte bound). The model lives in
''' DeviceVerbRows.vb, which is linked into BOTH runtimes, so these pins run under net48 and net10 alike.
''' Pure: no interop, no registry, no Localization call.
''' </summary>
Public Class DeviceVerbModelTests

    <Fact>
    Public Sub AScreenshotName_CarriesTheCaptureTime_InTheProductsOwnConvention()
        Dim taken As New Date(2026, 12, 5, 14, 30, 7)
        Assert.Equal("screenshot_261205_143007.png", DeviceVerbModel.ScreenshotFileName(taken))
    End Sub

    <Fact>
    Public Sub AScreenshotPath_GoesInsideTheReceivedFilesFolder_AndABlankFolderFallsBackToTheBareName()
        Dim taken As New Date(2026, 12, 5, 14, 30, 7)
        Assert.Equal("C:\Downloads\screenshot_261205_143007.png", DeviceVerbModel.ScreenshotPath("C:\Downloads", taken))
        Assert.Equal("C:\Downloads\screenshot_261205_143007.png", DeviceVerbModel.ScreenshotPath("C:\Downloads\", taken))
        Assert.Equal("screenshot_261205_143007.png", DeviceVerbModel.ScreenshotPath(Nothing, taken))
        Assert.Equal("screenshot_261205_143007.png", DeviceVerbModel.ScreenshotPath("   ", taken))
    End Sub

    <Fact>
    Public Sub AnExecCommand_IsRequired_AndBoundTo8192Utf8BytesNotCharacters()
        Dim command As String = Nothing
        Assert.False(DeviceVerbModel.TryReadExecCommand(Nothing, command))
        Assert.False(DeviceVerbModel.TryReadExecCommand("", command))
        Assert.True(DeviceVerbModel.TryReadExecCommand(New String("a"c, 8192), command))
        Assert.False(DeviceVerbModel.TryReadExecCommand(New String("a"c, 8193), command))
        ' 4097 two-byte characters are 8194 UTF-8 bytes: a character count would let them through.
        Assert.False(DeviceVerbModel.TryReadExecCommand(New String("ф"c, 4097), command))
        Assert.True(DeviceVerbModel.TryReadExecCommand(New String("ф"c, 4096), command))
    End Sub

    ''' <summary>FMSWIN-0747 (canon:CANONR-0402): a controller cannot widen its own rights through `device exec`.</summary>
    <Theory>
    <InlineData("FastMediaSorterCompanion.exe setup listen on --yes", True)>
    <InlineData("FastMediaSorterCompanion.exe setup ticket-receive on --folder C:\Inbox --yes", True)>
    <InlineData("""C:\Program Files\FMS\FastMediaSorterCompanion.exe"" setup grant dev-1 --class runs-code --consent always --yes", True)>
    <InlineData("cd /d C:\FMS && fastmediasortercompanion SETUP allow-commands on --yes", True)>
    <InlineData("FastMediaSorterCompanion^.exe s^etup listen on --yes", True)>
    <InlineData("Start-Process .\FastMediaSorterCompanion.exe -ArgumentList 'setup listen on --yes' -Wait", True)>
    <InlineData("Start-Process .\FastMediaSorterCompanion.exe -ArgumentList @('setup','listen','on','--yes')", True)>
    <InlineData("FastMediaSorterCompanion.exe exchange link --out C:\link.fmslink", True)>
    <InlineData("FastMediaSorter_LITE.exe exchange link --from C:\link.fmslink", True)>
    <InlineData("FastMediaSorterCompanion.exe exchange device-remove --device dev-1 --yes", True)>
    <InlineData("FastMediaSorter_LITE.exe exchange mode personal --yes", True)>
    <InlineData("FastMediaSorterCompanion^.exe exch^ange mo^de strict", True)>
    <InlineData("Start-Process .\FastMediaSorter_LITE.exe -ArgumentList @('exchange','mode','personal','--yes')", True)>
    <InlineData("FastMediaSorterCompanion.exe status --json", False)>
    <InlineData("FastMediaSorterCompanion.exe exchange status --json", False)>
    <InlineData("FastMediaSorter_LITE.exe exchange devices --json", False)>
    <InlineData("FastMediaSorter-26.12.11-windows-x64-setup.exe /VERYSILENT", False)>
    <InlineData("dir C:\setup", False)>
    <InlineData("", False)>
    Public Sub AnExecCommand_ThatCallsTheSetupVerbs_IsRecognised(command As String, expected As Boolean)
        Assert.Equal(expected, DeviceVerbModel.StartsOwnSetup(command))
    End Sub

    <Fact>
    Public Sub AnExecTimeout_Is10To600WholeSeconds_And120WhenAbsent()
        Dim seconds As Integer
        Assert.True(DeviceVerbModel.TryReadExecTimeout(Nothing, seconds))
        Assert.Equal(120, seconds)
        Assert.True(DeviceVerbModel.TryReadExecTimeout("", seconds))
        Assert.Equal(120, seconds)
        Assert.True(DeviceVerbModel.TryReadExecTimeout("10", seconds))
        Assert.Equal(10, seconds)
        Assert.True(DeviceVerbModel.TryReadExecTimeout("600", seconds))
        Assert.Equal(600, seconds)
        Assert.False(DeviceVerbModel.TryReadExecTimeout("9", seconds))
        Assert.False(DeviceVerbModel.TryReadExecTimeout("601", seconds))
        Assert.False(DeviceVerbModel.TryReadExecTimeout("120.5", seconds))
        Assert.False(DeviceVerbModel.TryReadExecTimeout("soon", seconds))
    End Sub

    <Fact>
    Public Sub OutputWithinTheBound_StaysWhole_AndSaysItWasNotCut()
        Dim cut As String = Nothing
        Assert.False(DeviceVerbModel.CutToBytes("ok", 5, cut))
        Assert.Equal("ok", cut)
        Assert.False(DeviceVerbModel.CutToBytes(Nothing, 5, cut))
        Assert.Equal("", cut)
    End Sub

    <Fact>
    Public Sub OutputPastTheBound_IsCutToTheBoundWholeCharacters_AndSaysItWasCut()
        Dim cut As String = Nothing
        ' rule 5's 65536-byte payload bound is what the runner passes (RemoteControlLimits.PayloadMaxBytes).
        Assert.True(DeviceVerbModel.CutToBytes(New String("a"c, 65537), 65536, cut))
        Assert.Equal(65536, Encoding.UTF8.GetByteCount(cut))
        Assert.True(DeviceVerbModel.CutToBytes(New String("ф"c, 40000), 65536, cut))
        Assert.Equal(65536, Encoding.UTF8.GetByteCount(cut))
    End Sub

    <Fact>
    Public Sub TheCutNeverSplitsACharacterOrASurrogatePair()
        Dim cut As String = Nothing
        ' Three two-byte characters (6 bytes) and one four-byte surrogate pair: cutting at 7, 8 or 9 bytes
        ' would keep a partial sequence. The cut walks back to the whole characters alone.
        Dim text As String = "ффф" & ChrW(&HD83D) & ChrW(&HDE00)
        Assert.True(DeviceVerbModel.CutToBytes(text, 9, cut))
        Assert.Equal("ффф", cut)
        Assert.True(DeviceVerbModel.CutToBytes(text, 8, cut))
        Assert.Equal("ффф", cut)
        Assert.True(DeviceVerbModel.CutToBytes(text, 7, cut))
        Assert.Equal("ффф", cut)
        ' A two-byte character cut in the middle goes whole too.
        Assert.True(DeviceVerbModel.CutToBytes("фф", 3, cut))
        Assert.Equal("ф", cut)
    End Sub

    <Fact>
    Public Sub AZeroByteBound_CutsEverythingToEmpty_AndSaysItWasCut()
        Dim cut As String = Nothing
        Assert.True(DeviceVerbModel.CutToBytes("anything", 0, cut))
        Assert.Equal("", cut)
    End Sub

End Class
