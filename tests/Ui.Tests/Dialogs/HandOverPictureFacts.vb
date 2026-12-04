Option Strict On

Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Automation.Provider
Imports System.Windows.Input
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class HandOverPictureFacts

    <Theory>
    <InlineData(1040.0, 716.0)>
    <InlineData(2000.0, 720.0)>
    <InlineData(400.0, 200.0)>
    Public Sub EntrySide_FollowsTheWorkAreaHeightWithinItsBounds(workHeight As Double, expected As Double)
        Assert.Equal(expected, HandOverView.EntrySide(workHeight), 3)
    End Sub

    <Fact>
    Public Sub NextPictureSide_Doubles_ThenFills_ThenReturnsToTheEntrySide()
        Assert.Equal(500.0, HandOverView.NextPictureSide(250, 400, 900))
        Assert.Equal(900.0, HandOverView.NextPictureSide(500, 400, 900))
        Assert.Equal(400.0, HandOverView.NextPictureSide(900, 400, 900))
        Assert.Equal(400.0, HandOverView.NextPictureSide(899.2, 400, 900))
        Assert.Equal(300.0, HandOverView.NextPictureSide(300, 400, 300))
    End Sub

    <Fact>
    Public Sub QrSquare_StaysSquare_AndNeverUnderItsMinimum()
        Assert.Equal(300.0, QrSquare.SideFor(300, 500, 720, False))
        Assert.Equal(400.0, QrSquare.SideFor(900, Double.PositiveInfinity, 400, False))
        Assert.Equal(600.0, QrSquare.SideFor(600, 800, 200, True))
        Assert.Equal(QrSquare.MinimumSide, QrSquare.SideFor(80, 80, 400, True))
    End Sub

    <Fact>
    Public Sub PictureFrame_HidesTheValue_RoutesEveryActionToTheProduct_AndFollowsTheSize()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim previousMask = HandOverView.MaskSecrets
                Dim parts As New List(Of HandOffParts)()
                Dim valueCalls As Integer = 0
                Dim spec = Invitation(Function()
                                          valueCalls += 1
                                          Return "fms://invite/secret"
                                      End Function, parts)
                Try
                    HandOverView.MaskSecrets = False
                    Dim dlg = KitDialogs.Build(spec, host)
                    dlg.Left = -20000
                    dlg.Top = -20000
                    dlg.ShowActivated = False
                    dlg.Show()
                    Try
                        ListTestHost.Pump(dlg.Dispatcher)
                        Dim view = Assert.IsType(Of HandOverView)(dlg.View)
                        Assert.Null(view.ValueBox)
                        Assert.Equal(0, valueCalls)
                        Assert.Equal(ResizeMode.CanResize, dlg.ResizeMode)
                        Assert.NotNull(view.Picture.Source)
                        Assert.Same(view.Picture, view.InitialFocus)
                        Assert.Equal(spec.Subject, AutomationProperties.GetName(view.Picture))
                        Assert.True(Math.Abs(view.Picture.ActualWidth - view.Picture.ActualHeight) <= 1.0)
                        Assert.True(view.Picture.ActualWidth >= QrSquare.MinimumSide - 1.0)
                        Assert.Equal("Save the code",
                                     UIElementAutomationPeer.CreatePeerForElement(dlg.Bar.ButtonFor("save")).GetName())

                        ' The two answers and the picture's own action go to the product, never to the clipboard of the kit.
                        ListTestHost.WaitFor(dlg.PressAnswerForTestAsync("copy"), dlg.Dispatcher)
                        ListTestHost.WaitFor(dlg.PressAnswerForTestAsync("save"), dlg.Dispatcher)
                        Dim invoke = TryCast(UIElementAutomationPeer.CreatePeerForElement(view.Picture).GetPattern(PatternInterface.Invoke), IInvokeProvider)
                        Assert.NotNull(invoke)
                        view.Picture.Activate()
                        ListTestHost.Pump(dlg.Dispatcher)
                        Assert.Equal({HandOffParts.Copy, HandOffParts.Save, HandOffParts.Save Or HandOffParts.Copy}, parts)
                        Assert.Equal("done", dlg.LineText)
                        Assert.True(dlg.IsLoaded)

                        ' Space on the picture is the keyboard path of a left click.
                        Dim space As New KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(dlg), 0, Key.Space) With {
                            .RoutedEvent = Keyboard.KeyDownEvent
                        }
                        view.Picture.RaiseEvent(space)
                        ListTestHost.Pump(dlg.Dispatcher)
                        Assert.True(space.Handled)
                        Assert.Equal(4, parts.Count)
                        Assert.Equal(HandOffParts.Save Or HandOffParts.Copy, parts(3))

                        ' A frame the user dragged hands its whole body to the picture.
                        Dim before As Double = view.Picture.ActualWidth
                        dlg.SizeToContent = SizeToContent.Manual
                        dlg.Width = dlg.ActualWidth + 120
                        dlg.Height = dlg.ActualHeight + 120
                        ListTestHost.Pump(dlg.Dispatcher)
                        dlg.UpdateLayout()
                        Assert.True(view.Square.Fill)
                        Assert.True(view.Picture.ActualWidth >= before - 1.0)
                        Assert.True(Math.Abs(view.Picture.ActualWidth - view.Picture.ActualHeight) <= 1.0)

                        ' A click after that sizes the frame to the next step again.
                        view.Picture.Activate()
                        ListTestHost.Pump(dlg.Dispatcher)
                        dlg.UpdateLayout()
                        Assert.False(view.Square.Fill)
                        Assert.Equal(SizeToContent.Height, dlg.SizeToContent)
                        Assert.True(Math.Abs(view.Picture.ActualWidth - view.Square.PreferredSide) <= 2.0,
                                    $"side={view.Picture.ActualWidth}, asked={view.Square.PreferredSide}")

                        view.Picture.Dismiss()
                        ListTestHost.Pump(dlg.Dispatcher)
                        Assert.False(dlg.IsLoaded)
                        Assert.Equal("close", dlg.Outcome.AnswerId)
                        Assert.Null(view.Picture.Source)
                    Finally
                        If dlg.IsLoaded Then dlg.Close()
                    End Try
                Finally
                    HandOverView.MaskSecrets = previousMask
                End Try
            End Sub)
    End Sub

    <Fact>
    Public Sub MaskedExpiredAndMissingPictures_DrawNoPicture()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim previousMask = HandOverView.MaskSecrets
                Try
                    HandOverView.MaskSecrets = True
                    Dim asked As Integer = 0
                    Dim masked = Invitation(Function() "x", New List(Of HandOffParts)())
                    masked.QrImage = Function()
                                         asked += 1
                                         Return Checker()
                                     End Function
                    Dim maskedView = Assert.IsType(Of HandOverView)(KitDialogs.Build(masked, host).View)
                    Assert.Equal(0, asked)
                    Assert.Null(maskedView.Picture.Source)
                    Assert.Equal(Visibility.Visible, maskedView.Square.Visibility)

                    HandOverView.MaskSecrets = False
                    Dim parts As New List(Of HandOffParts)()
                    Dim expired = Invitation(Function() "x", parts)
                    expired.ExpiresAt = Function() DateTime.Now.AddSeconds(-5)
                    Dim expiredDlg = KitDialogs.Build(expired, host)
                    Dim expiredView = Assert.IsType(Of HandOverView)(expiredDlg.View)
                    Assert.True(expiredView.IsExpired)
                    Assert.Null(expiredView.Picture.Source)
                    Assert.Equal(Visibility.Collapsed, expiredView.Square.Visibility)
                    ListTestHost.WaitFor(expiredDlg.PressAnswerForTestAsync("save"), expiredDlg.Dispatcher)
                    Assert.Empty(parts)

                    Dim missing = Invitation(Function() "x", parts)
                    missing.QrImage = Function() CType(Nothing, ImageSource)
                    Dim missingView = Assert.IsType(Of HandOverView)(KitDialogs.Build(missing, host).View)
                    Assert.Equal(Visibility.Collapsed, missingView.Square.Visibility)
                    Assert.Null(missingView.InitialFocus)
                Finally
                    HandOverView.MaskSecrets = previousMask
                End Try
            End Sub)
    End Sub

    Private Shared Function Invitation(value As Func(Of String), parts As List(Of HandOffParts)) As HandOverDialog
        Return New HandOverDialog("fixture-handover-picture", "Invitation", "Pass this code on.", value) With {
            .IsSecret = True,
            .ShowQr = True,
            .ValueVisible = False,
            .QrImage = Function() Checker(),
            .Description = "Scan it with the phone.",
            .SaveCaption = "Save the code",
            .HandOff = Function(p)
                           parts.Add(p)
                           Return New HandOffReport("done", Tone.Ok)
                       End Function
        }
    End Function

    Private Shared Function Checker() As ImageSource
        Dim pixels As Byte() = {0, 255, 255, 0}
        Dim source = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Gray8, Nothing, pixels, 2)
        source.Freeze()
        Return source
    End Function

End Class
