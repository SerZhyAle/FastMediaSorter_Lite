Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>IShellSession (Core, 10-A2) over the kit's IPageSession, so ShellActions holds no kit type. A window, or
''' a page of share-main, that the new windows do not declare yet opens in the old window: the kit would ignore the
''' request (ticket FMSWIN-0466).</summary>
Friend NotInheritable Class KitShellSession
    Implements IShellSession

    ''' <summary>The tray's opener of the old windows, by (window id, page id); Nothing without a tray.</summary>
    Friend Shared Property OpenOldWindow As Action(Of String, String)

    ''' <summary>The tray's opener of W3 «Сервер обмена» (by page id); ensures delegates and context seed before opening.</summary>
    Friend Shared Property OpenServerWindow As Action(Of String)

    Private ReadOnly _session As IPageSession
    Private ReadOnly _hasPage As Func(Of String, Boolean)
    Private ReadOnly _openOld As Action(Of String, String)
    Private ReadOnly _addFolder As Func(Of IPageSession, Task)

    Friend Sub New(session As IPageSession)
        Me.New(session, Function(pageId) ManagerUiCatalog.HasShareMainPage(ManagerPageContext.ForPageLookup, pageId), OpenOldWindow,
               Function(kit) ManagerPageContext.Current.OpenAddResourceAsync(kit))
    End Sub

    ''' <param name="hasPage">Whether share-main declares a page.</param>
    ''' <param name="openOld">The opener of the old windows; Nothing leaves every request to the kit.</param>
    ''' <param name="addFolder">Opens the add editor over the window; Nothing only shows the folders page.</param>
    Friend Sub New(session As IPageSession, hasPage As Func(Of String, Boolean), openOld As Action(Of String, String),
                   Optional addFolder As Func(Of IPageSession, Task) = Nothing)
        _session = session
        _hasPage = hasPage
        _openOld = openOld
        _addFolder = addFolder
    End Sub

    Public Sub Navigate(pageId As String, rowId As String) Implements IShellSession.Navigate
        If _openOld IsNot Nothing AndAlso Not _hasPage(pageId) Then
            _openOld.Invoke("share-main", pageId)
        ElseIf pageId = "folders" AndAlso rowId = "add-folder" Then
            ' Not a row of the page: the caller asks for the add editor itself.
            _session?.Navigate(pageId, Nothing)
            OpenAddFolder()
        Else
            _session?.Navigate(pageId, rowId)
        End If
    End Sub

    Private Async Sub OpenAddFolder()
        If _session Is Nothing OrElse _addFolder Is Nothing Then Return
        Try
            Await _addFolder.Invoke(_session)
        Catch ex As Exception
            AppFileLogger.LogException("Companion add folder step", ex)
        End Try
    End Sub

    Public Sub OpenWindow(windowId As String, pageId As String) Implements IShellSession.OpenWindow
        If String.Equals(windowId, ServerWindowSpec.WindowId, StringComparison.Ordinal) Then
            If OpenServerWindow IsNot Nothing Then
                If String.Equals(pageId, "setup", StringComparison.Ordinal) Then
                    Dim r As ExchangeWizardResult = ServerSetupDialogs.Current.ShowSetup(OwnerHandle, Nothing, Nothing, False, True)
                    If r IsNot Nothing Then r.Wipe()
                    Return
                End If
                OpenServerWindow.Invoke(pageId)
                Return
            End If
        End If
        If _openOld IsNot Nothing AndAlso Not ManagerUiCatalog.HasWindow(windowId) Then
            _openOld.Invoke(windowId, pageId)
        Else
            _session?.OpenWindow(windowId, pageId)
        End If
    End Sub

    Public Sub Notify(text As String, warning As Boolean) Implements IShellSession.Notify
        _session?.Notify(text, If(warning, Tone.Warning, Tone.Neutral))
    End Sub

    Public ReadOnly Property OwnerHandle As IntPtr Implements IShellSession.OwnerHandle
        Get
            Return If(_session IsNot Nothing, _session.OwnerHandle, IntPtr.Zero)
        End Get
    End Property

End Class
