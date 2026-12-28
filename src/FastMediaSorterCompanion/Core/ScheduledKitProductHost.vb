Option Explicit On
Option Strict On

' FMSWIN-0941: the Share Manager's side of the scheduled kit's host seam (Sza.ScheduledKit, IScheduledKitHost). The
' library names no type of this program; what it needs from it comes through here. Installed at the start of
' Program.Main (and by CompanionGlobals.SettingsAppNameOverride for harnesses), before any scheduled or resource code runs.

''' <summary>The Share Manager as the host of the scheduled-operations library.</summary>
Friend NotInheritable Class ShareManagerScheduledHost
    Inherits DefaultScheduledKitHost

    ''' <summary>Raised when the library reports a new tray state (the tray item subscribes, FMSWIN-0943).</summary>
    Friend Shared Event TrayStateReported(state As ScheduledTrayState)
    ''' <summary>Raised when the library reports an unattended failure (the tray balloon subscribes, FMSWIN-0943).</summary>
    Friend Shared Event ErrorReported(title As String, text As String)

    ''' <summary>This program's folder under LocalAppData\SZA for the service image (FMSWIN-0956). Every registration call
    ''' of the scheduled kit takes the same name.</summary>
    Friend Const ServiceProgramFolder As String = AppCommands.ShareManagerCommandTable.ProductId

    ''' <summary>FMSWIN-0931: the uninstaller's switch; deletes the service this copy registered.</summary>
    Friend Const RemoveServiceSwitch As String = "--remove-scheduled-service"

    ''' <summary>FMSWIN-0956: the exe switches of the Windows-service host (SCHEDULED-OPERATIONS group J). True when the
    ''' command line belonged to the service or its elevated helper and the process must exit with
    ''' <paramref name="exitCode"/>. Call after <see cref="Install"/>, before any window or single-instance step.</summary>
    Friend Shared Function TryRunServiceSwitch(args As String(), ByRef exitCode As Integer) As Boolean
        If args Is Nothing OrElse args.Length = 0 Then Return False
        If String.Equals(args(0), ScheduledServiceRuntime.ServiceSwitch, StringComparison.OrdinalIgnoreCase) Then
            exitCode = ScheduledServiceRuntime.Run(args)
            Return True
        End If
        If String.Equals(args(0), RemoveServiceSwitch, StringComparison.Ordinal) Then
            Dim removed As ScheduledServiceResult = ScheduledServiceRegistration.RemoveForThisCopy(ServiceProgramFolder)
            If Not String.IsNullOrEmpty(removed.Message) Then AppFileLogger.WriteLine("Scheduled service removal: " & removed.ExitCode.ToString() & " - " & removed.Message)
            exitCode = removed.ExitCode
            Return True
        End If
        If Not String.Equals(args(0), ScheduledServiceRegistration.RegisterSwitch, StringComparison.Ordinal) AndAlso
           Not String.Equals(args(0), ScheduledServiceRegistration.PasswordSwitch, StringComparison.Ordinal) Then Return False
        ' The helper shows the Windows password prompt in this process, in the person's language.
        CompanionGlobals.LoadLanguage()
        Return ScheduledServiceRegistration.TryRunElevated(args, exitCode)
    End Function

    ''' <summary>FMSWIN-0956: brings the registered service's image up to this program's version, off the start path.</summary>
    Friend Shared Sub RefreshServiceImageInBackground()
        Threading.Tasks.Task.Run(
            Sub()
                Try
                    Dim result As ScheduledServiceResult = ScheduledServiceRegistration.RefreshImage(ServiceProgramFolder)
                    If Not String.IsNullOrEmpty(result.Message) Then
                        AppFileLogger.WriteLine("Scheduled service image: " & result.ExitCode.ToString() & " - " & result.Message)
                    End If
                Catch ex As Exception
                    AppFileLogger.LogException("Scheduled service: refreshing the image", ex)
                End Try
            End Sub)
    End Sub

    ''' <summary>Installs this host, the Drive channel of the exchange side and the product name of the election.</summary>
    Friend Shared Sub Install()
        If TypeOf ScheduledKitHost.Current Is ShareManagerScheduledHost Then Return
        ScheduledKitHost.Install(New ShareManagerScheduledHost(), AppCommands.ShareManagerCommandTable.ProductId)
        ' FMSWIN-0942: the library's Drive side reaches this program's channel only through these two hooks.
        ScheduledDriveRegistry.TokenPresentHook = Function() DriveChannelHosts.TokenPresent.Invoke()
        ScheduledDriveRegistry.StartServiceHook = Function()
                                                      Dim channel As DriveChannelHost = DriveChannelHosts.Current()
                                                      channel.StartIfSignedIn()
                                                      Return channel.Service
                                                  End Function
        ' FMSWIN-0943: the library's window door opens over this program's live page context, and the remote device
        ' picker says a device's presence in this program's words.
        ScheduledUiContext.Live = Function() ManagerPageContext.Current.Scheduled
        ScheduledRemoteDialog.PresenceText = Function(device) ExchangeDeviceText.PresenceText(device)
        ScheduledRemoteDialog.ProgramLabel = Function(device) ExternalControlWords.ProgramDisplayName(device.Product)
    End Sub

    Public Overrides Sub Log(line As String)
        AppFileLogger.WriteLine(line)
    End Sub

    Public Overrides ReadOnly Property UiLanguage As String
        Get
            Return Localization.CurrentCode
        End Get
    End Property

    ''' <summary>The viewer's own hive (HKCU VB settings under SZA\FastMediaSorter), shared by both programs.</summary>
    Public Overrides Function ReadSetting(name As String) As String
        Dim value As String = ScheduledRegistry.ReadSetting(App_name, Second_App_Name, name, "")
        Return If(String.IsNullOrEmpty(value), Nothing, value)
    End Function

    Public Overrides Sub WriteSetting(name As String, value As String)
        ScheduledRegistry.WriteSetting(App_name, Second_App_Name, name, If(value, ""))
    End Sub

    Public Overrides ReadOnly Property ProductName As String
        Get
            Return ProductNames.ShareManager
        End Get
    End Property

    ''' <summary>The resource list and credential handles stay where the viewer keeps them, so both programs see one list.</summary>
    Public Overrides ReadOnly Property SettingsApplication As String
        Get
            Return App_name
        End Get
    End Property

    Public Overrides ReadOnly Property SettingsSection As String
        Get
            Return Second_App_Name
        End Get
    End Property

    Public Overrides Sub OpenHelp(surface As String)
        If String.IsNullOrWhiteSpace(surface) Then Return
        ContextHelp.Open(surface, Localization.CurrentCode)
    End Sub

    Public Overrides Sub TrayStateChanged(state As ScheduledTrayState)
        RaiseEvent TrayStateReported(state)
    End Sub

    Public Overrides Sub NotifyError(title As String, text As String)
        RaiseEvent ErrorReported(title, text)
    End Sub

    ''' <summary>The scheduled features follow the installer's "scheduled" choice; the exchange side its own gate.</summary>
    Public Overrides Function FeatureOffered(feature As String) As Boolean
        Select Case If(feature, "").ToLowerInvariant()
            Case "scheduled", "backup", "fill"
                If ScheduledServiceRuntime.IsServiceProcess Then
                    Dim origin As String = ScheduledServiceRuntime.OriginDirectory()
                    ' A missing origin is handled by the engine's rule 37, not mistaken for a disabled feature.
                    If origin.Length = 0 Then Return True
                    Return InstallComponentSelection.Read(origin, Function(view) ScheduledRegistry.OpenUser(view:=view)).Scheduling
                End If
                Return InstallComponentSelection.Current.Scheduling
            Case "exchange"
                Return ExchangeAvailable
            Case Else
                Return False
        End Select
    End Function

    Public Overrides Function FileDoSearchPlaces() As IReadOnlyList(Of String)
        Dim places As New List(Of String)()
        Try
            For Each folder As String In FileDoDiskManager.RegisteredInstallDirectories()
                If Not String.IsNullOrEmpty(folder) AndAlso Not places.Contains(folder, StringComparer.OrdinalIgnoreCase) Then places.Add(folder)
            Next
        Catch ex As Exception
            AppFileLogger.WriteLine("Scheduled kit: FileDO places could not be listed - " & ex.GetType().Name)
        End Try
        Return places
    End Function

    ''' <summary>The actual logon autostart state used by Overview; a read failure is logged and answers False.</summary>
    Public Overrides ReadOnly Property AutostartEnabled As Boolean
        Get
            Try
                Return AutostartManager.IsEnabled()
            Catch ex As Exception
                AppFileLogger.LogException("Scheduled operations: reading the autostart setting", ex)
                Return False
            End Try
        End Get
    End Property

    Public Overrides ReadOnly Property ExchangeAvailable As Boolean
        Get
            If ScheduledServiceRuntime.IsServiceProcess Then Return False
            Return ExchangeFeatures.IsEnabled()
        End Get
    End Property
End Class
