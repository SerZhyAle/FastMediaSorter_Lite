Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell

''' <summary>The one door to W2 «Операции по расписанию» (KIT_API 8.2; ticket FMSWIN-0467, slice 14-H switch-on). FMSWIN-0943:
''' in the library; the window opens through the host's <see cref="ScheduledUiContext.OpenWindow"/> over the live context
''' the host installed in <see cref="ScheduledUiContext.Live"/>.</summary>
Partial Friend NotInheritable Class ScheduledWindow

    Private Sub New()
    End Sub

    ''' <summary>pageId = "scheduled", "scheduled-history" or "scheduled:add"; folder = a source to prefill a new operation with, or "".</summary>
    Friend Shared Function Open(owner As IWin32Window, pageId As String, Optional folder As String = "",
                                Optional initialAction As ScheduledAction = ScheduledAction.Copy) As KitWindow
        If Not ScheduledHost.IsOffered() Then Return Nothing
        Dim live As Func(Of ScheduledUiContext) = ScheduledUiContext.Live
        Dim ctx As ScheduledUiContext = If(live Is Nothing, Nothing, live.Invoke())
        If ctx Is Nothing OrElse ctx.OpenWindow Is Nothing Then Return Nothing
        Dim openNew As Boolean = String.Equals(pageId, "scheduled:add", StringComparison.Ordinal)
        Dim targetPage As String = If(openNew OrElse Not String.IsNullOrEmpty(folder) OrElse String.IsNullOrEmpty(pageId),
                                      "scheduled", pageId)
        If String.Equals(targetPage, "scheduled-history", StringComparison.Ordinal) Then
            Return ctx.OpenWindow.Invoke(owner, ScheduledWindowSpecs.Journal(ctx), targetPage)
        End If
        Dim window As KitWindow = ctx.OpenWindow.Invoke(owner, ScheduledWindowSpecs.Manager(ctx), targetPage)
        If window IsNot Nothing AndAlso (openNew OrElse Not String.IsNullOrEmpty(folder)) Then
            Dim targetWindow As KitWindow = window
            Dim targetFolder As String = If(folder, "")
            Dim action As ScheduledAction = initialAction
            targetWindow.Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Loaded,
                New Action(Sub()
                               Dim ignored As Task = ctx.EditOperationAsync(targetWindow.Session, Nothing, targetFolder, action)
                           End Sub))
        End If
        Return window
    End Function

End Class
