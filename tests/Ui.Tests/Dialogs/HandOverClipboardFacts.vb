Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Windows
Imports System.Windows.Input
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>FMSWIN-0463: a secret leaves a hand-over dialog only with the clipboard privacy formats. The writer
''' seam keeps every case away from the system clipboard.</summary>
<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class HandOverClipboardFacts

    Private Const Secret As String = "9A4F-0000-TEST"

    ''' <summary>The names as Windows reads them (TransientMarks.Secret), spelt here a second time on purpose.</summary>
    Private Shared ReadOnly Formats As String() = {
        "ExcludeClipboardContentFromMonitorProcessing",
        "Clipboard Viewer Ignore",
        "CanIncludeInClipboardHistory",
        "CanUploadToCloudClipboard"
    }

    <Fact>
    Public Sub CopyAnswerOfASecretCarriesTheFourFormats()
        WithDialog(True, True,
            Sub(dlg, view, written)
                Press(dlg, "copy")
                AssertGuarded(Assert.Single(written), Secret)
                Assert.Equal("copied line", dlg.LineText)
            End Sub)
    End Sub

    <Fact>
    Public Sub ValueBoxCopyOfASecretCarriesTheFourFormats()
        WithDialog(True, True,
            Sub(dlg, view, written)
                view.ValueBox.Select(0, 4)
                view.ValueBox.Copy()
                AssertGuarded(Assert.Single(written), "9A4F")

                ' Ctrl+C, Ctrl+Insert and the context menu run this command.
                view.ValueBox.SelectAll()
                ApplicationCommands.Copy.Execute(Nothing, view.ValueBox)
                Assert.Equal(2, written.Count)
                AssertGuarded(written(1), Secret)
                Assert.Equal("copied line", dlg.LineText)
            End Sub)
    End Sub

    <Fact>
    Public Sub FailedCopyIsSaidAndNeverReportedAsCopied()
        WithDialog(True, False,
            Sub(dlg, view, written)
                Press(dlg, "copy")
                Assert.Equal("failed line", dlg.LineText)

                view.ValueBox.SelectAll()
                view.ValueBox.Copy()
                Assert.Equal(2, written.Count)
                Assert.Equal("failed line", dlg.LineText)

                KitClipboard.Writer = Function(data) As Boolean
                                          Throw New InvalidOperationException("seeded clipboard failure")
                                      End Function
                Press(dlg, "copy")
                Assert.Equal("failed line", dlg.LineText)
            End Sub)
    End Sub

    <Fact>
    Public Sub CopyOfAPlainValueCarriesNoPrivacyFormat()
        WithDialog(False, True,
            Sub(dlg, view, written)
                Press(dlg, "copy")
                Dim data = Assert.Single(written)
                Assert.Equal(Secret, CStr(data.GetData(DataFormats.UnicodeText)))
                For Each format As String In Formats
                    Assert.False(data.GetDataPresent(format, False), format)
                Next
            End Sub)
    End Sub

    Private Shared Sub AssertGuarded(data As DataObject, expected As String)
        Assert.Equal(expected, CStr(data.GetData(DataFormats.UnicodeText)))
        For Each format As String In Formats
            Assert.True(data.GetDataPresent(format, False), format)
            Dim stream = Assert.IsType(Of MemoryStream)(data.GetData(format, False))
            Assert.Equal(New Byte() {0, 0, 0, 0}, stream.ToArray())
        Next
    End Sub

    Private Shared Sub Press(dlg As KitDialog, answer As String)
        Dim pressed = dlg.PressAnswerForTestAsync(answer)
        ListTestHost.WaitFor(pressed, dlg.Dispatcher)
        Assert.Null(pressed.Result)
    End Sub

    Private Shared Sub WithDialog(isSecret As Boolean, landed As Boolean,
                                  body As Action(Of KitDialog, HandOverView, List(Of DataObject)))
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                Dim prevMask = HandOverView.MaskSecrets
                Dim prevWriter = KitClipboard.Writer
                Dim written As New List(Of DataObject)()
                Try
                    HandOverView.MaskSecrets = False
                    KitClipboard.Writer = Function(data)
                                              written.Add(data)
                                              Return landed
                                          End Function
                    Dim spec As New HandOverDialog("fixture-handover-clipboard", "Code", "Pass this code on.",
                                                   Function() Secret) With {
                        .IsSecret = isSecret, .CopiedLine = "copied line", .CopyFailedLine = "failed line"}
                    Dim dlg = KitDialogs.Build(spec, host)
                    dlg.Left = -20000
                    dlg.Top = -20000
                    dlg.ShowActivated = False
                    dlg.Show()
                    Try
                        ListTestHost.Pump(dlg.Dispatcher)
                        body(dlg, Assert.IsType(Of HandOverView)(dlg.View), written)
                    Finally
                        If dlg.IsLoaded Then dlg.Close()
                    End Try
                Finally
                    KitClipboard.Writer = prevWriter
                    HandOverView.MaskSecrets = prevMask
                End Try
            End Sub)
    End Sub

End Class
