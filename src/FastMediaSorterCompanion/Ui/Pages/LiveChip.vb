Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model

''' <summary>D9 «В ЭФИРЕ» (FMSWIN-0393 stage 16-E; structure/sm-broadcasts.md section 5). Shown while a broadcast runs
''' and the option «Метка «В эфире» на экране» is on; it never takes focus. The handle lives in LiveOnAirState.ChipHandle.
''' Hidden while the live page is in front (FMSWIN-1107): there it covered the window's toolbar and repeated the page.</summary>
Friend NotInheritable Class LiveChip

    ''' <summary>Set by TrayContext (16-F): opens W1 on a page. Nothing = the chip has no open command.</summary>
    Friend Shared OpenPage As Action(Of String)

    ''' <summary>False until kit hook KH-2 lets a notice re-read its text every second. Until then the chip shows the
    ''' fixed word «В ЭФИРЕ» (an existing key) and the time stays on the page row air_time.</summary>
    Friend Const ChipShowsTime As Boolean = False

    Private Shared _ctx As ManagerPageContext
    Private Shared _ui As SynchronizationContext
    Private Shared _attached As Boolean
    ''' <summary>Runs only while the chip is asked for: the kit raises no event for a page change.</summary>
    Private Shared _watch As System.Windows.Threading.DispatcherTimer

    Private Sub New()
    End Sub

    ''' <summary>Called on the UI thread: by LivePage.Build and by TrayContext at start (16-F). Idempotent.</summary>
    Friend Shared Sub EnsureAttached(ctx As ManagerPageContext)
        If _attached Then Return
        _ctx = ctx
        _ui = SynchronizationContext.Current
        AddHandler LiveOnAirState.Current.Changed, AddressOf OnChanged
        _attached = True
        Sync()
    End Sub

    Friend Shared Sub Detach()
        If Not _attached Then Return
        RemoveHandler LiveOnAirState.Current.Changed, AddressOf OnChanged
        _attached = False
        Watch(False)
        Hide()
    End Sub

    Private Shared Sub OnChanged(change As LiveOnAirChange)
        If change = LiveOnAirChange.ListenersChanged Then Return
        If _ui Is Nothing Then
            Sync()
        Else
            _ui.Post(Sub(state) Sync(), Nothing)
        End If
    End Sub

    ''' <summary>Shows or hides the chip from the on-air state, the stored option and the page in front.
    ''' UI thread only.</summary>
    Friend Shared Sub Sync()
        Dim air As LiveOnAirState = LiveOnAirState.Current
        Dim asked As Boolean = _ctx IsNot Nothing AndAlso air.IsOnAir AndAlso LiveSessionState.Current.OnAirChip
        Watch(asked)
        Dim wanted As Boolean = asked AndAlso Not LivePageInFront()
        If wanted AndAlso air.ChipHandle Is Nothing Then
            air.ChipHandle = KitNotices.Show(Spec(_ctx))
        ElseIf Not wanted Then
            Hide()
        End If
    End Sub

    ''' <summary>True for the share-main window that has the foreground and shows the live page. A minimized or
    ''' hidden window is never active.</summary>
    Friend Shared Function IsLivePage(windowId As String, pageId As String, isActive As Boolean) As Boolean
        Return isActive AndAlso
               String.Equals(windowId, "share-main", StringComparison.Ordinal) AndAlso
               String.Equals(pageId, "live", StringComparison.Ordinal)
    End Function

    Private Shared Function LivePageInFront() As Boolean
        For Each window As Sza.UiKit.Shell.KitWindow In Sza.UiKit.Shell.KitApp.OpenWindows
            If IsLivePage(window.Spec.Id, window.CurrentPageId, window.IsActive) Then Return True
        Next
        Return False
    End Function

    Private Shared Sub Watch(wanted As Boolean)
        If wanted AndAlso _watch Is Nothing Then
            _watch = New System.Windows.Threading.DispatcherTimer With {.Interval = TimeSpan.FromMilliseconds(250)}
            AddHandler _watch.Tick, Sub(sender, e) Sync()
            _watch.Start()
        ElseIf Not wanted AndAlso _watch IsNot Nothing Then
            _watch.Stop()
            _watch = Nothing
        End If
    End Sub

    Private Shared Sub Hide()
        Dim air As LiveOnAirState = LiveOnAirState.Current
        Dim handle As IDisposable = air.ChipHandle
        air.ChipHandle = Nothing
        handle?.Dispose()
    End Sub

    Friend Shared Function Spec(Optional ctx As ManagerPageContext = Nothing) As NoticeSpec
        Dim effectiveCtx As ManagerPageContext = If(ctx, _ctx)
        Dim air As LiveOnAirState = If(effectiveCtx IsNot Nothing, effectiveCtx.Live.OnAirState, LiveOnAirState.Current)
        Dim commands As New List(Of KitCommand)()
        If effectiveCtx IsNot Nothing Then commands.Add(LivePage.AirToggle(effectiveCtx))
        If OpenPage IsNot Nothing Then
            commands.Add(New KitCommand("chip_open", Localization.T("Открыть страницу трансляции"),
                Function(c)
                    OpenPage("live")
                    Return Task.CompletedTask
                End Function) With {.Glyph = "feature.live-broadcast"})
        End If
        Return New NoticeSpec("live_chip", NoticeKind.Chip,
                              Function() If(ChipShowsTime, air.ChipText(Date.UtcNow), Localization.T("В ЭФИРЕ"))) With {
            .Tone = Tone.Danger,
            .Glyph = "feature.live-broadcast",
            .Timeout = TimeSpan.Zero,
            .PlacementKey = "live_chip",
            .Commands = commands.ToArray()}
    End Function

End Class
