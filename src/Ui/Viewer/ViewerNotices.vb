#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports Fms.UiKit.Model

''' <summary>
''' The viewer's floating notice (FMSWIN-0393, slice 23-P): the short message over the media when the status line cannot
''' be seen. What it says and for how long are <see cref="NotifyRules"/>'s; how it looks and where it lies are the kit's
''' (D9, the card look, anchored to the media area and owned by the viewer).
''' </summary>
Friend NotInheritable Class ViewerNotices

    Private Sub New()
    End Sub

    ''' <param name="message">A warning or an error with words; information is never a notice.</param>
    ''' <param name="ownerHandle">The viewer window.</param>
    ''' <param name="anchor">The media area in screen device pixels.</param>
    Friend Shared Function Toast(message As NotifyMessage, ownerHandle As IntPtr,
                                 anchor As Func(Of System.Drawing.Rectangle)) As NoticeSpec
        Return New NoticeSpec("notice", NoticeKind.Toast, Function() message.Text) With {
            .Tone = If(message.Level = NotifyLevel.Error, Tone.Danger, Tone.Warning),
            .Timeout = TimeSpan.FromMilliseconds(NotifyRules.ToastMilliseconds(message.Level)),
            .Look = NoticeLook.Card,
            .OwnerHandle = ownerHandle,
            .Anchor = anchor}
    End Function

End Class
#End If
