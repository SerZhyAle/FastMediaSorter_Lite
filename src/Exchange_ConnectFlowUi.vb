#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Windows.Forms

''' <summary>The window half of the add flow, in one place so the panel, the drop handler, the folder box and the page `devices` open the same
''' dialog. Moved verbatim from <c>Exchange_Devices_Panel.vb</c> (FMSWIN-0393 specs/20 slice 20-A7) so it outlives that file; the owner is an
''' <see cref="IWin32Window"/> because the kit window's handle is not a <see cref="Form"/>.</summary>
Friend NotInheritable Class ExchangeConnectFlowUi
    Private Sub New()
    End Sub

    ''' <summary>Shows the dialog; returns the entry that was added (or signed in again), or Nothing.</summary>
    Friend Shared Function Run(owner As IWin32Window, initialText As String, signInAgain As ExchangeEntry) As ExchangeEntry
        If Not ExchangeFeatures.IsEnabled() Then Return Nothing
        Using dialog As New Exchange_Connect_Form(initialText, signInAgain)
            DialogLayer.ShowViewerDialog(dialog, owner)
            Return dialog.Added
        End Using
    End Function
End Class
#End If
