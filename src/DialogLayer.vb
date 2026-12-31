#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Drawing
Imports System.Windows.Forms

''' <summary>
''' The one way a window the viewer owns is opened (ticket 124, UX-201). Windows keeps an owned window above
''' its owner only inside one z-order band, and "Поверх всех окон" moves the viewer into the topmost band while
''' a window created afterwards is born in the normal one - so a bare ShowDialog(Me) leaves the container
''' password window, the resource windows, "О файле" and the rest BEHIND the pinned viewer, where a modal window
''' looks exactly like a hung program. The rule used to be re-learnt per window (editor, ToVideo, the thumbnail
''' panel); it lives here now, and <c>DialogLayerTests</c> reads the source and fails on a bare modal show.
'''
''' What a window gets on the way in is <see cref="Prepare"/>: the viewer's band, the viewer as its owner and its
''' monitor (CenterParent), the interface language's reading direction when the window did not choose one, and
''' the application theme before its first paint. The preparation names Main_Form and the theme service, which
''' the unit-test assembly does not link; so it is installed as a hook by the viewer
''' (<c>ViewerDialogPrep.Install</c>, DialogLayer.Viewer.vb) and, absent it, a window is simply shown with its
''' owner - which is exactly what the tests that open a dialog without a viewer need.
''' Whole-file modern: the net48 fallback has none of it.
''' </summary>
Friend NotInheritable Class DialogLayer

    Private Sub New()
    End Sub

    ''' <summary>What the viewer does to a window before it is shown. Installed once, at the viewer's start.</summary>
    Friend Shared Property Preparation As Action(Of Form, IWin32Window)

    ''' <summary>Handle-based twin of <see cref="Preparation"/> for non-WinForms windows (WPF kit).</summary>
    Friend Shared Property HandlePreparation As Action(Of IntPtr, IntPtr)

    ''' <summary>The viewer window that has to stay in front of modal windows, found from an owner; Nothing in the
    ''' test assembly and before the viewer exists. Installed with <see cref="Preparation"/>.</summary>
    Friend Shared Property ViewerLocator As Func(Of IWin32Window, IWin32Window)

    ''' <summary>Joins a window to the viewer's band and look, right before it is shown.</summary>
    Friend Shared Sub Prepare(window As Form, owner As IWin32Window)
        If window Is Nothing OrElse window.IsDisposed Then Return
        Dim hook As Action(Of Form, IWin32Window) = Preparation
        If hook Is Nothing Then Return
        Try
            hook(window, owner)
        Catch ex As Exception
            ' Decoration and placement: a window that cannot be prepared is still shown.
            AppFileLogger.LogException("DialogLayer prepare", ex)
        End Try
    End Sub

    Friend Shared Sub PrepareHandle(window As IntPtr, owner As IntPtr)
        If window = IntPtr.Zero Then Return
        Dim hook As Action(Of IntPtr, IntPtr) = HandlePreparation
        If hook Is Nothing Then Return
        Try
            hook(window, owner)
        Catch ex As Exception
            AppFileLogger.LogException("DialogLayer prepare", ex)
        End Try
    End Sub

    Private Shared Function OwnerOrViewer(owner As IWin32Window) As IWin32Window
        If owner IsNot Nothing Then Return owner
        Dim locate As Func(Of IWin32Window, IWin32Window) = ViewerLocator
        Return If(locate Is Nothing, Nothing, locate(Nothing))
    End Function

    ''' <summary>Shows a modal window through the viewer's layer.</summary>
    Friend Shared Function ShowViewerDialog(dialog As Form, owner As IWin32Window) As DialogResult
        ' The person's action starts here (0 unless FMS_UI_TIMING=1); the window is timed to its first complete
        ' frame - WINDOWS-UI section 9 (amended 0.2). This one entry is why every secondary window is measured.
        Dim started As Long = UiTiming.Begin()
        Dim parent As IWin32Window = OwnerOrViewer(owner)
        Prepare(dialog, parent)
        UiTiming.WatchWindow(dialog, started)
        If parent Is Nothing Then Return dialog.ShowDialog()
        Return dialog.ShowDialog(parent)
    End Function

    ''' <summary>Shows a modeless window through the viewer's layer (the file details).</summary>
    Friend Shared Sub ShowViewerWindow(window As Form, owner As IWin32Window)
        Dim started As Long = UiTiming.Begin()
        Dim parent As IWin32Window = OwnerOrViewer(owner)
        Prepare(window, parent)
        UiTiming.WatchWindow(window, started)
        If parent Is Nothing Then window.Show() Else window.Show(parent)
    End Sub

End Class

''' <summary>The viewer's questions: named buttons and validated text, in the application theme, in the
''' viewer's band, in the interface language's reading direction (ticket 124 section 3.2).</summary>
Friend NotInheritable Class AskDialogs

    Private Sub New()
    End Sub

    ''' <summary>Set by the program at start (AskKitSeam.Install), or swapped by tests as a seam.
    ''' Delegates, so that a project that links this file without the kit adapter still compiles.</summary>
    Friend Shared Property KitChoose As Func(Of IWin32Window, AskSpec, Integer)
    Friend Shared Property KitPrompt As Func(Of IWin32Window, PromptSpec, String)

    ''' <summary>Asks a question with named buttons through the installed kit seam and returns the answer index.</summary>
    Friend Shared Function Choose(owner As IWin32Window, spec As AskSpec) As Integer
        If KitChoose Is Nothing Then
            Throw New InvalidOperationException("AskDialogs.KitChoose seam is not installed.")
        End If
        Return KitChoose.Invoke(owner, spec)
    End Function

    ''' <summary>Asks for one line of text through the installed kit seam; returns typed text or Nothing when cancelled.</summary>
    Friend Shared Function Prompt(owner As IWin32Window, spec As PromptSpec) As String
        If KitPrompt Is Nothing Then
            Throw New InvalidOperationException("AskDialogs.KitPrompt seam is not installed.")
        End If
        Return KitPrompt.Invoke(owner, spec)
    End Function

    ''' <summary>The replacement for a bare "OK" system box: one button, Escape and Enter both close it. Only for
    ''' a notice the user has to acknowledge; news that needs no answer goes to the status line instead.</summary>
    Friend Shared Sub Tell(owner As IWin32Window, title As String, message As String, icon As AskIcon)
        Dim spec As New AskSpec(title, message, icon,
                                New System.Collections.Generic.List(Of AskButton) From {New AskButton(Localization.T("Закрыть"))},
                                defaultIndex:=0, cancelIndex:=-1)
        Choose(owner, spec)
    End Sub

End Class

''' <summary>Owns the four empty-state inline action buttons on the media surface (FMSWIN-1484). Each button is
''' stored in its slot BEFORE it is added to <c>surface.Controls</c>, because <c>ControlAdded</c> listeners
''' recognise these buttons by reference and otherwise restart the layout recursively (FMSWIN-1460 regression).</summary>
Friend NotInheritable Class EmptyStateActionButtons

    Friend Property DocsButton As Button
    Friend Property ArchiveButton As Button
    Friend Property FolderButton As Button
    Friend Property ComputerButton As Button
    Friend Property RemoteUpButton As Button
    Friend Property RemoteIncludeSubfoldersButton As Button
    Friend Property RemoteSubfoldersPanel As FlowLayoutPanel
    Friend Property RemoteCancelButton As Button
    Friend Property ShortcutsLink As LinkLabel

    ''' <summary>True when <paramref name="child"/> is one of the registered empty-state action buttons.</summary>
    Friend Function Contains(child As Control) As Boolean
        If child Is Nothing Then Return False
        Return child Is DocsButton OrElse child Is ArchiveButton OrElse
               child Is FolderButton OrElse child Is ComputerButton OrElse
               child Is RemoteUpButton OrElse child Is RemoteIncludeSubfoldersButton OrElse
               child Is RemoteSubfoldersPanel OrElse child Is RemoteCancelButton OrElse
               child Is ShortcutsLink OrElse
               (RemoteSubfoldersPanel IsNot Nothing AndAlso child.Parent Is RemoteSubfoldersPanel)
    End Function

    ''' <summary>Number of action buttons currently created and held by this instance.</summary>
    Friend Function CreatedCount() As Integer
        Dim count As Integer = 0
        If DocsButton IsNot Nothing Then count += 1
        If ArchiveButton IsNot Nothing Then count += 1
        If FolderButton IsNot Nothing Then count += 1
        If ComputerButton IsNot Nothing Then count += 1
        If RemoteUpButton IsNot Nothing Then count += 1
        If RemoteIncludeSubfoldersButton IsNot Nothing Then count += 1
        If RemoteSubfoldersPanel IsNot Nothing Then count += 1
        If RemoteCancelButton IsNot Nothing Then count += 1
        If ShortcutsLink IsNot Nothing Then count += 1
        Return count
    End Function

    ''' <summary>Creates any requested missing button, stores it in its slot first, then adds it to
    ''' <paramref name="surface"/> so re-entrant <c>ControlAdded</c> handlers see it immediately.</summary>
    Friend Sub Ensure(surface As Control,
                      wantDocs As Boolean, buildDocs As Func(Of Button),
                      wantArchive As Boolean, buildArchive As Func(Of Button),
                      wantFolder As Boolean, buildFolder As Func(Of Button),
                      wantComputer As Boolean, buildComputer As Func(Of Button))
        If surface Is Nothing Then Return
        If wantDocs AndAlso DocsButton Is Nothing Then
            DocsButton = buildDocs()
            surface.Controls.Add(DocsButton)
        End If
        If wantArchive AndAlso ArchiveButton Is Nothing Then
            ArchiveButton = buildArchive()
            surface.Controls.Add(ArchiveButton)
        End If
        If wantFolder AndAlso FolderButton Is Nothing Then
            FolderButton = buildFolder()
            surface.Controls.Add(FolderButton)
        End If
        If wantComputer AndAlso ComputerButton Is Nothing Then
            ComputerButton = buildComputer()
            surface.Controls.Add(ComputerButton)
        End If
    End Sub

    ''' <summary>Creates any requested remote-folder action control, stores it in its slot BEFORE
    ''' calling <c>surface.Controls.Add</c> so re-entrant <c>ControlAdded</c> handlers recognize it.</summary>
    Friend Sub EnsureRemote(surface As Control,
                            wantUp As Boolean, buildUp As Func(Of Button),
                            wantIncludeSubfolders As Boolean, buildIncludeSubfolders As Func(Of Button),
                            wantSubfoldersPanel As Boolean, buildSubfoldersPanel As Func(Of FlowLayoutPanel))
        If surface Is Nothing Then Return
        If wantUp AndAlso RemoteUpButton Is Nothing Then
            RemoteUpButton = buildUp()
            surface.Controls.Add(RemoteUpButton)
        End If
        If wantIncludeSubfolders AndAlso RemoteIncludeSubfoldersButton Is Nothing Then
            RemoteIncludeSubfoldersButton = buildIncludeSubfolders()
            surface.Controls.Add(RemoteIncludeSubfoldersButton)
        End If
        If wantSubfoldersPanel AndAlso RemoteSubfoldersPanel Is Nothing Then
            RemoteSubfoldersPanel = buildSubfoldersPanel()
            surface.Controls.Add(RemoteSubfoldersPanel)
        End If
    End Sub

    ''' <summary>Creates the remote-loading cancel button if requested, storing it in <see cref="RemoteCancelButton"/>
    ''' BEFORE calling <c>surface.Controls.Add</c> so re-entrant <c>ControlAdded</c> handlers recognize it.</summary>
    Friend Sub EnsureRemoteCancel(surface As Control,
                                  wantCancel As Boolean,
                                  buildCancel As Func(Of Button))
        If surface Is Nothing Then Return
        If wantCancel AndAlso RemoteCancelButton Is Nothing Then
            RemoteCancelButton = buildCancel()
            surface.Controls.Add(RemoteCancelButton)
        End If
    End Sub

    ''' <summary>Creates the empty-state shortcuts link if requested, storing it in <see cref="ShortcutsLink"/>
    ''' BEFORE calling <c>surface.Controls.Add</c> so re-entrant <c>ControlAdded</c> handlers recognize it.</summary>
    Friend Sub EnsureShortcutsLink(surface As Control,
                                   wantShortcutsLink As Boolean,
                                   buildShortcutsLink As Func(Of LinkLabel))
        If surface Is Nothing Then Return
        If wantShortcutsLink AndAlso ShortcutsLink Is Nothing Then
            ShortcutsLink = buildShortcutsLink()
            surface.Controls.Add(ShortcutsLink)
        End If
    End Sub

    ''' <summary>Hides every created empty-state action button without removing it from the surface.</summary>
    Friend Sub HideAll()
        If DocsButton IsNot Nothing Then DocsButton.Visible = False
        If ArchiveButton IsNot Nothing Then ArchiveButton.Visible = False
        If FolderButton IsNot Nothing Then FolderButton.Visible = False
        If ComputerButton IsNot Nothing Then ComputerButton.Visible = False
        If RemoteUpButton IsNot Nothing Then RemoteUpButton.Visible = False
        If RemoteIncludeSubfoldersButton IsNot Nothing Then RemoteIncludeSubfoldersButton.Visible = False
        If RemoteSubfoldersPanel IsNot Nothing Then RemoteSubfoldersPanel.Visible = False
        If RemoteCancelButton IsNot Nothing Then RemoteCancelButton.Visible = False
        If ShortcutsLink IsNot Nothing Then ShortcutsLink.Visible = False
    End Sub

End Class
#End If
