Option Strict On

Imports Sza.UiKit.Shell
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class TrayRulesFacts

    <Fact>
    Public Sub Fit_ShortTextIsKept()
        Assert.Equal("FileDO", TrayRules.Fit("FileDO", TrayRules.ToolTipLimit))
        Assert.Equal("", TrayRules.Fit(Nothing, TrayRules.ToolTipLimit))
    End Sub

    <Fact>
    Public Sub Fit_LongTextIsCutToTheLimit()
        Assert.Equal(TrayRules.ToolTipLimit, TrayRules.Fit(New String("a"c, 400), TrayRules.ToolTipLimit).Length)
    End Sub

    <Fact>
    Public Sub Fit_NeverCutsASurrogatePairInHalf()
        Dim pair As String = Char.ConvertFromUtf32(&H1F600)
        Assert.Equal("ab", TrayRules.Fit("ab" & pair, 3))
        Assert.Equal("ab" & pair, TrayRules.Fit("ab" & pair, 4))
    End Sub

    <Theory>
    <InlineData(16, 16)>
    <InlineData(20, 32)>
    <InlineData(32, 32)>
    <InlineData(64, 256)>
    <InlineData(300, 256)>
    Public Sub Frame_NarrowestThatCoversElseWidest(wanted As Integer, expected As Integer)
        Dim ico As Byte() = IconFile((256, 32), (16, 32), (32, 32))
        Dim offset As Integer
        Dim length As Integer

        Assert.True(TrayRules.FindIconFrame(ico, wanted, offset, length))
        Assert.Equal(expected, WidthAt(ico, offset))
    End Sub

    <Fact>
    Public Sub Frame_SameWidth_MoreColoursWins()
        Dim ico As Byte() = IconFile((16, 8), (16, 32), (16, 4))
        Dim offset As Integer
        Dim length As Integer

        Assert.True(TrayRules.FindIconFrame(ico, 16, offset, length))
        ' The second picture follows the directory (6 + 3 * 16) and the first picture of 4 bytes.
        Assert.Equal(58, offset)
        Assert.Equal(4, length)
    End Sub

    <Fact>
    Public Sub Frame_RefusesWhatIsNoIcon()
        Dim offset As Integer
        Dim length As Integer
        Assert.False(TrayRules.FindIconFrame(Nothing, 16, offset, length))
        Assert.False(TrayRules.FindIconFrame(New Byte() {137, 80, 78, 71, 13, 10, 26, 10}, 16, offset, length))
        Dim cut As Byte() = IconFile((16, 32))
        Array.Resize(cut, cut.Length - 1)
        Assert.False(TrayRules.FindIconFrame(cut, 16, offset, length))
    End Sub

    <Fact>
    Public Sub Input_OneClick()
        Dim input As New TrayInput()
        Assert.Equal(TraySignal.None, input.Read(TrayInput.LeftDownMessage, 0))
        Assert.Equal(TraySignal.Click, input.Read(TrayInput.SelectMessage, 10))
    End Sub

    <Fact>
    Public Sub Input_DoubleClickIsNotASecondClick()
        Dim input As New TrayInput()
        input.Read(TrayInput.LeftDownMessage, 0)
        Assert.Equal(TraySignal.Click, input.Read(TrayInput.SelectMessage, 10))
        Assert.Equal(TraySignal.DoubleClick, input.Read(TrayInput.LeftDoubleClickMessage, 100))
        Assert.Equal(TraySignal.None, input.Read(TrayInput.SelectMessage, 110))
        input.Read(TrayInput.LeftDownMessage, 5000)
        Assert.Equal(TraySignal.Click, input.Read(TrayInput.SelectMessage, 5010))
    End Sub

    <Fact>
    Public Sub Input_DoubleClickReleasedElsewhere_NextClickCounts()
        Dim input As New TrayInput()
        input.Read(TrayInput.LeftDoubleClickMessage, 0)
        input.Read(TrayInput.LeftDownMessage, 5000)
        Assert.Equal(TraySignal.Click, input.Read(TrayInput.SelectMessage, 5010))
    End Sub

    <Fact>
    Public Sub Input_EnterKeyCountsOnce()
        Dim input As New TrayInput()
        Assert.Equal(TraySignal.Click, input.Read(TrayInput.KeySelectMessage, 1000))
        Assert.Equal(TraySignal.None, input.Read(TrayInput.KeySelectMessage, 1002))
        Assert.Equal(TraySignal.Click, input.Read(TrayInput.KeySelectMessage, 2000))
    End Sub

    <Fact>
    Public Sub Input_MenuAndBalloon()
        Dim input As New TrayInput()
        Assert.Equal(TraySignal.Menu, input.Read(TrayInput.ContextMenuMessage, 0))
        Assert.Equal(TraySignal.BalloonClick, input.Read(TrayInput.BalloonClickMessage, 0))
        Assert.Equal(TraySignal.None, input.Read(&H200, 0))
    End Sub

    ''' <summary>An .ico file with one four-byte picture per entry; the first byte of a picture repeats its
    ''' width byte, so a test can tell which one was picked.</summary>
    Private Shared Function IconFile(ParamArray frames As (Width As Integer, Bits As Integer)()) As Byte()
        Dim bytes As New List(Of Byte)()
        bytes.AddRange(BitConverter.GetBytes(0US))
        bytes.AddRange(BitConverter.GetBytes(1US))
        bytes.AddRange(BitConverter.GetBytes(CUShort(frames.Length)))
        Dim start As Integer = 6 + frames.Length * 16
        For Each frame In frames
            Dim side As Byte = CByte(frame.Width Mod 256)
            bytes.AddRange(New Byte() {side, side, 0, 0})
            bytes.AddRange(BitConverter.GetBytes(1US))
            bytes.AddRange(BitConverter.GetBytes(CUShort(frame.Bits)))
            bytes.AddRange(BitConverter.GetBytes(4UI))
            bytes.AddRange(BitConverter.GetBytes(CUInt(start)))
            start += 4
        Next
        For Each frame In frames
            bytes.AddRange(New Byte() {CByte(frame.Width Mod 256), 0, 0, 0})
        Next
        Return bytes.ToArray()
    End Function

    Private Shared Function WidthAt(ico As Byte(), offset As Integer) As Integer
        Return If(ico(offset) = 0, 256, CInt(ico(offset)))
    End Function

End Class
