Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Runtime.InteropServices
Imports System.Threading
Imports Accessibility

''' <summary>
''' Presses a viewer toolbar button through MSAA (FMSWIN-0597). The floating chrome rows are drawn surfaces whose items
''' managed UI Automation does not list, while their MSAA objects do: the button is found by its visible name and
''' pressed by its default action - the same product control, no coordinates and no key strokes.
''' </summary>
Friend NotInheritable Class MsaaButton

    Private Const ObjIdClient As UInteger = &HFFFFFFFCUI
    Private Const RolePushButton As Integer = 43
    Private Const StateUnavailable As Integer = &H1
    Private Const StateInvisible As Integer = &H8000
    Private Const MaxDepth As Integer = 4

    <DllImport("oleacc.dll")>
    Private Shared Function AccessibleObjectFromWindow(hwnd As IntPtr, objectId As UInteger, ByRef iid As Guid,
                                                       <MarshalAs(UnmanagedType.Interface)> ByRef accessible As Object) As Integer
    End Function

    <DllImport("oleacc.dll")>
    Private Shared Function AccessibleChildren(container As IAccessible, start As Integer, count As Integer,
                                               <Out> children As Object(), ByRef obtained As Integer) As Integer
    End Function

    ''' <summary>
    ''' True when the window holds exactly one pressable button of that name and the press was sent. The default action
    ''' of a button that opens a modal window does not return until that window closes, so it runs on its own background
    ''' thread and only the finding is waited for.
    ''' </summary>
    Friend Shared Function TryPress(hwnd As IntPtr, name As String) As Boolean
        Dim decided As New ManualResetEventSlim(False)
        Dim pressing As Boolean = False
        Dim worker As New Thread(
            Sub()
                Try
                    Dim found As New List(Of (Owner As IAccessible, Child As Object))()
                    ' The drawn toolbar surface answers MSAA from its own window: the panel window's
                    ' client object lists the surface only as a plain window proxy, so a walk that starts
                    ' at the panel alone never reaches the items (FMSWIN-0486). Each child window of the
                    ' panel is probed first; the panel itself stays the fallback for a window whose items
                    ' hang directly off its own client object.
                    For Each childHwnd As IntPtr In ChildWindowsOf(hwnd)
                        Collect(RootOf(childHwnd), 0, name, found, useDescription:=False)
                    Next
                    If found.Count = 0 Then Collect(RootOf(hwnd), 0, name, found, useDescription:=False)
                    If found.Count = 0 Then
                        For Each childHwnd As IntPtr In ChildWindowsOf(hwnd)
                            Collect(RootOf(childHwnd), 0, name, found, useDescription:=True)
                        Next
                        If found.Count = 0 Then Collect(RootOf(hwnd), 0, name, found, useDescription:=True)
                    End If
                    If found.Count <> 1 Then Return
                    pressing = True
                    decided.Set()
                    found(0).Owner.accDoDefaultAction(found(0).Child)
                Catch ex As Exception
                    ' An unhandled exception on this thread would end the test host; the caller sees the window not open.
                Finally
                    decided.Set()
                End Try
            End Sub) With {.IsBackground = True}
        worker.SetApartmentState(ApartmentState.STA)
        worker.Start()
        Return decided.Wait(ShownCapture.StepTimeoutMs) AndAlso pressing
    End Function

    Private Delegate Function EnumChildProc(hwnd As IntPtr, lParam As IntPtr) As Boolean

    <DllImport("user32.dll")>
    Private Shared Function EnumChildWindows(hwndParent As IntPtr, lpEnumFunc As EnumChildProc, lParam As IntPtr) As Boolean
    End Function

    ''' <summary>The direct child windows of <paramref name="parent"/>, in enumeration order.</summary>
    Private Shared Function ChildWindowsOf(parent As IntPtr) As List(Of IntPtr)
        Dim children As New List(Of IntPtr)()
        EnumChildWindows(parent,
            Function(childHwnd, lParam)
                children.Add(childHwnd)
                Return True
            End Function, IntPtr.Zero)
        Return children
    End Function

    Private Shared Function RootOf(hwnd As IntPtr) As IAccessible
        Dim iid As New Guid("618736E0-3C3D-11CF-810C-00AA00389B71")
        Dim root As Object = Nothing
        If AccessibleObjectFromWindow(hwnd, ObjIdClient, iid, root) <> 0 Then Return Nothing
        Return TryCast(root, IAccessible)
    End Function

    Private Shared Sub Collect(owner As IAccessible, depth As Integer, name As String,
                               found As List(Of (Owner As IAccessible, Child As Object)),
                               Optional useDescription As Boolean = False)
        If owner Is Nothing Then Return
        If depth > MaxDepth Then Return
        Dim count As Integer = owner.accChildCount
        If count <= 0 Then Return
        Dim children(count - 1) As Object
        Dim obtained As Integer = 0
        Dim hr As Integer = AccessibleChildren(owner, 0, count, children, obtained)
        If hr < 0 Then Return
        For i As Integer = 0 To obtained - 1
            ' A child is either an object of its own or a simple element named by an id inside its owner.
            Dim child As IAccessible = TryCast(children(i), IAccessible)
            Dim target As IAccessible = If(child, owner)
            Dim id As Object = If(child Is Nothing, children(i), CObj(0))
            If IsPressableButton(target, id, name, useDescription) Then found.Add((target, id))
            If child IsNot Nothing Then Collect(child, depth + 1, name, found, useDescription)
        Next
    End Sub

    Private Shared Function IsPressableButton(target As IAccessible, id As Object, name As String,
                                              Optional useDescription As Boolean = False) As Boolean
        Try
            Dim candidate As String = If(useDescription, target.accDescription(id), target.accName(id))
            If Not String.Equals(candidate, name, StringComparison.Ordinal) Then Return False
            Dim role As Object = target.accRole(id)
            If Not TypeOf role Is Integer OrElse CInt(role) <> RolePushButton Then Return False
            Dim state As Object = target.accState(id)
            Return TypeOf state Is Integer AndAlso (CInt(state) And (StateUnavailable Or StateInvisible)) = 0
        Catch ex As COMException
            Return False
        End Try
    End Function

End Class
