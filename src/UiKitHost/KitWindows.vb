#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Windows.Forms
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell

Friend NotInheritable Class KitWindows

    Private Shared _catalog As KitCatalog
    Private Shared ReadOnly HookedOwners As New HashSet(Of IntPtr)()

    Private Sub New()
    End Sub

    Friend Shared Sub EnsureApp()
        Dim host As KitHost = KitHost.Current
        If _catalog Is Nothing Then
            _catalog = KitHostProgram.CreateCatalog(host)
        End If
        KitDialogHost.InstallQrProvider()
        KitApp.Ensure(host, _catalog)
    End Sub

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
