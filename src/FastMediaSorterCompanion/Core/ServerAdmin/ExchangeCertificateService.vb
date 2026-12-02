Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>Renew, replace and import of the exchange server certificate, plus the two system PEM pickers. FMSWIN-0393 stage 15-A2 / 15-C.</summary>
Friend NotInheritable Class ExchangeCertificateService
    Private Sub New()
    End Sub

    Friend Shared Function RenewAsync(ct As CancellationToken) As Task(Of ServerActionResult)
        Return RunAsync(Function() ExchangeProcess.RenewCertificate(), ct)
    End Function

    Friend Shared Function ReplaceAsync(ct As CancellationToken) As Task(Of ServerActionResult)
        Return RunAsync(Function() ExchangeProcess.ReplaceCertificate(), ct)
    End Function

    Friend Shared Function ImportAsync(certificatePath As String, keyPath As String, ct As CancellationToken) As Task(Of ServerActionResult)
        Return RunAsync(Function() ExchangeProcess.ImportCertificate(certificatePath, keyPath), ct)
    End Function

    ''' <summary>Two system file pickers (certificate, then key). Kept in Core so Ui/ stays free of System.Windows.Forms (scan S3).</summary>
    Friend Shared Function PickImportFiles(owner As IntPtr) As (Certificate As String, Key As String)
        Dim win As IWin32Window = If(owner <> IntPtr.Zero, New HandleOwner(owner), Nothing)
        Dim certPath As String
        Using ofd As New OpenFileDialog With {.Title = ExchangeAdminText.PickCertificateTitle(), .Filter = ExchangeAdminText.PemFilter(), .CheckFileExists = True}
            If ofd.ShowDialog(win) <> DialogResult.OK Then Return (Nothing, Nothing)
            certPath = ofd.FileName
        End Using
        Using ofd As New OpenFileDialog With {.Title = ExchangeAdminText.PickKeyTitle(), .Filter = ExchangeAdminText.PemFilter(), .CheckFileExists = True}
            If ofd.ShowDialog(win) <> DialogResult.OK Then Return (Nothing, Nothing)
            Return (certPath, ofd.FileName)
        End Using
    End Function

    Private Shared Async Function RunAsync(action As Func(Of ExchangeProcess.CertificateResult), ct As CancellationToken) As Task(Of ServerActionResult)
        Dim result As ExchangeProcess.CertificateResult = Await Task.Run(action, ct)
        Return New ServerActionResult(ExchangeAdminText.CertificateResult(result), result.Outcome = ExchangeProcess.CertificateOutcome.Done)
    End Function

    Private NotInheritable Class HandleOwner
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
