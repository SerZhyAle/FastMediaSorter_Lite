Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Fms.UiKit.Model

''' <summary>IShellSession (Core, 10-A2) over the kit's IPageSession, so ShellActions holds no kit type.</summary>
Friend NotInheritable Class KitShellSession
    Implements IShellSession

    Private ReadOnly _session As IPageSession

    Friend Sub New(session As IPageSession)
        _session = session
    End Sub

    Public Sub Navigate(pageId As String, rowId As String) Implements IShellSession.Navigate
        _session?.Navigate(pageId, rowId)
    End Sub

    Public Sub OpenWindow(windowId As String, pageId As String) Implements IShellSession.OpenWindow
        _session?.OpenWindow(windowId, pageId)
    End Sub

    Public Sub Notify(text As String, warning As Boolean) Implements IShellSession.Notify
        _session?.Notify(text, If(warning, Tone.Warning, Tone.Neutral))
    End Sub

    Public ReadOnly Property OwnerHandle As IntPtr Implements IShellSession.OwnerHandle
        Get
            Return If(_session IsNot Nothing, _session.OwnerHandle, IntPtr.Zero)
        End Get
    End Property

End Class
