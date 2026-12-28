#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Windows.Forms
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell

Friend NotInheritable Class KitWindows

    Private Shared _catalog As KitCatalog
    Private Shared ReadOnly HookedOwners As New HashSet(Of IntPtr)()
    Private Shared ReadOnly DispatcherHookGate As New Object()
    Private Shared _hookedWpfApp As System.Windows.Application
    Private Shared _dispatcherHookAttachCount As Integer
    <ThreadStatic>
    Private Shared _handlingDispatcherException As Boolean

    Private Sub New()
    End Sub

    Friend Shared ReadOnly Property DispatcherHookAttachCount As Integer
        Get
            SyncLock DispatcherHookGate
                Return _dispatcherHookAttachCount
            End SyncLock
        End Get
    End Property

    Friend Shared Sub EnsureApp()
        Dim host As KitHost = KitHost.Current
        If _catalog Is Nothing Then
            _catalog = KitHostProgram.CreateCatalog(host)
        End If
        KitDialogHost.InstallQrProvider()
        KitApp.Ensure(host, _catalog)
        EnsureDispatcherExceptionHook(System.Windows.Application.Current)
    End Sub

    ''' <summary>Subscribes once to WPF Application.DispatcherUnhandledException for <paramref name="app"/>
    ''' so unhandled exceptions on WPF window and modal dialog frames reach current.log / companion.log
    ''' without double-subscribing across repeated EnsureApp calls.</summary>
    Friend Shared Function EnsureDispatcherExceptionHook(app As System.Windows.Application) As Boolean
        If app Is Nothing Then Return False
        SyncLock DispatcherHookGate
            If Object.ReferenceEquals(_hookedWpfApp, app) Then Return False
            If _hookedWpfApp IsNot Nothing Then
                Try
                    RemoveHandler _hookedWpfApp.DispatcherUnhandledException, AddressOf OnWpfDispatcherUnhandledException
                Catch
                End Try
            End If
            AddHandler app.DispatcherUnhandledException, AddressOf OnWpfDispatcherUnhandledException
            _hookedWpfApp = app
            _dispatcherHookAttachCount += 1
            Return True
        End SyncLock
    End Function

    ''' <summary>Tests only: detaches the WPF dispatcher hook so tests leave no leaked handler.</summary>
    Friend Shared Sub DetachDispatcherExceptionHookForTesting()
        SyncLock DispatcherHookGate
            If _hookedWpfApp Is Nothing Then Return
            Try
                RemoveHandler _hookedWpfApp.DispatcherUnhandledException, AddressOf OnWpfDispatcherUnhandledException
            Catch
            End Try
            _hookedWpfApp = Nothing
        End SyncLock
    End Sub

    ''' <summary>Fatal or corrupted-state exceptions must not be swallowed after logging.</summary>
    Friend Shared Function IsFatalDispatcherException(ex As Exception) As Boolean
        Dim current As Exception = ex
        Dim depth As Integer = 0
        While current IsNot Nothing AndAlso depth < 16
            If TypeOf current Is OutOfMemoryException OrElse
               TypeOf current Is StackOverflowException OrElse
               TypeOf current Is AccessViolationException OrElse
               TypeOf current Is AppDomainUnloadedException OrElse
               TypeOf current Is BadImageFormatException OrElse
               TypeOf current Is CannotUnloadAppDomainException OrElse
               TypeOf current Is InvalidProgramException OrElse
               TypeOf current Is System.Threading.ThreadAbortException Then
                Return True
            End If
            current = current.InnerException
            depth += 1
        End While
        Return False
    End Function

    Private Shared Sub OnWpfDispatcherUnhandledException(sender As Object, e As System.Windows.Threading.DispatcherUnhandledExceptionEventArgs)
        If e Is Nothing Then Return
        If HandleDispatcherException(e.Exception) Then
            e.Handled = True
        End If
    End Sub

    ''' <summary>Logs an unhandled WPF dispatcher exception via AppFileLogger (which redacts and flushes
    ''' synchronously). Non-fatal faults stay recoverable (returns True -> e.Handled = True, matching WinForms
    ''' Application.ThreadException); fatal/corrupted-state or re-entrant faults return False so the process
    ''' terminates cleanly after flushing the log.</summary>
    Friend Shared Function HandleDispatcherException(ex As Exception,
                                                     Optional logException As Action(Of String, Exception) = Nothing,
                                                     Optional reportFault As Action(Of Exception) = Nothing) As Boolean
        Dim fatal As Boolean = IsFatalDispatcherException(ex)
        Dim reentrant As Boolean = _handlingDispatcherException
        Dim context As String = If(fatal,
                                   "Fatal WPF dispatcher exception",
                                   If(reentrant, "Re-entrant WPF dispatcher exception", "WPF dispatcher exception"))
        Try
            If logException IsNot Nothing Then
                logException(context, ex)
            ElseIf ex IsNot Nothing Then
                AppFileLogger.LogException(context, ex)
            Else
                AppFileLogger.WriteLine(context)
            End If
        Catch
            ' Logging must never add a second failure on the dispatcher thread.
        End Try

        If fatal OrElse reentrant Then Return False

        _handlingDispatcherException = True
        Try
            Dim reporter As Action(Of Exception) = If(reportFault, AddressOf KitHostProgram.ReportDispatcherFault)
            If reporter IsNot Nothing Then
                Try
                    reporter(ex)
                Catch reportEx As Exception
                    Try
                        If logException IsNot Nothing Then
                            logException("WPF dispatcher fault reporter", reportEx)
                        Else
                            AppFileLogger.LogException("WPF dispatcher fault reporter", reportEx)
                        End If
                    Catch
                    End Try
                End Try
            End If
        Finally
            _handlingDispatcherException = False
        End Try

        Return True
    End Function

    ''' <summary>Opens the modeless window, or activates the open one with the same spec.Id.</summary>
    Friend Shared Function Open(owner As IWin32Window, spec As WindowSpec,
                                Optional pageId As String = Nothing,
                                Optional rowId As String = Nothing) As KitWindow
        If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
        EnsureApp()
        Dim ownerHwnd As IntPtr = If(owner IsNot Nothing, owner.Handle, IntPtr.Zero)
        HookOwner(owner)
        If spec.Modal Then
            KitApp.OpenModal(spec, ownerHwnd)
            Return Nothing
        End If
        Return KitApp.OpenWindow(spec, ownerHwnd, pageId, rowId)
    End Function

    Friend Shared Function Find(windowId As String) As KitWindow
        If String.IsNullOrEmpty(windowId) Then Return Nothing
        For Each w As KitWindow In KitApp.OpenWindows
            If w.Spec IsNot Nothing AndAlso String.Equals(w.Spec.Id, windowId, StringComparison.Ordinal) Then
                Return w
            End If
        Next
        Return Nothing
    End Function

    Friend Shared Function OpenModal(owner As IWin32Window, spec As WindowSpec) As Object
        If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
        EnsureApp()
        Dim ownerHwnd As IntPtr = If(owner IsNot Nothing, owner.Handle, IntPtr.Zero)
        Return KitApp.OpenModal(spec, ownerHwnd)
    End Function

    ''' <summary>Mirrors an owner form's TopMost z-order band onto every open kit window it owns.</summary>
    Friend Shared Sub SyncTopMost(owner As IWin32Window, topMost As Boolean)
        If owner Is Nothing Then Return
        Dim ownerHwnd As IntPtr = owner.Handle
        If ownerHwnd = IntPtr.Zero Then Return
        KitApp.SyncTopMost(ownerHwnd, topMost)
    End Sub

    Private Shared Sub HookOwner(owner As IWin32Window)
        If owner Is Nothing Then Return
        Dim hwnd As IntPtr = owner.Handle
        If hwnd = IntPtr.Zero Then Return
        Dim form As Form = TryCast(Control.FromHandle(hwnd), Form)
        If form Is Nothing Then Return
        If HookedOwners.Add(hwnd) Then
            AddHandler form.FormClosing, AddressOf OnOwnerClosing
            AddHandler form.FormClosed, Sub(s, e) HookedOwners.Remove(hwnd)
        End If
    End Sub

    Private Shared Sub OnOwnerClosing(sender As Object, e As FormClosingEventArgs)
        If e.Cancel Then Return
        Dim form As Form = TryCast(sender, Form)
        If form Is Nothing Then Return
        If Not KitApp.CloseOwnedBy(form.Handle) Then
            e.Cancel = True
            AppFileLogger.WriteLine("Kit windows: an owned window refused to close; the owner stays open")
        End If
    End Sub

End Class
#End If
