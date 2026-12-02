Option Strict On

Friend NotInheritable Class ManagerAskKitSeam
    Private Sub New()
    End Sub

    Friend Shared Sub Install()
        ManagerBox.KitChoose = AddressOf KitAsk.Choose
        ManagerBox.KitPrompt = AddressOf KitAsk.Prompt
    End Sub
End Class
