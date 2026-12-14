Imports System.IO
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Interop
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model

Namespace Shell

    ''' <summary>The program's icon in the notification area: a picture, a tooltip, the kit's menu, a balloon
    ''' notification, click and double-click. It needs no Windows Forms.
    ''' Call KitApp.Ensure first; make, use and dispose it on that UI thread, which must pump messages.
    ''' The icon is hidden until Visible is set, and it comes back by itself when Explorer starts again.
    ''' Dispose it before the program ends.</summary>
    ''' <example><code>
    ''' Dim tray As New KitTrayIcon() With {.ToolTip = "My program", .DefaultCommandId = "open"}
    ''' tray.Commands = Function() New KitCommand() {openCommand, exitCommand}
    ''' AddHandler tray.Click, Sub(sender, e) ShowMainWindow()
    ''' tray.Visible = True
    ''' </code></example>
    Public NotInheritable Class KitTrayIcon
        Implements IDisposable

        ''' <summary>The title of the hidden window the shell talks to; it is never shown.</summary>
        Friend Const WindowName As String = "Sza.UiKit tray icon"

        Private Const WsPopup As Integer = &H80000000
        Private Const WsExToolWindow As Integer = &H80

        Private ReadOnly _host As IKitHost
        Private ReadOnly _window As HwndSource
        Private ReadOnly _handle As IntPtr
        ' One runner for the life of the icon: a command that is still running is not started a second time
        ' from the next opening of the menu.
        Private ReadOnly _runner As CommandRunner
        Private ReadOnly _input As New TrayInput()
        Private ReadOnly _newTaskbarMessage As Integer
        Private _icon As IntPtr
        Private _toolTip As String = ""
        Private _visible As Boolean
        Private _menu As ContextMenu
        Private _disposed As Boolean

        ''' <summary>The user clicked the icon, or chose it with the keyboard. A double-click raises this for
        ''' its first half and then DoubleClick.</summary>
        Public Event Click As EventHandler

        Public Event DoubleClick As EventHandler

        ''' <summary>The user clicked the notification that ShowBalloon showed.</summary>
        Public Event BalloonClick As EventHandler

        Public Sub New()
            _host = KitApp.Host
            If _host Is Nothing Then Throw New InvalidOperationException("KitApp.Ensure must be called before a KitTrayIcon is made.")
            Application.Current.Dispatcher.VerifyAccess()
            _runner = KitMenus.StandaloneRunner(_host)

            ' A top-level window, not a message-only one: only that hears that a new taskbar was made.
            Dim parameters As New HwndSourceParameters(WindowName) With {
                .Width = 0,
                .Height = 0,
                .WindowStyle = WsPopup,
                .ExtendedWindowStyle = WsExToolWindow
            }
            _window = New HwndSource(parameters)
            _window.AddHook(AddressOf WindowMessage)
            _handle = _window.Handle
            _newTaskbarMessage = ShellNative.ListenForNewTaskbar(_handle)
            _icon = ShellNative.ProgramIcon()
            AddHandler _window.Dispatcher.ShutdownStarted, AddressOf OnShutdown
            AddHandler AppDomain.CurrentDomain.ProcessExit, AddressOf OnProcessExit
        End Sub

        ''' <summary>The commands of the menu, asked at every opening, so the menu can differ each time. A
        ''' command whose Visible answers False is left out. Nothing, or no command to show, means no menu. A
        ''' command that has Confirm asks in a kit dialog first.</summary>
        Public Property Commands As Func(Of IReadOnlyList(Of KitCommand))

        ''' <summary>The command the menu draws in bold: the one a click on the icon stands for.</summary>
        Public Property DefaultCommandId As String

        ''' <summary>The text shown when the pointer rests on the icon. Cut to 127 characters.</summary>
        Public Property ToolTip As String
            Get
                Return _toolTip
            End Get
            Set(value As String)
                Verify()
                _toolTip = TrayRules.Fit(value, TrayRules.ToolTipLimit)
                If _visible Then ShellNative.ModifyTrayIcon(_handle, _icon, _toolTip)
            End Set
        End Property

        Public Property Visible As Boolean
            Get
                Return _visible
            End Get
            Set(value As Boolean)
                Verify()
                If value = _visible Then Return
                _visible = value
                If value Then
                    ' Fails while there is no taskbar yet; the new-taskbar message adds the icon then.
                    ShellNative.AddTrayIcon(_handle, _icon, _toolTip)
                Else
                    CloseMenu()
                    ShellNative.DeleteTrayIcon(_handle)
                End If
            End Set
        End Property

        ''' <summary>Sets the picture from the bytes of an .ico file, taking the size the notification area
        ''' draws. Until this is called the icon shows the program's own.</summary>
        ''' <exception cref="ArgumentException">The stream holds no .ico file Windows can read.</exception>
        Public Sub SetIcon(ico As Stream)
            Verify()
            If ico Is Nothing Then Throw New ArgumentNullException(NameOf(ico))
            Dim bytes As Byte()
            Using copy As New MemoryStream()
                ico.CopyTo(copy)
                bytes = copy.ToArray()
            End Using

            Dim side As Integer = ShellNative.SmallIconSide()
            Dim offset As Integer
            Dim length As Integer
            Dim made As IntPtr = IntPtr.Zero
            If TrayRules.FindIconFrame(bytes, side, offset, length) Then
                made = ShellNative.CreateIcon(bytes, offset, length, side)
            End If
            If made = IntPtr.Zero Then Throw New ArgumentException("Not an .ico file that Windows can read.", NameOf(ico))

            Dim previous As IntPtr = _icon
            _icon = made
            If _visible Then ShellNative.ModifyTrayIcon(_handle, _icon, _toolTip)
            ShellNative.DestroyIconHandle(previous)
        End Sub

        ''' <summary>Shows a notification from the icon. The title is cut to 63 characters, the text to 255.
        ''' False when the icon is hidden, the text is empty or Windows refuses; Windows may still keep an
        ''' accepted notification to itself (do-not-disturb).</summary>
        Public Function ShowBalloon(title As String, text As String, Optional tone As Tone = Tone.Info) As Boolean
            Verify()
            If Not _visible OrElse String.IsNullOrEmpty(text) Then Return False
            Dim picture As ShellNative.BalloonPicture
            Select Case tone
                Case Model.Tone.Warning
                    picture = ShellNative.BalloonPicture.Warning
                Case Model.Tone.Danger
                    picture = ShellNative.BalloonPicture.Failure
                Case Model.Tone.Neutral
                    picture = ShellNative.BalloonPicture.None
                Case Else
                    picture = ShellNative.BalloonPicture.Information
            End Select
            Return ShellNative.ShowTrayBalloon(_handle, TrayRules.Fit(title, TrayRules.BalloonTitleLimit),
                                               TrayRules.Fit(text, TrayRules.BalloonTextLimit), picture)
        End Function

        ''' <summary>Opens the menu at the mouse pointer: what a right click and the menu key do.</summary>
        Public Sub OpenMenu()
            Verify()
            CloseMenu()
            Dim wanted As IReadOnlyList(Of KitCommand) = Commands?.Invoke()
            If wanted Is Nothing OrElse wanted.Count = 0 Then Return
            Dim menu As ContextMenu = KitMenus.CreateWith(wanted, Nothing, DefaultCommandId, _runner, _host)
            If menu.Items.Count = 0 Then Return

            menu.Placement = PlacementMode.MousePoint
            AddHandler menu.Opened, Sub(sender, args) menu.Focus()
            _menu = menu
            ' Without this a menu of a program that is not in front stays open when the user clicks elsewhere,
            ' and gets no keys. The menu's own popup window is left alone: bringing it forward closes the menu.
            ShellNative.BringToForeground(_handle)
            menu.IsOpen = True
        End Sub

        ''' <summary>The menu that is open or was open last; Nothing before the first opening.</summary>
        Friend ReadOnly Property Menu As ContextMenu
            Get
                Return _menu
            End Get
        End Property

        Public Sub Dispose() Implements IDisposable.Dispose
            If _disposed Then Return
            _window.Dispatcher.VerifyAccess()
            Visible = False
            _disposed = True
            RemoveHandler _window.Dispatcher.ShutdownStarted, AddressOf OnShutdown
            RemoveHandler AppDomain.CurrentDomain.ProcessExit, AddressOf OnProcessExit
            _window.RemoveHook(AddressOf WindowMessage)
            _window.Dispose()
            ShellNative.DestroyIconHandle(_icon)
            _icon = IntPtr.Zero
        End Sub

        Private Sub Verify()
            If _disposed Then Throw New ObjectDisposedException(NameOf(KitTrayIcon))
            _window.Dispatcher.VerifyAccess()
        End Sub

        Private Sub CloseMenu()
            If _menu IsNot Nothing Then _menu.IsOpen = False
        End Sub

        Private Function WindowMessage(hwnd As IntPtr, message As Integer, wParam As IntPtr, lParam As IntPtr,
                                       ByRef handled As Boolean) As IntPtr
            If message = ShellNative.TrayCallbackMessage Then
                handled = True
                Dim signal As TraySignal = _input.Read(CInt(lParam.ToInt64() And &HFFFFL), Environment.TickCount64)
                ' The shell is waiting for this call to return: the program's handler runs after it.
                If signal <> TraySignal.None Then _window.Dispatcher.BeginInvoke(New Action(Sub() Deliver(signal)))
            ElseIf message = _newTaskbarMessage AndAlso message <> 0 AndAlso _visible Then
                ShellNative.DeleteTrayIcon(hwnd)
                ShellNative.AddTrayIcon(hwnd, _icon, _toolTip)
            End If
            Return IntPtr.Zero
        End Function

        Private Sub Deliver(signal As TraySignal)
            If _disposed OrElse Not _visible Then Return
            Select Case signal
                Case TraySignal.Click
                    RaiseEvent Click(Me, EventArgs.Empty)
                Case TraySignal.DoubleClick
                    RaiseEvent DoubleClick(Me, EventArgs.Empty)
                Case TraySignal.BalloonClick
                    RaiseEvent BalloonClick(Me, EventArgs.Empty)
                Case TraySignal.Menu
                    OpenMenu()
            End Select
        End Sub

        Private Sub OnShutdown(sender As Object, e As EventArgs)
            Dispose()
        End Sub

        ''' <summary>A program that ends without Dispose would leave a dead icon until the pointer crosses it.
        ''' This runs on another thread, so it does the one thing that is safe there.</summary>
        Private Sub OnProcessExit(sender As Object, e As EventArgs)
            If _visible Then ShellNative.DeleteTrayIcon(_handle)
        End Sub

    End Class

End Namespace
