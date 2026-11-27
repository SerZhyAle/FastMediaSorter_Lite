#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Windows.Forms

''' <summary>A WinForms owner over a window handle of the kit shell (<c>IPageSession.OwnerHandle</c>): the viewer's own
''' dialogs (download progress, confirm questions) are shown owned by the Settings window through it. FMSWIN-0393 20-F1
''' (20-E1 uses the same shape).</summary>
Friend NotInheritable Class OwnerWindow
    Implements IWin32Window

    Private ReadOnly _handle As IntPtr

    Friend Sub New(handle As IntPtr)
        _handle = handle
    End Sub

    Public ReadOnly Property Handle As IntPtr Implements IWin32Window.Handle
        Get
            Return _handle
        End Get
    End Property
End Class
#End If
