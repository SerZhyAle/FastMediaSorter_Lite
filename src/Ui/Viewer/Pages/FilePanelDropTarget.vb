#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Media

''' <summary>Slice 23-Q: a drop surface of window <c>files</c> that is no list row - a pane's empty area and the places
''' tree. The effect is Copy or None, never Move: this window moves the files itself, and a source told Move may delete
''' its originals while the transfer still runs.</summary>
Friend NotInheritable Class FilePanelDropTarget

    Private Sub New()
    End Sub

    ''' <summary><paramref name="leaveRows"/> keeps the answer of the list's own row hooks.</summary>
    Friend Shared Sub Wire(element As FrameworkElement, panel As FilePanelController,
                           planFor As Func(Of DragEventArgs, PanelDropPlan), leaveRows As Boolean)
        element.AllowDrop = True

        ' The keys are recorded on the way down, so every target below is asked with the keys held now.
        Dim record As New DragEventHandler(Sub(sender, e) panel.DropKeyStates = e.KeyStates)
        element.AddHandler(DragDrop.PreviewDragEnterEvent, record)
        element.AddHandler(DragDrop.PreviewDragOverEvent, record)
        element.AddHandler(DragDrop.PreviewDropEvent, record)

        Dim over As New DragEventHandler(
            Sub(sender, e)
                If leaveRows AndAlso IsOnRow(TryCast(e.OriginalSource, DependencyObject)) Then Return
                e.Effects = EffectOf(planFor.Invoke(e), e.AllowedEffects)
                e.Handled = True
            End Sub)
        element.AddHandler(DragDrop.DragEnterEvent, over, True)
        element.AddHandler(DragDrop.DragOverEvent, over, True)

        Dim drop As New DragEventHandler(
            Sub(sender, e)
                If leaveRows AndAlso IsOnRow(TryCast(e.OriginalSource, DependencyObject)) Then Return
                Dim plan As PanelDropPlan = planFor.Invoke(e)
                e.Effects = EffectOf(plan, e.AllowedEffects)
                e.Handled = True
                ' The source waits inside its drag until the drop returns, so the transfer is queued.
                If e.Effects <> DragDropEffects.None Then element.Dispatcher.BeginInvoke(New Action(Sub() RunPlan(plan)))
            End Sub)
        element.AddHandler(DragDrop.DropEvent, drop, True)
    End Sub

    Private Shared Function EffectOf(plan As PanelDropPlan, allowed As DragDropEffects) As DragDropEffects
        If plan Is Nothing OrElse (allowed And DragDropEffects.Copy) = DragDropEffects.None Then Return DragDropEffects.None
        Return DragDropEffects.Copy
    End Function

    Private Shared Async Sub RunPlan(plan As PanelDropPlan)
        Try
            Await plan.Run.Invoke()
        Catch ex As Exception
            AppFileLogger.LogException("FilePanel drop", ex)
        End Try
    End Sub

    Private Shared Function IsOnRow(node As DependencyObject) As Boolean
        While node IsNot Nothing
            If TypeOf node Is ListBoxItem Then Return True
            node = If(TypeOf node Is Visual, VisualTreeHelper.GetParent(node), LogicalTreeHelper.GetParent(node))
        End While
        Return False
    End Function

End Class
#End If
