Option Strict On

' FMSWIN-0941 (FMSWIN-0927 D3). Everything a host program decides for scheduled file operations comes through this
' seam: where diagnostics go, the language it shows, its own settings store, the resource registry it reads (FMSWIN-0961),
' its name, help, tray, error notices, what it offers, where FileDO may live, its autostart state and whether the
' exchange side (Drive, remote schedule) is there. The library names no program type. The default host logs nothing, speaks English and offers nothing;
' a program installs its own at startup (the Share Manager: Program.Main, ShareManagerScheduledHost.Install).

''' <summary>The tray state a host may show for scheduled operations.</summary>
Public Enum ScheduledTrayState
    ''' <summary>Nothing runs and nothing is paused.</summary>
    Idle = 0
    ''' <summary>At least one operation is running.</summary>
    Running = 1
    ''' <summary>The user paused scheduled operations.</summary>
    Paused = 2
    ''' <summary>The last run of an operation failed and has not been seen.</summary>
    Failed = 3
End Enum

''' <summary>Optional, beside <see cref="IScheduledKitHost"/> (FMSWIN-0960): a host that implements it decides the whole
''' FileDO search order (SIBLING-INVOCATION rule 2). The library then tries only these folders, in this order, skips any
''' that is not an absolute path, and adds no bundle, variable, development tree or PATH entry of its own.</summary>
Public Interface IScheduledKitFileDoOrder
    ''' <summary>Absolute folders where filedo.exe may be found, most preferred first.</summary>
    Function FileDoSearchOrder() As IReadOnlyList(Of String)
End Interface

''' <summary>What a host program supplies to the scheduled-operations library.</summary>
Public Interface IScheduledKitHost
    ''' <summary>One diagnostic log line (never a secret).</summary>
    Sub Log(line As String)
    ''' <summary>The language code the program shows (never the Windows culture); empty means English.</summary>
    ReadOnly Property UiLanguage As String
    ''' <summary>A named setting from the host's own store; Nothing when it is not set.</summary>
    Function ReadSetting(name As String) As String
    ''' <summary>Writes a named setting into the host's own store.</summary>
    Sub WriteSetting(name As String, value As String)
    ''' <summary>The visible name of the host program.</summary>
    ReadOnly Property ProductName As String
    ''' <summary>The VB settings application of the host's own hive: the engine's switches (feature on, pause,
    ''' missed runs, delete to the Recycle Bin) live under it, and by default the resource registry too.</summary>
    ReadOnly Property SettingsApplication As String
    ''' <summary>The VB settings section of the host's own hive under <see cref="SettingsApplication"/>.</summary>
    ReadOnly Property SettingsSection As String
    ''' <summary>FMSWIN-0961: the VB settings application of the resource registry the SFTP/SMB sides come from - the
    ''' resource list and, beside it, the section of the credential handles. The default host answers
    ''' <see cref="SettingsApplication"/>. A host whose pair differs from its settings pair reads another program's
    ''' registry and does not own it: the library then writes nothing there except the pin-changed mark of a run.</summary>
    ReadOnly Property ResourceRegistryApplication As String
    ''' <summary>FMSWIN-0961: the VB settings section of the resource list under
    ''' <see cref="ResourceRegistryApplication"/>; the default host answers <see cref="SettingsSection"/>.</summary>
    ReadOnly Property ResourceRegistrySection As String
    ''' <summary>Opens the help page of a surface (a help-map id) in the host's way.</summary>
    Sub OpenHelp(surface As String)
    ''' <summary>The tray state of scheduled operations changed. May be called on a worker thread;
    ''' dispatch UI changes asynchronously and return without calling back into the session.</summary>
    Sub TrayStateChanged(state As ScheduledTrayState)
    ''' <summary>An unattended run failed: tell the user the host's way (balloon, notice).
    ''' May be called on a worker thread; dispatch UI changes asynchronously and return without calling back into the session.</summary>
    Sub NotifyError(title As String, text As String)
    ''' <summary>True when the host offers the named feature (for example "scheduled", "backup", "fill").</summary>
    Function FeatureOffered(feature As String) As Boolean
    ''' <summary>Folders where FileDO may be found, most preferred first.</summary>
    Function FileDoSearchPlaces() As IReadOnlyList(Of String)
    ''' <summary>True when the host starts with the user's session.</summary>
    ReadOnly Property AutostartEnabled As Boolean
    ''' <summary>True when the exchange side (Drive, remote schedule) is available to this host.</summary>
    ReadOnly Property ExchangeAvailable As Boolean
End Interface

''' <summary>The process-wide host, installed once at startup.</summary>
Public NotInheritable Class ScheduledKitHost
    Private Shared _current As IScheduledKitHost = New DefaultScheduledKitHost()

    Private Sub New()
    End Sub

    ''' <summary>The installed host; the default one until a program installs its own.</summary>
    Public Shared ReadOnly Property Current As IScheduledKitHost
        Get
            Return _current
        End Get
    End Property

    ''' <summary>Installs the host of this program.</summary>
    Public Shared Sub Install(host As IScheduledKitHost)
        If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))
        _current = host
    End Sub

    ''' <summary>Installs the process-wide host and its stable product id for the shared-store election
    ''' and change marks. Call once at startup, before opening or starting any session.</summary>
    Public Shared Sub Install(host As IScheduledKitHost, productId As String)
        If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))
        If String.IsNullOrWhiteSpace(productId) Then Throw New ArgumentException("A product id is required.", NameOf(productId))
        ScheduledElection.Product = productId
        Install(host)
    End Sub
End Class

''' <summary>The default host: logs nothing, speaks English, stores nothing and offers nothing. A host program
''' derives from it and overrides what it has.</summary>
Public Class DefaultScheduledKitHost
    Implements IScheduledKitHost

    Public Overridable Sub Log(line As String) Implements IScheduledKitHost.Log
    End Sub

    Public Overridable ReadOnly Property UiLanguage As String Implements IScheduledKitHost.UiLanguage
        Get
            Return String.Empty
        End Get
    End Property

    Public Overridable Function ReadSetting(name As String) As String Implements IScheduledKitHost.ReadSetting
        Return Nothing
    End Function

    Public Overridable Sub WriteSetting(name As String, value As String) Implements IScheduledKitHost.WriteSetting
    End Sub

    Public Overridable ReadOnly Property ProductName As String Implements IScheduledKitHost.ProductName
        Get
            Return String.Empty
        End Get
    End Property

    ''' <summary>The library's own section name; a host that shares resources with the viewer overrides it.</summary>
    Public Overridable ReadOnly Property SettingsApplication As String Implements IScheduledKitHost.SettingsApplication
        Get
            Return "Sza.ScheduledKit"
        End Get
    End Property

    Public Overridable ReadOnly Property SettingsSection As String Implements IScheduledKitHost.SettingsSection
        Get
            Return "Resources"
        End Get
    End Property

    ''' <summary>The host's own settings application: by default a host owns the registry it reads.</summary>
    Public Overridable ReadOnly Property ResourceRegistryApplication As String Implements IScheduledKitHost.ResourceRegistryApplication
        Get
            Return SettingsApplication
        End Get
    End Property

    ''' <summary>The host's own settings section: by default a host owns the registry it reads.</summary>
    Public Overridable ReadOnly Property ResourceRegistrySection As String Implements IScheduledKitHost.ResourceRegistrySection
        Get
            Return SettingsSection
        End Get
    End Property

    Public Overridable Sub OpenHelp(surface As String) Implements IScheduledKitHost.OpenHelp
    End Sub

    Public Overridable Sub TrayStateChanged(state As ScheduledTrayState) Implements IScheduledKitHost.TrayStateChanged
    End Sub

    Public Overridable Sub NotifyError(title As String, text As String) Implements IScheduledKitHost.NotifyError
    End Sub

    Public Overridable Function FeatureOffered(feature As String) As Boolean Implements IScheduledKitHost.FeatureOffered
        Return False
    End Function

    Public Overridable Function FileDoSearchPlaces() As IReadOnlyList(Of String) Implements IScheduledKitHost.FileDoSearchPlaces
        Return Array.Empty(Of String)()
    End Function

    Public Overridable ReadOnly Property AutostartEnabled As Boolean Implements IScheduledKitHost.AutostartEnabled
        Get
            Return False
        End Get
    End Property

    Public Overridable ReadOnly Property ExchangeAvailable As Boolean Implements IScheduledKitHost.ExchangeAvailable
        Get
            Return False
        End Get
    End Property
End Class
