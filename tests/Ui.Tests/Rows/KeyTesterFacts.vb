Option Strict On

Imports System.Windows
Imports System.Windows.Input
Imports System.Windows.Interop
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Ui.Tests.Fixtures
Imports Ui.Tests.Rows
Imports Xunit

''' <summary>FMSWIN-0897: the "Press a key" tester row - the lookup the host supplies, the words of the answer, and the
''' tester well built on the kit's shortcut box.</summary>
<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class KeyTesterFacts

    Private Shared Function Chord(vk As Integer, Optional ctrl As Boolean = False, Optional shift As Boolean = False) As KeyChord
        Return New KeyChord With {.VirtualKey = vk, .Control = ctrl, .Shift = shift}
    End Function

    Private Shared Function BenchOf(setting As KeyTesterSetting) As RowBench
        Dim grp As New SettingGroup("keys", "Keys") With {
            .InitiallyOpen = True,
            .Rows = New SettingBase() {setting}
        }
        Return RowBench.Show(New SettingGroup() {grp}, 744.0)
    End Function

    <Fact>
    Public Sub Row_reports_what_the_host_key_map_does_and_says_so_when_nothing_is_bound()
        Sta.Run(
            Sub()
                Dim lookups As Integer = 0
                Dim setting As New KeyTesterSetting("tester", "Press a key") With {
                    .Lookup = Function(c)
                                  lookups += 1
                                  If c.VirtualKey = &H4B AndAlso c.Control Then Return "Next file"
                                  Return Nothing
                              End Function
                }
                Dim bench As RowBench = BenchOf(setting)
                Dim model As KeyTesterRowModel = DirectCast(bench.Groups(0).Find("tester"), KeyTesterRowModel)

                Assert.Equal("", model.Shown)
                Assert.Equal("", model.Result)
                Assert.False(model.HasResult)
                Assert.Equal(0, lookups)

                model.Test(Chord(&H4B, ctrl:=True))
                Assert.Equal("Ctrl+K", model.Shown)
                Assert.Equal("Next file", model.Result)
                Assert.True(model.HasResult)
                Assert.True(model.IsBound)

                model.Test(Chord(&H4C, ctrl:=True))
                Assert.Equal("Ctrl+L", model.Shown)
                Assert.Equal("Ctrl+L does nothing here.", model.Result)
                Assert.False(model.IsBound)
                Assert.Equal(2, lookups)
            End Sub)
    End Sub

    <Fact>
    Public Sub Row_uses_the_host_spelling_and_survives_a_lookup_that_throws()
        Sta.Run(
            Sub()
                Dim setting As New KeyTesterSetting("tester", "Press a key") With {
                    .Format = Function(c) If(c.VirtualKey = &H41, "Strg+A", ""),
                    .Lookup = Function(c As KeyChord) As String
                                  Throw New InvalidOperationException("host bug")
                              End Function
                }
                Dim bench As RowBench = BenchOf(setting)
                Dim model As KeyTesterRowModel = DirectCast(bench.Groups(0).Find("tester"), KeyTesterRowModel)

                model.Test(Chord(&H41))
                Assert.Equal("Strg+A", model.Shown)
                Assert.Equal("Strg+A does nothing here.", model.Result)
                Assert.False(model.IsBound)

                ' a Format that gives nothing falls back on the kit's own spelling
                model.Test(Chord(&H42, ctrl:=True, shift:=True))
                Assert.Equal("Ctrl+Shift+B", model.Shown)
            End Sub)
    End Sub

    <Fact>
    Public Sub Row_reads_no_value_and_takes_no_part_in_reset_or_transfer()
        Sta.Run(
            Sub()
                Dim setting As New KeyTesterSetting("tester", "Press a key") With {.Portable = True}
                Assert.Null(setting.GetType().GetProperty("Read"))
                Assert.Null(setting.GetType().GetProperty("Write"))
                Assert.Null(setting.PlanReset(KitResetWords.Instance))
                Assert.Null(setting.TransferAdapter())
            End Sub)
    End Sub

    <Fact>
    Public Sub Row_well_is_a_tester_box_that_routes_chords_to_the_row()
        Sta.Run(
            Sub()
                Dim setting As New KeyTesterSetting("tester", "Press a key") With {
                    .Lookup = Function(c) If(c.VirtualKey = &H41, "Select all", Nothing)
                }
                Dim bench As RowBench = BenchOf(setting)
                Dim model As KeyTesterRowModel = DirectCast(bench.Groups(0).Find("tester"), KeyTesterRowModel)
                Dim box As ShortcutBox = TryCast(bench.Editor("tester"), ShortcutBox)
                Assert.NotNull(box)
                Assert.True(box.TestsKeys)
                Assert.Equal(model.PromptText, box.PromptText)
                Assert.Equal("Press a key..", box.PromptText)

                box.ChordCommand.Execute(CObj(Chord(&H41)))
                Assert.Equal("A", box.Text)
                Assert.Equal("Select all", model.Result)

                box.IsCapturing = True
                Assert.True(model.IsListening)
                box.IsCapturing = False
                Assert.False(model.IsListening)
            End Sub)
    End Sub

    <Fact>
    Public Sub Tester_box_takes_every_key_but_Tab_as_a_chord()
        Sta.Run(
            Sub()
                Dim got As New List(Of KeyChord)()
                Dim box As New ShortcutBox With {.TestsKeys = True, .ChordCommand = New DelegateUiCommand(Sub(p) got.Add(DirectCast(p, KeyChord)))}
                Dim source As New HwndSource(New HwndSourceParameters("KeyTesterFacts") With {.Width = 40, .Height = 40})
                Try
                    source.RootVisual = box

                    Dim press As Func(Of Key, Boolean) =
                        Function(k)
                            Dim args As New KeyEventArgs(Keyboard.PrimaryDevice, source, 0, k) With {.RoutedEvent = Keyboard.PreviewKeyDownEvent}
                            box.RaiseEvent(args)
                            Return args.Handled
                        End Function

                    Assert.True(press(Key.A))
                    Assert.True(press(Key.Return))       ' Enter is a chord to test, not "accept"
                    Assert.True(press(Key.Escape))       ' so is Esc
                    Assert.True(press(Key.Delete))       ' and Delete
                    Assert.True(press(Key.LeftCtrl))     ' a modifier alone waits for its partner
                    Assert.False(press(Key.Tab))         ' Tab leaves the well

                    Assert.Equal(4, got.Count)
                    Assert.Equal(KeyInterop.VirtualKeyFromKey(Key.A), got(0).VirtualKey)
                    Assert.Equal(KeyInterop.VirtualKeyFromKey(Key.Return), got(1).VirtualKey)
                    Assert.Equal(KeyInterop.VirtualKeyFromKey(Key.Escape), got(2).VirtualKey)
                    Assert.Equal(KeyInterop.VirtualKeyFromKey(Key.Delete), got(3).VirtualKey)
                Finally
                    source.RootVisual = Nothing
                    source.Dispose()
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub Kit_spelling_names_the_common_keys()
        Assert.Equal("Enter", KeyTesterRowModel.FormatChord(Chord(&HD)))
        Assert.Equal("Ctrl+Alt+Delete",KeyTesterRowModel.FormatChord(New KeyChord With {.VirtualKey = &H2E, .Control = True, .Alt = True}))
        Assert.Equal("Shift+Page Down", KeyTesterRowModel.FormatChord(Chord(&H22, shift:=True)))
        Assert.Equal("5", KeyTesterRowModel.FormatChord(Chord(&H35)))
        Assert.Equal("Num 5", KeyTesterRowModel.FormatChord(Chord(&H65)))
        Assert.Equal("Num +", KeyTesterRowModel.FormatChord(Chord(&H6B)))
        Assert.Equal("", KeyTesterRowModel.FormatChord(Chord(0)))
    End Sub

    <Fact>
    Public Sub Words_come_from_the_host_when_it_has_them_and_in_English_when_it_has_not()
        Assert.Equal("Press a key..", KitKeyTesterWords.Instance.TesterPrompt)
        Assert.Equal("F5 does nothing here.", KitKeyTesterWords.Instance.TesterNothing("F5"))
        Assert.Equal("This key cannot be tested.", KitKeyTesterWords.Instance.TesterUnreadable)
        Assert.Same(KitKeyTesterWords.Instance, KitKeyTesterWords.For(Nothing))
    End Sub

End Class
