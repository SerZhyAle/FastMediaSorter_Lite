Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

''' <summary>
''' Session surface <see cref="ShellActions"/> and <see cref="PortRepairFlow"/> talk to without depending on
''' either WinForms or the WPF kit. The legacy <c>MainWindow</c> implements it until 10-J; <c>KitShellSession</c>
''' adapts <c>IPageSession</c> to it in 10-B.
''' </summary>
Friend Interface IShellSession
    Sub Navigate(pageId As String, rowId As String)
    Sub OpenWindow(windowId As String, pageId As String)
    Sub Notify(text As String, warning As Boolean)
    ReadOnly Property OwnerHandle As IntPtr
End Interface
