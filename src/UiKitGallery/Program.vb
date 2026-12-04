Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Windows
Imports Sza.UiKit.Shell

''' <summary>The entry point of the kit gallery (FMSWIN-0576 P3): creates the gallery host, hands
''' the kit its application object through KitApp.Ensure, opens the gallery window and pumps the
''' dispatcher until that window closes. The kit's Application is never Run by KitApp, so this Main
''' owns the one dispatcher loop of the process.</summary>
Module Program

    <STAThread>
    Function Main() As Integer
        Dim host As New GalleryHost()
        GalleryCatalog.UseHost(host)
        KitApp.Ensure(host, GalleryCatalog.Create(host))

        Dim window As KitWindow = KitApp.OpenWindow(GalleryCatalog.ShellWindow(), IntPtr.Zero)
        If window Is Nothing Then Return 1
        AddHandler window.Closed, AddressOf OnMainWindowClosed

        Dim app As Application = Application.Current
        app.Run()
        Return 0
    End Function

    Private Sub OnMainWindowClosed(sender As Object, e As EventArgs)
        Dim app As Application = Application.Current
        If app IsNot Nothing Then
            app.Shutdown()
        End If
    End Sub

End Module
