#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Drawing

''' <summary>CLI actions handled by FastMediaSorter_LITE.exe in live wallpaper mode.</summary>
Friend Enum WallpaperCliCommand
    None = 0
    RunHost = 1
    Install = 2
    Uninstall = 3
    StopHost = 4
    Settings = 5
End Enum

''' <summary>Desktop parenting strategy for Windows 10/11 23H2 vs Windows 11 24H2+.</summary>
Friend Enum WorkerWParentMode
    DesktopBottom = 0
    ChildWorkerW = 1
    ProgmanSibling = 2
End Enum

''' <summary>Resolved target parent and Z-order anchor for the wallpaper host window.</summary>
Friend Structure WorkerWPlacement
    Public ReadOnly Mode As WorkerWParentMode
    Public ReadOnly ParentHwnd As IntPtr
    Public ReadOnly InsertAfterHwnd As IntPtr

    Public Sub New(mode As WorkerWParentMode, parentHwnd As IntPtr, insertAfterHwnd As IntPtr)
        Me.Mode = mode
        Me.ParentHwnd = parentHwnd
        Me.InsertAfterHwnd = insertAfterHwnd
    End Sub
End Structure

''' <summary>Desired frame-loop behavior derived from WAVE-PARTICLES 0.16 rules 9, 10, and 11.</summary>
Friend Enum WallpaperMotionAction
    Animate = 0
    ShowStillFrame = 1
    HoldLastFrame = 2
    PauseUnseen = 3
End Enum

''' <summary>
''' Pure CLI parsing, autostart formatting, Z-order selection, theme resolution, occlusion
''' geometry, and motion-policy decisions for the Windows live wallpaper host. Kept free of
''' Win32 calls and forms so Lite.Tests can exercise every branch directly.
''' </summary>
Friend NotInheritable Class WallpaperCli

    Private Sub New()
    End Sub

    Friend Const FlagWallpaper As String = "--wallpaper"
    Friend Const FlagInstall As String = "--wallpaper-install"
    Friend Const FlagUninstall As String = "--wallpaper-uninstall"
    Friend Const FlagStop As String = "--wallpaper-stop"
    Friend Const FlagSettings As String = "--wallpaper-settings"

    Friend Const WallpaperMutexName As String = "FastMediaSorterWallpaperMutex"
    Friend Const WallpaperStopEventName As String = "FastMediaSorterWallpaperStopEvent"
    Friend Const WallpaperReloadEventName As String = "FastMediaSorterWallpaperReloadEvent"

    Friend Const RunRegistrySubKeyPath As String = "Software\Microsoft\Windows\CurrentVersion\Run"
    Friend Const RunRegistryValueName As String = "FastMediaSorterWallpaper"

    ''' <summary>Parses wallpaper mode flags from raw process arguments, returning <see cref="WallpaperCliCommand.None"/>
    ''' for normal viewer launches and other CLI modes.</summary>
    Friend Shared Function ParseCommand(args As String()) As WallpaperCliCommand
        If args Is Nothing OrElse args.Length = 0 Then Return WallpaperCliCommand.None
        For Each raw As String In args
            If raw Is Nothing Then Continue For
            Dim token As String = raw.Trim()
            If token.Length = 0 Then Continue For
            If String.Equals(token, FlagWallpaper, StringComparison.OrdinalIgnoreCase) Then Return WallpaperCliCommand.RunHost
            If String.Equals(token, FlagInstall, StringComparison.OrdinalIgnoreCase) Then Return WallpaperCliCommand.Install
            If String.Equals(token, FlagUninstall, StringComparison.OrdinalIgnoreCase) Then Return WallpaperCliCommand.Uninstall
            If String.Equals(token, FlagStop, StringComparison.OrdinalIgnoreCase) Then Return WallpaperCliCommand.StopHost
            If String.Equals(token, FlagSettings, StringComparison.OrdinalIgnoreCase) Then Return WallpaperCliCommand.Settings
        Next
        Return WallpaperCliCommand.None
    End Function

    ''' <summary>Builds the quoted HKCU Run command line for starting the wallpaper host.</summary>
    Friend Shared Function BuildAutostartCommand(exePath As String) As String
        If String.IsNullOrWhiteSpace(exePath) Then Throw New ArgumentException("Executable path must not be empty.", NameOf(exePath))
        Dim clean As String = exePath.Trim().Trim(""""c)
        If clean.Length = 0 Then Throw New ArgumentException("Executable path must not be empty.", NameOf(exePath))
        Return """" & clean & """ " & FlagWallpaper
    End Function

    ''' <summary>Selects how to parent and order the wallpaper window behind SHELLDLL_DefView on
    ''' Windows 10/11 23H2 (top-level sibling WorkerW) and Windows 11 24H2+ (Progman sibling Z-order).</summary>
    Friend Shared Function ChooseWorkerWTarget(progmanHwnd As IntPtr,
                                               defViewHwnd As IntPtr,
                                               defViewParentHwnd As IntPtr,
                                               workerWAfterDefViewHwnd As IntPtr,
                                               childWorkerWUnderProgmanHwnd As IntPtr) As WorkerWPlacement
        If workerWAfterDefViewHwnd <> IntPtr.Zero Then
            ' Windows 10 / Windows 11 23H2: top-level WorkerW sibling placed immediately behind SHELLDLL_DefView's parent.
            Return New WorkerWPlacement(WorkerWParentMode.ChildWorkerW, workerWAfterDefViewHwnd, IntPtr.Zero)
        End If
        If progmanHwnd <> IntPtr.Zero AndAlso defViewHwnd <> IntPtr.Zero AndAlso defViewParentHwnd = progmanHwnd Then
            ' Windows 11 24H2+: raised Progman owns SHELLDLL_DefView directly; insert our layered child right behind it.
            Return New WorkerWPlacement(WorkerWParentMode.ProgmanSibling, progmanHwnd, defViewHwnd)
        End If
        If childWorkerWUnderProgmanHwnd <> IntPtr.Zero Then
            Return New WorkerWPlacement(WorkerWParentMode.ChildWorkerW, childWorkerWUnderProgmanHwnd, IntPtr.Zero)
        End If
        If progmanHwnd <> IntPtr.Zero Then
            Return New WorkerWPlacement(WorkerWParentMode.ProgmanSibling, progmanHwnd, New IntPtr(1))
        End If
        Return New WorkerWPlacement(WorkerWParentMode.DesktopBottom, IntPtr.Zero, New IntPtr(1))
    End Function

    ''' <summary>Resolves whether the wallpaper should use WAVE-PARTICLES light lightness values (rule 7).</summary>
    Friend Shared Function ResolveIsLightTheme(mode As WallpaperThemeMode,
                                               systemUsesLightTheme As Boolean,
                                               highContrast As Boolean) As Boolean
        Select Case mode
            Case WallpaperThemeMode.Light : Return True
            Case WallpaperThemeMode.Dark : Return False
            Case Else : Return If(highContrast, False, systemUsesLightTheme)
        End Select
    End Function

    ''' <summary>Applies WAVE-PARTICLES 0.16 rules 9, 10, and 11 (decorative intent) plus user pause.</summary>
    Friend Shared Function EvaluateHostMotion(userPaused As Boolean,
                                              sessionLocked As Boolean,
                                              isVisible As Boolean,
                                              isCloaked As Boolean,
                                              isOccluded As Boolean,
                                              energySaverActive As Boolean,
                                              systemAnimationsEnabled As Boolean,
                                              framesDrawn As Double) As WallpaperMotionAction
        ' Rule 10: nobody can see it (locked, hidden, cloaked, or covered by a fullscreen foreground window).
        If sessionLocked OrElse Not isVisible OrElse isCloaked OrElse isOccluded Then
            Return WallpaperMotionAction.PauseUnseen
        End If
        ' Rule 9 (0.14): system "Animation effects" off means a settled still frame, never empty.
        If Not systemAnimationsEnabled Then
            Return WallpaperMotionAction.ShowStillFrame
        End If
        ' Rule 11 (decorative): freeze on Energy Saver regardless of AC/battery.
        If energySaverActive Then
            Return If(framesDrawn <= 0.0R, WallpaperMotionAction.ShowStillFrame, WallpaperMotionAction.HoldLastFrame)
        End If
        If userPaused Then
            Return If(framesDrawn <= 0.0R, WallpaperMotionAction.ShowStillFrame, WallpaperMotionAction.HoldLastFrame)
        End If
        Return WallpaperMotionAction.Animate
    End Function

    ''' <summary>Checks whether a foreground window class belongs to the desktop/shell rather than an occluding app.</summary>
    Friend Shared Function IsShellWindowClass(className As String) As Boolean
        If String.IsNullOrEmpty(className) Then Return True
        Select Case className
            Case "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "DV2ControlHost", "NotifyIconOverflowWindow"
                Return True
            Case Else
                Return False
        End Select
    End Function

    ''' <summary>Best-effort occlusion check allowing Windows' invisible 8 px maximized resize border.</summary>
    Friend Shared Function IsRectCoveringBounds(windowRect As Rectangle, targetBounds As Rectangle, Optional borderTolerancePx As Integer = 8) As Boolean
        If targetBounds.Width <= 0 OrElse targetBounds.Height <= 0 Then Return False
        If windowRect.Width <= 0 OrElse windowRect.Height <= 0 Then Return False
        Return windowRect.Left <= targetBounds.Left + borderTolerancePx AndAlso
               windowRect.Top <= targetBounds.Top + borderTolerancePx AndAlso
               windowRect.Right >= targetBounds.Right - borderTolerancePx AndAlso
               windowRect.Bottom >= targetBounds.Bottom - borderTolerancePx
    End Function

End Class
#End If
