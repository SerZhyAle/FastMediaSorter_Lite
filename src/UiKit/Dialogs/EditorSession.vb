Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Interop
Imports Fms.UiKit.Model

Namespace Dialogs

    ''' <summary>The session of one editor or wizard frame: IEditorSession for frame commands and
    ''' IPageSession narrowed to the frame (allows only D1 and D4 over D5; forbids nested D5/D2).</summary>
    Friend NotInheritable Class EditorSession
        Implements IEditorSession, IPageSession

        Private _dialog As KitDialog
        Private ReadOnly _revealAction As Action(Of String)
        Private ReadOnly _refreshAction As Action
        Private ReadOnly _values As DraftValues
        Private ReadOnly _cts As New CancellationTokenSource()
        Private ReadOnly _token As CancellationToken

        Friend Sub New(dialog As KitDialog, view As EditorView, values As DraftValues)
            Me.New(dialog,
                   Sub(id) view?.RevealTarget(id),
                   Sub() view?.RefreshRows(),
                   values)
        End Sub

        Friend Sub New(dialog As KitDialog, revealAction As Action(Of String),
                       refreshAction As Action, values As DraftValues)
            _dialog = dialog
            _revealAction = revealAction
            _refreshAction = refreshAction
            _values = If(values, New DraftValues())
            _token = _cts.Token
        End Sub

        ''' <summary>Assigned when the dialog opens, so a dialog opened from a row is owned by the editor.</summary>
        Friend Sub AttachDialog(dialog As KitDialog)
            _dialog = dialog
        End Sub

        ''' <summary>Cancels the session token and releases the source; later reads still return the cancelled token.</summary>
        Friend Sub CancelSession()
            Try
                _cts.Cancel()
            Catch
            End Try
            _cts.Dispose()
        End Sub

        Public ReadOnly Property Values As DraftValues Implements IEditorSession.Values
            Get
                Return _values
            End Get
        End Property

        Public ReadOnly Property Cancel As CancellationToken Implements IEditorSession.Cancel, IPageSession.Cancel
            Get
                Return _token
            End Get
        End Property

        Public ReadOnly Property OwnerHandle As IntPtr Implements IEditorSession.OwnerHandle, IPageSession.OwnerHandle
            Get
                If _dialog Is Nothing Then Return IntPtr.Zero
                Return New WindowInteropHelper(_dialog).Handle
            End Get
        End Property

        Public Sub Reveal(groupId As String) Implements IEditorSession.Reveal
            _revealAction?.Invoke(groupId)
        End Sub

        Public Sub Refresh() Implements IEditorSession.Refresh
            _refreshAction?.Invoke()
        End Sub

        Public Sub Notify(text As String, Optional tone As Tone = Tone.Neutral) Implements IEditorSession.Notify, IPageSession.Notify
            _dialog?.ShowLine(text, tone)
        End Sub

        Public Function RefreshAsync() As Task Implements IPageSession.RefreshAsync
            _refreshAction?.Invoke()
            Return Task.CompletedTask
        End Function

        Public Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome) Implements IPageSession.ShowAsync
            If dialog Is Nothing Then Throw New ArgumentNullException(NameOf(dialog))
            If TypeOf dialog Is QuestionDialog OrElse TypeOf dialog Is SecretDialog Then
                Return KitDialogs.ShowAsync(_dialog, dialog)
            End If
            Throw New InvalidOperationException("EditorSession allows only QuestionDialog or SecretDialog, not " & dialog.GetType().Name)
        End Function

        Public Function RunAsync(job As ProgressDialog) As Task(Of DialogOutcome) Implements IPageSession.RunAsync
            Throw New InvalidOperationException("EditorSession does not allow opening a ProgressDialog from inside an editor.")
        End Function

        Public Sub Navigate(pageId As String, Optional rowId As String = Nothing) Implements IPageSession.Navigate
            System.Diagnostics.Trace.TraceInformation("EditorSession {0}: Navigate ignored ({1}).", _dialog?.Spec?.Id, pageId)
        End Sub

        Public Sub OpenWindow(windowId As String, Optional pageId As String = Nothing) Implements IPageSession.OpenWindow
            System.Diagnostics.Trace.TraceInformation("EditorSession {0}: OpenWindow ignored ({1}).", _dialog?.Spec?.Id, windowId)
        End Sub

        Public Sub CloseWindow(Optional result As Object = Nothing) Implements IPageSession.CloseWindow
            System.Diagnostics.Trace.TraceInformation("EditorSession {0}: CloseWindow ignored.", _dialog?.Spec?.Id)
        End Sub

        Public Function RunInStatusAsync(caption As String, work As Func(Of IProgressSink, CancellationToken, Task)) As Task Implements IPageSession.RunInStatusAsync
            System.Diagnostics.Trace.TraceInformation("EditorSession {0}: RunInStatusAsync ignored ({1}).", _dialog?.Spec?.Id, caption)
            Return Task.CompletedTask
        End Function

        Public Sub SetTitleDetail(text As String) Implements IPageSession.SetTitleDetail
            System.Diagnostics.Trace.TraceInformation("EditorSession {0}: SetTitleDetail ignored.", _dialog?.Spec?.Id)
        End Sub

        Public Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.SetStatus
            System.Diagnostics.Trace.TraceInformation("EditorSession {0}: SetStatus ignored.", _dialog?.Spec?.Id)
        End Sub

    End Class

End Namespace
