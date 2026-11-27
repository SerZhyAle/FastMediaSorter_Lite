Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Fms.UiKit.Host
Imports Fms.UiKit.Model

''' <summary>What Share Manager declarations may touch.</summary>
Friend NotInheritable Class ManagerPageContext
    Friend Property Engine As ScheduledEngine
    Friend Property AutostartEnabled As Func(Of Boolean)
    Friend Property FeatureEnabled As Func(Of Boolean)
    Friend Property SetFeatureEnabled As Action(Of Boolean)
    Friend Property Session As IPageSession
    Friend Property Snapshot As ManagerSnapshotService
    Friend Property Parts As IInstalledParts
    Friend Property LastPageId As String
    Friend Property WriteFirstStepsDismissed As Action(Of Boolean)
    Friend Property ExchangeServerGateOpen As Func(Of Boolean)

    Private Shared s_parts As IInstalledParts
    Private Shared s_session As IPageSession

    ''' <summary>The opener of share-main records what Current hands out (Current itself holds no state).</summary>
    Friend Shared Sub UseShell(parts As IInstalledParts, session As IPageSession)
        s_parts = parts
        s_session = session
    End Sub

    ''' <summary>The live context, built on each read (it holds no state of its own).</summary>
    Friend Shared ReadOnly Property Current As ManagerPageContext
        Get
            Dim engine As ScheduledEngine = ScheduledHost.Engine
            Dim parts As IInstalledParts = If(s_parts, New ManagerInstalledParts(Function() "", Function() False))
            Return New ManagerPageContext With {
                .Engine = engine,
                .AutostartEnabled = AddressOf ReadAutostart,
                .FeatureEnabled = Function() engine.FeatureEnabled,
                .SetFeatureEnabled = Sub(value) engine.FeatureEnabled = value,
                .Session = s_session,
                .Snapshot = ManagerSnapshotService.Instance,
                .Parts = parts,
                .LastPageId = ReadLastPageId(),
                .WriteFirstStepsDismissed = AddressOf ShareSettings.WriteFirstStepsDismissed,
                .ExchangeServerGateOpen = AddressOf ExchangeFirstRunModel.GateOpen
            }
        End Get
    End Property

    ''' <summary>Copies the first non-empty seed record into <paramref name="target"/> when <paramref name="target"/>
    ''' is empty, leaving the seed keys untouched (STRUCTURE_SM.md 3.0, coverage repair G-10).</summary>
    Friend Shared Sub SeedContextOnce(target As String, ParamArray seeds As String())
        SeedContextOnce(target,
                        Function(key) GetSetting(App_name, Second_App_Name, key, String.Empty),
                        Sub(key, value) SaveSetting(App_name, Second_App_Name, key, value),
                        seeds)
    End Sub

    ''' <summary>Pure testable overload of <see cref="SeedContextOnce(String, String())"/>.</summary>
    Friend Shared Sub SeedContextOnce(target As String, read As Func(Of String, String),
                                      write As Action(Of String, String), ParamArray seeds As String())
        If String.IsNullOrEmpty(target) OrElse read Is Nothing OrElse write Is Nothing OrElse seeds Is Nothing Then Return
        If Not String.IsNullOrEmpty(read(target)) Then Return
        For Each seed As String In seeds
            If String.IsNullOrEmpty(seed) Then Continue For
            Dim value As String = read(seed)
            If Not String.IsNullOrEmpty(value) Then
                write(target, value)
                Return
            End If
        Next
    End Sub

    Private Shared Function ReadLastPageId() As String
        Try
            Dim host As KitHost = KitHost.Current
            If host Is Nothing Then Return ""
            Dim state As NavState = host.LoadNavState(SettingsRoutes.ContextKey(SettingsDestination.Manager))
            Return If(state IsNot Nothing AndAlso Not String.IsNullOrEmpty(state.LastPageId), state.LastPageId, "")
        Catch
            Return ""
        End Try
    End Function

    Private Shared Function ReadAutostart() As Boolean
        Try
            Dim settings As New ShareSettings()
            settings.Load()
            Return settings.AutostartEnabled
        Catch
            Return False
        End Try
    End Function
End Class
