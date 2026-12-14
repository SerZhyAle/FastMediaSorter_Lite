#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>Typed secret answer returned by password doors (22-F1/F2). ToString never exposes the secret.</summary>
Friend NotInheritable Class SecretAnswer

    Friend ReadOnly Secret As String
    Friend ReadOnly Remember As Boolean

    Friend Sub New(secret As String, remember As Boolean)
        Me.Secret = If(secret, String.Empty)
        Me.Remember = remember
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(SecretAnswer)
    End Function

End Class

''' <summary>Typed password-change answer returned by exchange-password-change (22-G). ToString never exposes secrets.</summary>
Friend NotInheritable Class ExchangePasswordChangeAnswer

    Friend ReadOnly OldPassword As String
    Friend ReadOnly NewPassword As String

    Friend Sub New(oldPassword As String, newPassword As String)
        Me.OldPassword = If(oldPassword, String.Empty)
        Me.NewPassword = If(newPassword, String.Empty)
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExchangePasswordChangeAnswer)
    End Function

End Class

''' <summary>Result of reading a connection-string or QR image file for exchange-connect.</summary>
Friend NotInheritable Class ExchangeConnectFileRead

    Friend ReadOnly Cancelled As Boolean
    Friend ReadOnly Succeeded As Boolean
    Friend ReadOnly Text As String
    Friend ReadOnly FailureMessage As String

    Private Sub New(cancelled As Boolean, succeeded As Boolean, text As String, failureMessage As String)
        Me.Cancelled = cancelled
        Me.Succeeded = succeeded
        Me.Text = If(text, String.Empty)
        Me.FailureMessage = If(failureMessage, String.Empty)
    End Sub

    Friend Shared Function UserCancelled() As ExchangeConnectFileRead
        Return New ExchangeConnectFileRead(True, False, String.Empty, String.Empty)
    End Function

    Friend Shared Function Ok(text As String) As ExchangeConnectFileRead
        Return New ExchangeConnectFileRead(False, True, text, String.Empty)
    End Function

    Friend Shared Function Failed(message As String) As ExchangeConnectFileRead
        Return New ExchangeConnectFileRead(False, False, String.Empty, message)
    End Function

End Class

''' <summary>Doors between Lite.Tests-linked code and kit dialogs (spec 22 section 4.0.7). Holds today's product
''' types only; ViewerDialogDoorsInstall wires the kit side at viewer start when FMS_UI_KIT enables the dialog.</summary>
Friend NotInheritable Class ViewerDialogDoors

    Private Sub New()
    End Sub

    Friend Shared Property AskPasswordDoor As Func(Of IWin32Window, String, String, Boolean, Boolean, SecretAnswer)
    Friend Shared Property ChangePasswordDoor As Func(Of IWin32Window, String, ExchangePasswordChangeAnswer)
    Friend Shared Property StandardDoor As Func(Of IWin32Window, Boolean, String, Boolean, IReadOnlyList(Of String))
    Friend Shared Property StandardExecuteDoor As Func(Of IWin32Window, Boolean, String, Boolean, Func(Of IReadOnlyList(Of String), CancellationToken, Task(Of String)), Boolean)
    Friend Shared Property ConnectDoor As Func(Of IWin32Window, String, ExchangeEntry, ExchangeEntry)
    Friend Shared Property ConfirmTrustDoor As Func(Of IWin32Window, String, String, String, Boolean)
    Friend Shared Property PinMismatchDoor As Action(Of IWin32Window, String, String, String, String)
    Friend Shared Property ReceivePhoneCodeDoor As Func(Of IWin32Window, String)
    Friend Shared Property ExportDoor As Action(Of IWin32Window, ResourceDescriptor, IResourceSecretStore)

    Friend Shared Sub SetDownloadDoor(door As IDownloadDoor)
        Download_Progress_Form.KitDoor = door
    End Sub

    Friend Shared Sub SetConnectionDiagnosisDoor(door As Func(Of IWin32Window, ConnectionDiagnosisContext, Task))
        Connection_Diagnosis_Dialog.KitDoor = door
    End Sub

    Friend Shared Function SampleFileDetailSections() As FileDetailSection()
        Dim sec As New FileDetailSection("Файл")
        sec.Add("Имя", "sample_photo.jpg")
        sec.Add("Размер", "2.4 MB")
        Dim imgSec As New FileDetailSection("Изображение")
        imgSec.Add("Разрешение", "1920 × 1080")
        Return New FileDetailSection() {sec, imgSec}
    End Function

    Friend Shared Function AskPassword(owner As IWin32Window, resourceName As String, userName As String,
                                       retry As Boolean, Optional showRemember As Boolean = True) As SecretAnswer
        Dim door = AskPasswordDoor
        If door IsNot Nothing Then Return door(owner, resourceName, userName, retry, showRemember)
        Return Nothing
    End Function

    Friend Shared Function ChangePassword(owner As IWin32Window, accountName As String) As ExchangePasswordChangeAnswer
        Dim door = ChangePasswordDoor
        If door IsNot Nothing Then Return door(owner, accountName)
        Return Nothing
    End Function

    Friend Shared Function Standard(owner As IWin32Window, save As Boolean, serverName As String, Optional sealedMode As Boolean = False) As IReadOnlyList(Of String)
        Dim door = StandardDoor
        If door IsNot Nothing Then Return door(owner, save, serverName, sealedMode)
        Return Nothing
    End Function

    Friend Shared Function Standard(owner As IWin32Window, save As Boolean, serverName As String, sealedMode As Boolean,
                                    execute As Func(Of IReadOnlyList(Of String), CancellationToken, Task(Of String))) As Boolean
        Dim door = StandardExecuteDoor
        If door IsNot Nothing Then Return door(owner, save, serverName, sealedMode, execute)
        Return False
    End Function

    Friend Shared Function Connect(owner As IWin32Window, initialText As String, signInAgain As ExchangeEntry) As ExchangeEntry
        Dim door = ConnectDoor
        If door IsNot Nothing Then Return door(owner, initialText, signInAgain)
        Return Nothing
    End Function

    Friend Shared Function ReceivePhoneCode(owner As IWin32Window) As String
        Dim door = ReceivePhoneCodeDoor
        If door IsNot Nothing Then Return door(owner)
        Return Nothing
    End Function

    Friend Shared Sub Export(owner As IWin32Window, resource As ResourceDescriptor, secretStore As IResourceSecretStore)
        Dim door = ExportDoor
        If door IsNot Nothing Then door(owner, resource, secretStore)
    End Sub

    Friend Shared Function ReadConnectFile(ownerHandle As IntPtr) As ExchangeConnectFileRead
        Dim owner As IWin32Window = If(ownerHandle = IntPtr.Zero, Nothing, New OwnerHandleWindow(ownerHandle))
        Using dlg As New OpenFileDialog With {
            .Filter = ExchangeEntryText.OpenFileFilter(),
            .CheckFileExists = True,
            .Multiselect = False}
            If dlg.ShowDialog(owner) <> DialogResult.OK Then Return ExchangeConnectFileRead.UserCancelled()
            If ExchangeQrDecoder.IsImageFile(dlg.FileName) Then
                Dim decoded As QrDecodeResult = QrCodeDecoder.DecodeFile(dlg.FileName)
                If decoded.Succeeded Then Return ExchangeConnectFileRead.Ok(decoded.Text)
                Return ExchangeConnectFileRead.Failed(decoded.FailureMessage)
            End If
            Dim bytes As Byte() = ExchangeConsumerPortsFactory.ReadBounded(dlg.FileName)
            Dim input As ExchangeConnectInput = ExchangeConnectInput.ClassifyFile(bytes)
            If input.Kind = ExchangeConnectInputKind.Refused Then
                Return ExchangeConnectFileRead.Failed(ExchangeEntryText.InputRefusal(input.Reason, input.Looks))
            End If
            Return ExchangeConnectFileRead.Ok(Encoding.UTF8.GetString(bytes).Trim().TrimStart(ChrW(65279)).Trim())
        End Using
    End Function

    Friend Shared Sub ShowConnectPinMismatch(ownerHandle As IntPtr, endpoint As String, expected As String, seen As String, Optional isNotNamed As Boolean = False)
        Dim owner As IWin32Window = If(ownerHandle = IntPtr.Zero, Nothing, New OwnerHandleWindow(ownerHandle))
        Dim door = PinMismatchDoor
        If door IsNot Nothing Then
            door(owner, ExchangeEntryText.ConnectTitle(), ExchangeEntryText.PinMismatch(endpoint, expected, seen, isNotNamed), expected, seen)
            Return
        End If
        ViewerBox.ShowNamed(owner, "AS-OK", "q.connect-pin-mismatch",
                            ExchangeEntryText.PinMismatch(endpoint, expected, seen, isNotNamed),
                            ExchangeEntryText.ConnectTitle(),
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
    End Sub

    Friend Shared Function ConfirmTrust(owner As IWin32Window, title As String, question As String, fingerprint As String, Optional questionId As String = "q.connect-trust") As Boolean
        Dim door = ConfirmTrustDoor
        If door IsNot Nothing Then Return door(owner, title, question, fingerprint)
        Return AskDialogs.Choose(owner, AskSpecs.TrustCertificate(title, question, questionId)) = AskSpecs.TrustAccept
    End Function

    Friend Shared Function ConfirmConnectTrust(ownerHandle As IntPtr, hostPort As String, fingerprint As String) As Boolean
        Dim owner As IWin32Window = If(ownerHandle = IntPtr.Zero, Nothing, New OwnerHandleWindow(ownerHandle))
        Return ConfirmTrust(owner, ExchangeEntryText.TrustTitle(), ExchangeEntryText.TrustQuestion(hostPort, fingerprint), fingerprint, "q.connect-trust")
    End Function

    Friend Shared Function PickOpenFile(ownerHandle As IntPtr, title As String, filter As String) As String
        Dim owner As IWin32Window = If(ownerHandle = IntPtr.Zero, Nothing, New OwnerHandleWindow(ownerHandle))
        Using dlg As New OpenFileDialog With {
            .Title = If(title, String.Empty),
            .Filter = If(filter, String.Empty),
            .CheckFileExists = True,
            .Multiselect = False}
            If dlg.ShowDialog(owner) <> DialogResult.OK Then Return Nothing
            Return dlg.FileName
        End Using
    End Function

    Friend Shared Function PickSaveFile(ownerHandle As IntPtr, title As String, fileName As String,
                                        filter As String, defaultExt As String) As String
        Dim owner As IWin32Window = If(ownerHandle = IntPtr.Zero, Nothing, New OwnerHandleWindow(ownerHandle))
        Using dlg As New SaveFileDialog With {
            .Title = If(title, String.Empty),
            .FileName = If(fileName, String.Empty),
            .Filter = If(filter, String.Empty),
            .DefaultExt = If(defaultExt, String.Empty)}
            If dlg.ShowDialog(owner) <> DialogResult.OK Then Return Nothing
            Return dlg.FileName
        End Using
    End Function

    Private NotInheritable Class OwnerHandleWindow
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

End Class

Friend NotInheritable Class ResourcePinPromptUi
    Private Sub New()
    End Sub

    Friend Shared Property KitDoor As Func(Of IWin32Window, String, Boolean, String)
    Friend Shared Property KitCheckDoor As Func(Of IWin32Window, String, Func(Of String, CancellationToken, Task(Of String)), String)

    Friend Shared Function Ask(owner As IWin32Window, resourceName As String, Optional retry As Boolean = False) As String
        Dim door = KitDoor
        If door IsNot Nothing Then Return door(owner, resourceName, retry)
        Return Nothing
    End Function

    Friend Shared Function AskWithCheck(owner As IWin32Window, resourceName As String,
                                        check As Func(Of String, CancellationToken, Task(Of String))) As String
        Dim door = KitCheckDoor
        If door IsNot Nothing Then Return door(owner, resourceName, check)
        Return Nothing
    End Function
End Class
#End If
