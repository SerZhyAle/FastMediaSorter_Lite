Option Strict On

Imports System.Windows
Imports System.Windows.Threading
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell
Imports Ui.Tests.Fixtures

Friend NotInheritable Class ListTestHost
    Private Sub New()
    End Sub

    Friend Shared Function EnsureHost(Optional dark As Boolean = True, Optional factor As Double = 1.0) As ShellFixtureHost
        Dim host As New ShellFixtureHost(dark, factor)
        Dim catalog As New KitCatalog("fixture", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)())
        KitApp.EnsureForTest(host, catalog)
        Return host
    End Function

    Friend Shared Function Show(list As KitList, width As Double, height As Double) As Window
        Dim window As New Window With {
            .WindowStyle = WindowStyle.None,
            .ResizeMode = ResizeMode.NoResize,
            .ShowInTaskbar = False,
            .ShowActivated = False,
            .Left = -20000,
            .Top = -20000,
            .Width = width,
            .Height = height,
            .Content = list
        }
        window.Show()
        Pump(window.Dispatcher)
        window.UpdateLayout()
        Return window
    End Function

    Friend Shared Function ShowElement(element As FrameworkElement, width As Double, height As Double) As Window
        Dim window As New Window With {
            .WindowStyle = WindowStyle.None,
            .ResizeMode = ResizeMode.NoResize,
            .ShowInTaskbar = False,
            .ShowActivated = False,
            .Left = -20000,
            .Top = -20000,
            .Width = width,
            .Height = height,
            .Content = element
        }
        window.Show()
        Pump(window.Dispatcher)
        window.UpdateLayout()
        Return window
    End Function

    Friend Shared Sub WaitFor(t As Task, dispatcher As Dispatcher)
        If t Is Nothing Then Return
        If Not t.IsCompleted Then
            Dim frame As New DispatcherFrame()
            t.ContinueWith(
                Sub(unused)
                    dispatcher.BeginInvoke(DispatcherPriority.Background, New Action(Sub() frame.Continue = False))
                End Sub,
                TaskScheduler.Default)
            Dispatcher.PushFrame(frame)
        End If
        t.GetAwaiter().GetResult()
        Pump(dispatcher)
    End Sub

    Friend Shared Sub Pump(dispatcher As Dispatcher)
        Dim frame As New DispatcherFrame()
        dispatcher.BeginInvoke(DispatcherPriority.Background, New DispatcherOperationCallback(
            Function(arg)
                DirectCast(arg, DispatcherFrame).Continue = False
                Return Nothing
            End Function), frame)
        Dispatcher.PushFrame(frame)
    End Sub

End Class
