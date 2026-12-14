#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks

' FMSWIN-0393 specs/21 slice 21-A3 (structure 15 item 8): the connection test of a resource, moved from
' Resource_List_Panel.OnTest, TestDriveAsync and TestShareAsync. One implementation for the list's «Проверить» and
' the editor's inline test. The password never enters a verdict text.

''' <summary>The sentence of a connection test and how it is said: <see cref="Ok"/> (success), <see cref="Warning"/>
''' (an open port that is not SSH, a folder the person may not read) or neither (failure). The page maps these to its
''' own tones - this folder imports no kit namespace.</summary>
Friend NotInheritable Class TestVerdict

    Friend Sub New(text As String, ok As Boolean, Optional warning As Boolean = False)
        Me.Text = If(text, "")
        Me.Ok = ok
        Me.Warning = warning AndAlso Not ok
    End Sub

    Friend ReadOnly Property Text As String
    Friend ReadOnly Property Ok As Boolean
    ''' <summary>Not a success and not a failure: the page says it in the warning tone.</summary>
    Friend ReadOnly Property Warning As Boolean

End Class

''' <summary>
''' Tests a resource the only honest way: a share of this computer by looking at its folder, an SFTP server by asking
''' every address it has (by opening it through the exchange server when it has none), a network share by opening it and
''' reading its top folder, a Google Drive resource by one listing. Everything that reaches the outside (the connection, the probe, the listing, the folder check, the
''' credential store) is a constructor argument, so the facts drive the same code the pages run; nothing here names a
''' form.
''' </summary>
Friend NotInheritable Class ResourceTester

    Private ReadOnly secrets As IResourceSecretStore
    Private ReadOnly connect As Func(Of ResourceDescriptor, String, CancellationToken, Task(Of ConnectOutcome))
    Private ReadOnly probeSftp As Func(Of String, Integer, CancellationToken, Task(Of ProbeVerdict))
    Private ReadOnly listDrive As Func(Of ResourceDescriptor, CancellationToken, Task(Of ResourceFailure))
    Private ReadOnly classifyFolder As Func(Of String, WorkerShares.FolderPresence)
    Private ReadOnly passwordMissingSource As Func(Of String)

    ''' <param name="secretStore">Where a stored password is read from; Nothing = the machine's DPAPI store.</param>
    ''' <param name="connectOverride">Nothing = <see cref="ResourceConnect.ConnectAsync"/> without a trust prompt, with the
    ''' resource's own way through the exchange server.</param>
    ''' <param name="sftpProbeOverride">Nothing = <see cref="ResourceProbe.ProbeSftpAsync"/>.</param>
    ''' <param name="driveListingOverride">Nothing = one real listing of the folder through Google Drive.</param>
    ''' <param name="classifyFolderOverride">Nothing = <see cref="WorkerShares.ClassifyFolder"/>.</param>
    ''' <param name="passwordMissingText">The sentence said when a network share has no stored password and none was typed
    ''' (a warning); Nothing = the kit page's own sentence. The old resource panel passes its own, unchanged one.</param>
    Friend Sub New(Optional secretStore As IResourceSecretStore = Nothing,
                   Optional connectOverride As Func(Of ResourceDescriptor, String, CancellationToken, Task(Of ConnectOutcome)) = Nothing,
                   Optional sftpProbeOverride As Func(Of String, Integer, CancellationToken, Task(Of ProbeVerdict)) = Nothing,
                   Optional driveListingOverride As Func(Of ResourceDescriptor, CancellationToken, Task(Of ResourceFailure)) = Nothing,
                   Optional classifyFolderOverride As Func(Of String, WorkerShares.FolderPresence) = Nothing,
                   Optional passwordMissingText As Func(Of String) = Nothing)
        passwordMissingSource = passwordMissingText
        secrets = If(secretStore, New RegistryResourceSecretStore())
        connect = connectOverride
        If connect Is Nothing Then
            connect = Function(d As ResourceDescriptor, password As String, ct As CancellationToken) ResourceConnect.ConnectAsync(d, password, Nothing, Nothing, Nothing, ct,
                tunnelSource:=ExchangeTunnelSources.For(d, secrets, Function(fingerprint As String, c As CancellationToken) False, Function(fingerprint As String) False))
        End If
        probeSftp = sftpProbeOverride
        If probeSftp Is Nothing Then
            probeSftp = Function(host As String, port As Integer, ct As CancellationToken) ResourceProbe.ProbeSftpAsync(host, port, ct)
        End If
        listDrive = driveListingOverride
        If listDrive Is Nothing Then listDrive = AddressOf TestDriveAsync
        classifyFolder = classifyFolderOverride
        If classifyFolder Is Nothing Then classifyFolder = AddressOf WorkerShares.ClassifyFolder
    End Sub

    ''' <summary>Runs the test of <paramref name="descriptor"/>. <paramref name="typedPassword"/> is the password typed in
    ''' the editor and not saved yet (Nothing or empty: use the stored one). Returns Nothing when the run was cancelled
    ''' - the caller says nothing then.</summary>
    Friend Async Function TestAsync(descriptor As ResourceDescriptor, typedPassword As String, ct As CancellationToken) As Task(Of TestVerdict)
        If descriptor Is Nothing Then Return Nothing
        Dim verdict As TestVerdict = Await RunAsync(descriptor, typedPassword, ct).ConfigureAwait(True)
        Return If(verdict Is Nothing, Nothing, Scrubbed(verdict, typedPassword))
    End Function

    Private Async Function RunAsync(current As ResourceDescriptor, typedPassword As String, ct As CancellationToken) As Task(Of TestVerdict)
        ' A managed row is a folder of this machine: the honest test is the folder itself,
        ' right now - no credential read, no dial. "Not there" and "not for this user"
        ' are different sentences: a service-held FileDO disk is mounted with FileDO's
        ' private SYSTEM-only DACL, and the share itself may be perfectly alive.
        If WorkerShares.IsManaged(current) Then
            Select Case classifyFolder(current.RootPath)
                Case WorkerShares.FolderPresence.Present
                    Return New TestVerdict(Localization.T("Папка открывается"), True)
                Case WorkerShares.FolderPresence.Denied
                    Return New TestVerdict(Localization.TF("Нет доступа к папке на этом компьютере - она смонтирована службой. Проверьте общую папку в {0}", ProductNames.ShareManager),
                                           False, warning:=True)
                Case Else
                    Return New TestVerdict(Localization.TF("Папки нет на диске - проверьте общую папку в {0}", ProductNames.ShareManager), False)
            End Select
        End If
        If current.Kind = ResourceKind.Drive Then
            ' There is nothing to probe but the road itself: a real listing, which takes as long as the other device takes to answer (item CQ).
            Dim failure As ResourceFailure = Await listDrive(current, ct).ConfigureAwait(True)
            If ct.IsCancellationRequested Then Return Nothing
            Return If(failure Is Nothing, New TestVerdict(ExchangeResourceText.DriveAnswered(), True),
                      New TestVerdict(ResourceMessages.ForFailure(failure), False))
        ElseIf current.Kind = ResourceKind.Sftp AndAlso ResourceConnect.CandidatesOf(current).Count > 0 Then
            ' Every address is asked, in the producer's order: a stale LAN address next to a live
            ' port forward is the ordinary state of an imported resource, and saying only the
            ' first verdict would call a working resource broken. The overall severity is the
            ' best news the addresses carry: one live SSH answers for the resource, an open
            ' port that is not SSH is a warning, silence is the failure (131 §3.4).
            Dim answers As New List(Of String)()
            Dim reachable As Boolean = False
            Dim openPortOnly As Boolean = False
            For Each endpoint As FmsEndpoint In ResourceConnect.CandidatesOf(current).Distinct(New EndpointKeyComparer())
                Dim verdict As ProbeVerdict = Await probeSftp(endpoint.Host, endpoint.Port, ct).ConfigureAwait(True)
                If ct.IsCancellationRequested Then Return Nothing
                answers.Add(endpoint.Host & ":" & endpoint.Port.ToString(CultureInfo.InvariantCulture) & " - " & ResourceProbe.VerdictSentence(verdict))
                If verdict = ProbeVerdict.SshOk Then reachable = True
                ' Something accepted the connection. Whether it is SSH is undetermined for an open port that says something else AND for
                ' one that closed before any banner (SHARE-SESSION 1.3 (iii): a server at its connection limit does that) - a warning, not a failure.
                If verdict = ProbeVerdict.PortOpen OrElse verdict = ProbeVerdict.ClosedBeforeBanner Then openPortOnly = True
            Next
            Return New TestVerdict(String.Join("; ", answers), reachable, warning:=Not reachable AndAlso openPortOnly)
        End If
        Dim outcome As TestVerdict = Await TestShareAsync(current, typedPassword, ct).ConfigureAwait(True)
        If ct.IsCancellationRequested Then Return Nothing
        Return outcome
    End Function

    ''' <summary>One listing of a folder through Google Drive, off the UI thread. Nothing when the other device answered.</summary>
    Private Shared Async Function TestDriveAsync(resource As ResourceDescriptor, ct As CancellationToken) As Task(Of ResourceFailure)
        Try
            Dim provider As New DriveProvider(New ExchangeAgentDriveChannel(), resource.ExchangeResourceId, resource.ExchangeDeviceName)
            Await Task.Run(Sub() provider.ListEntries(resource.RootPath, ct)).ConfigureAwait(True)
            Return Nothing
        Catch ex As Exception When TypeOf ex Is ResourceFailureException OrElse TypeOf ex Is OperationCanceledException OrElse TypeOf ex Is IO.IOException
            Return ResourceFailure.FromException(ex)
        End Try
    End Function

    Private NotInheritable Class EndpointKeyComparer
        Implements IEqualityComparer(Of FmsEndpoint)
        Public Overloads Function Equals(x As FmsEndpoint, y As FmsEndpoint) As Boolean Implements IEqualityComparer(Of FmsEndpoint).Equals
            Return String.Equals(x.Key(), y.Key(), StringComparison.Ordinal)
        End Function
        Public Overloads Function GetHashCode(obj As FmsEndpoint) As Integer Implements IEqualityComparer(Of FmsEndpoint).GetHashCode
            Return obj.Key().GetHashCode()
        End Function
    End Class

    ''' <summary>A share is tested the only honest way: by opening it and reading its top folder, with the typed
    ''' password (else the stored credential), then letting go of the connection. An SFTP resource without a direct
    ''' address is tested the same way: there is no address to ask, only the way through the exchange server.</summary>
    Private Async Function TestShareAsync(current As ResourceDescriptor, typedPassword As String, ct As CancellationToken) As Task(Of TestVerdict)
        Dim secret As String
        If Not String.IsNullOrEmpty(typedPassword) Then
            secret = typedPassword
        Else
            Dim credential As CredentialReadResult = ResourceCommit.ReadCredential(current, secrets)
            If credential.Outcome <> CredentialReadOutcome.Ok Then
                Return New TestVerdict(If(passwordMissingSource Is Nothing, Localization.T("Пароль не введён."), passwordMissingSource()),
                                       False, warning:=True)
            End If
            secret = credential.Secret
        End If
        Dim outcome As ConnectOutcome = Await connect(current, secret, ct).ConfigureAwait(True)
        If Not outcome.Succeeded Then
            Return New TestVerdict(ResourceMessages.ForFailure(outcome.Failure), False)
        End If
        Try
            Await Task.Run(Sub() outcome.Provider.ListEntries(current.RootPath, ct))
            Return New TestVerdict(Localization.T("Папка открывается"), True)
        Catch ex As Exception
            Return New TestVerdict(ResourceMessages.ForFailure(ResourceFailure.FromException(ex)), False)
        Finally
            DirectCast(outcome.Provider, IDisposable)?.Dispose()
        End Try
    End Function

    ''' <summary>A password never enters a verdict text: should a failure sentence ever carry the typed one,
    ''' it is blanked. (A one- or two-character password is not searched for: it would mangle the sentence.)</summary>
    Private Shared Function Scrubbed(verdict As TestVerdict, typedPassword As String) As TestVerdict
        If String.IsNullOrEmpty(typedPassword) OrElse typedPassword.Length < 3 OrElse
           verdict.Text.IndexOf(typedPassword, StringComparison.Ordinal) < 0 Then Return verdict
        Return New TestVerdict(verdict.Text.Replace(typedPassword, "***"), verdict.Ok, verdict.Warning)
    End Function

End Class
#End If
