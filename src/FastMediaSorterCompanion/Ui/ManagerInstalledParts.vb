Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports Fms.UiKit.Host

''' <summary>The installed set of the Share Manager (KIT_API 2.9 part ids). Read on construction and on Reload,
''' never inside Has.</summary>
Friend NotInheritable Class ManagerInstalledParts
    Implements IInstalledParts

    Private ReadOnly _viewerPath As Func(Of String)
    Private ReadOnly _fileDo As Func(Of Boolean)
    Private _has As New Dictionary(Of String, Boolean)(StringComparer.Ordinal)

    ''' <param name="viewerPath">TrayContext.ViewerExePath; "" when no viewer is installed.</param>
    ''' <param name="fileDo">FileDO presence check, normally <see cref="FileDoInstalled()"/>.</param>
    Friend Sub New(viewerPath As Func(Of String), fileDo As Func(Of Boolean))
        _viewerPath = If(viewerPath, Function() "")
        _fileDo = If(fileDo, Function() False)
        Reload()
    End Sub

    ''' <summary>FileDO is installed: its command line (the bundle beside this program, a registered folder) or
    ''' its disk manager is found.</summary>
    Friend Shared Function FileDoInstalled() As Boolean
        Return FileDoInstalled(AddressOf FileDoLocator.Find, AddressOf FileDoDiskManager.Locate)
    End Function

    ''' <summary>The same question over injected look-ups; a look-up that fails counts as "not found".</summary>
    Friend Shared Function FileDoInstalled(cli As Func(Of String), manager As Func(Of String)) As Boolean
        Return Found(cli) OrElse Found(manager)
    End Function

    Private Shared Function Found(locate As Func(Of String)) As Boolean
        Try
            Return Not String.IsNullOrEmpty(locate())
        Catch ex As Exception
            AppFileLogger.LogException("FileDO presence", ex)
            Return False
        End Try
    End Function

    Friend Sub Reload()
        Dim serviceOffered As Boolean = False
        Try
            serviceOffered = ServiceControl.CanSwitchToService() OrElse
                             ServerFeatures.HostMode() = ServerFeatures.ServerHostMode.SystemService
        Catch
            serviceOffered = False
        End Try
        _has = New Dictionary(Of String, Boolean)(StringComparer.Ordinal) From {
            {"viewer", Not String.IsNullOrEmpty(_viewerPath())},
            {"sharing", InstallComponentSelection.Current.Sharing AndAlso WorkerProcess.IsAvailable()},
            {"scheduling", ScheduledHost.IsOffered()},
            {"exchange-account", ExchangeFeatures.IsEnabled()},
            {"exchange-server", ExchangeProcess.IsAvailable()},
            {"remote-admin", ExchangeRemoteAdminFeatures.IsEnabled()},
            {"filedo", _fileDo()},
            {"service", serviceOffered}}
    End Sub

    Public ReadOnly Property SetId As String Implements IInstalledParts.SetId
        Get
            Return "live"
        End Get
    End Property

    Public Function Has(partId As String) As Boolean Implements IInstalledParts.Has
        If String.IsNullOrEmpty(partId) Then Return False
        Dim value As Boolean
        Return _has.TryGetValue(partId, value) AndAlso value
    End Function

    ''' <summary>The installed part ids as a set (for <see cref="LandingFacts.Installed"/>).</summary>
    Friend Function InstalledIds() As ISet(Of String)
        Dim result As New HashSet(Of String)(StringComparer.Ordinal)
        For Each kvp In _has
            If kvp.Value Then result.Add(kvp.Key)
        Next
        Return result
    End Function

End Class
