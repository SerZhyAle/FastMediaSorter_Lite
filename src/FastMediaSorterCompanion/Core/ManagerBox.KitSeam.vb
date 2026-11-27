Option Strict On

Friend NotInheritable Class ManagerAskKitSeam
    Private Sub New()
    End Sub

    Friend Shared Sub Install()
        ManagerBox.UseKit = Function() KitSwitch.UseKit("ask")
        ManagerBox.KitChoose = AddressOf KitAsk.Choose
        ManagerBox.KitPrompt = AddressOf KitAsk.Prompt
    End Sub
End Class
