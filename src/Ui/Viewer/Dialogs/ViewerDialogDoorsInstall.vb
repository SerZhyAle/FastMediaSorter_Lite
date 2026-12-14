#If Not NETFRAMEWORK Then
Option Strict On

''' <summary>Wires the viewer's kit dialog doors at startup (spec 22 section 4.0.7, 22-Z).</summary>
Friend NotInheritable Class ViewerDialogDoorsInstall

    Private Sub New()
    End Sub

    Friend Shared Sub Install()
        ViewerDialogDoors.SetDownloadDoor(New DownloadDialogs.Door())
        ViewerDialogDoors.SetConnectionDiagnosisDoor(AddressOf ConnectionDiagnosisDialogs.RunAndShowAsync)
        ViewerDialogDoors.AskPasswordDoor = AddressOf ResourceCredentialDialogs.AskPasswordKit
        ResourcePinPromptUi.KitDoor = AddressOf ResourceCredentialDialogs.AskPinKit
        ResourcePinPromptUi.KitCheckDoor = AddressOf ResourceCredentialDialogs.AskPinWithCheckKit
        ViewerDialogDoors.ChangePasswordDoor = AddressOf ExchangeAccountDialogs.ChangePasswordKit
        ViewerDialogDoors.ConnectDoor = AddressOf ExchangeAccountDialogs.ConnectKit
        ViewerDialogDoors.ConfirmTrustDoor = AddressOf ExchangeAccountDialogs.ConfirmTrustKit
        ViewerDialogDoors.PinMismatchDoor = AddressOf ExchangeAccountDialogs.ShowPinMismatchKit
        ViewerDialogDoors.StandardDoor = AddressOf ExchangeAccountDialogs.StandardKit
        ViewerDialogDoors.StandardExecuteDoor = AddressOf ExchangeAccountDialogs.StandardExecuteKit
        ViewerDialogDoors.ReceivePhoneCodeDoor = AddressOf ResourceHandOverDialogs.ReceivePhoneCodeKit
        ViewerDialogDoors.ExportDoor = AddressOf ResourceHandOverDialogs.ExportKit
    End Sub

End Class
#End If
