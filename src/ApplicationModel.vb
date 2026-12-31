Option Strict On

Namespace My
    ''' <summary>
    ''' Hand-maintained replacement for My Project\Application.Designer.vb. The VB
    ''' project generator can only emit a constant IsSingleInstance value, whereas the
    ''' .NET 10 build needs the registry-backed policy before Startup runs.
    ''' </summary>
    Partial Friend Class MyApplication

        Public Sub New()
            MyBase.New(Global.Microsoft.VisualBasic.ApplicationServices.AuthenticationMode.Windows)
            ' Not for an elevated process: the framework's own single-instance pipe is
            ' created CurrentUserOnly, and an elevated and an ordinary process cannot
            ' connect to each other's pipe in either direction - Run() then throws
            ' CantStartSingleInstanceException before Startup, a crash with the file
            ' unopened (053 F-03). The mutex path in Startup covers that process instead.
            ' Not for a CLI invocation (APP-COMMANDS / stream-catalog / wallpaper): VB's pipe
            ' would forward the args to StartupNextInstance and exit 0 silently before Startup
            ' reaches ViewerCommandClient.TryRun, StreamCatalogCli or WallpaperRunner. The
            ' wallpaper host must not own that pipe either, or it would swallow viewer launches.
            Dim rawCmdArgs As String() = SingleInstanceProtocol.ExtractCommandLineArgs(System.Environment.GetCommandLineArgs())
            Dim isCliInvocation As Boolean = Streams.StreamCatalogCli.IsCatalogCommandLine(rawCmdArgs)
#If Not NETFRAMEWORK Then
            ViewerStartCheck.Initialize()
            If Not isCliInvocation Then
                isCliInvocation = AppCommands.ViewerCommandTable.IsCommandLine(rawCmdArgs) OrElse ViewerStartCheck.IsActive OrElse
                    WallpaperCli.ParseCommand(rawCmdArgs) <> WallpaperCliCommand.None
            End If
#End If
            Me.IsSingleInstance = SingleInstanceProtocol.ShouldUseVbSingleInstance(
                MultiWindowPolicy.AllowNewWindows(),
                SingleInstanceProtocol.IsProcessElevated(),
                isCliInvocation)
            Me.EnableVisualStyles = False
            Me.SaveMySettingsOnExit = True
            Me.ShutDownStyle = Global.Microsoft.VisualBasic.ApplicationServices.ShutdownMode.AfterMainFormCloses
        End Sub

        Protected Overrides Sub OnCreateMainForm()
            Me.MainForm = Global.fmsl.Main_Form
        End Sub

        Protected Overrides Function OnInitialize(commandLineArgs As System.Collections.ObjectModel.ReadOnlyCollection(Of String)) As Boolean
#If Not NETFRAMEWORK Then
            ViewerStartCheck.Initialize()
            If ViewerStartCheck.IsActive Then
                ' Must run BEFORE MyBase.OnInitialize constructs WindowsFormsSynchronizationContext
                ' (a hidden MarshalingControl that sets NativeWindow.t_anyHandleCreated = True).
                ViewerStartCheck.ApplyUnhandledExceptionMode()
            End If
#End If
            Me.MinimumSplashScreenDisplayTime = 0
            Return MyBase.OnInitialize(commandLineArgs)
        End Function

#If Not NETFRAMEWORK Then
        Protected Overrides Function OnUnhandledException(e As Global.Microsoft.VisualBasic.ApplicationServices.UnhandledExceptionEventArgs) As Boolean
            If ViewerStartCheck.IsActive Then
                Dim ex As System.Exception = If(e IsNot Nothing, e.Exception, Nothing)
                ViewerStartCheck.WriteResult("error", System.Windows.Forms.Application.ProductVersion, 0, False,
                                             ViewerStartCheck.FormatFaultDetail(ex, "unknown startup exception"))
                System.Environment.Exit(1)
            End If
            Return MyBase.OnUnhandledException(e)
        End Function
#End If
    End Class
End Namespace
