#If Not NETFRAMEWORK Then
Option Strict On

Friend NotInheritable Class AskKitSeam
    Private Sub New()
    End Sub

    Friend Shared Sub Install()
        AskDialogs.KitChoose = AddressOf KitAsk.Choose
        AskDialogs.KitPrompt = AddressOf KitAsk.Prompt
    End Sub
End Class
#End If
