Imports System.Collections.ObjectModel
Imports System.Threading
Imports System.Windows
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model

Namespace Shell

    ''' <summary>The one WPF application object of the process. Created, never run.</summary>
    Public NotInheritable Class KitApp

        Private Shared _host As IKitHost
        Private Shared _catalog As KitCatalog
        Private Shared _initialized As Boolean
        Private Shared _uiThreadId As Integer
        Private Shared _liveSwitch As LiveSwitch
        Private Shared _closingAll As Boolean
        Private Shared _warmedSlice1 As Boolean
        Private Shared ReadOnly _openWindows As New List(Of KitWindow)()

        Private Sub New()
        End Sub

        ''' <summary>Creates the one System.Windows.Application of the process on first call (ShutdownMode
        ''' OnExplicitShutdown; Run() is never called), merges the five dictionaries, attaches LiveSwitch.
        ''' A later call with another host or catalog throws InvalidOperationException.</summary>
        Public Shared Sub Ensure(host As IKitHost, catalog As KitCatalog)
            ' D-3: hardware rendering, no render-mode line (SPIKE_S2_REPORT.md)
            If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))
            If catalog Is Nothing Then Throw New ArgumentNullException(NameOf(catalog))
            If _initialized Then
                If Not Object.ReferenceEquals(_host, host) OrElse Not Object.ReferenceEquals(_catalog, catalog) Then
                    Throw New InvalidOperationException("KitApp.Ensure was already called with a different host or catalog.")
                End If
                Return
            End If

            _host = host
            _catalog = catalog
            _initialized = True
            _uiThreadId = Thread.CurrentThread.ManagedThreadId

            Dim app As Application = Application.Current
            If app Is Nothing Then
                app = New Application With {.ShutdownMode = ShutdownMode.OnExplicitShutdown}
            End If

            ApplyBaseDictionaries(app, host)
            Glyphs.GlyphCatalog.Current = New Glyphs.GlyphCatalog(host)
            If Not PageHost.HasBody(GetType(Model.SettingsPage)) Then
                PageHost.RegisterBody(GetType(Model.SettingsPage),
                                      Function(p, c, s, h) Rows.SettingsPageBody.Create(p, DirectCast(c, Model.SettingsPage), s, h))
            End If

            _liveSwitch = New LiveSwitch(host, app.Resources)
            _liveSwitch.Attach()
        End Sub

        Friend Shared Sub ApplyBaseDictionaries(app As Application, host As IKitHost)
            Dim merged = app.Resources.MergedDictionaries
            merged.Clear()
            merged.Add(Theme.MetricResources.Build(host.Metrics()))
            merged.Add(Theme.ThemeResources.Build(host.Palette()))
            merged.Add(New ResourceDictionary With {.Source = New Uri("/Fms.UiKit;component/Templates/Rows.xaml", UriKind.Relative)})
            merged.Add(New ResourceDictionary With {.Source = New Uri("/Fms.UiKit;component/Templates/Lists.xaml", UriKind.Relative)})
            merged.Add(New ResourceDictionary With {.Source = New Uri("/Fms.UiKit;component/Templates/Dialogs.xaml", UriKind.Relative)})
        End Sub

        Friend Shared Sub EnsureForTest(host As IKitHost, catalog As KitCatalog)
            If _liveSwitch IsNot Nothing Then
                _liveSwitch.Detach()
                _liveSwitch = Nothing
            End If
            _host = host
            _catalog = catalog
            _initialized = True
            _uiThreadId = Thread.CurrentThread.ManagedThreadId

            Dim app As Application = Application.Current
            If app Is Nothing Then
                app = New Application With {.ShutdownMode = ShutdownMode.OnExplicitShutdown}
            End If
            ApplyBaseDictionaries(app, host)
            Glyphs.GlyphCatalog.Current = New Glyphs.GlyphCatalog(host)
            If Not PageHost.HasBody(GetType(Model.SettingsPage)) Then
                PageHost.RegisterBody(GetType(Model.SettingsPage),
                                      Function(p, c, s, h) Rows.SettingsPageBody.Create(p, DirectCast(c, Model.SettingsPage), s, h))
            End If

            _liveSwitch = New LiveSwitch(host, app.Resources)
            _liveSwitch.Attach()
        End Sub

        Public Shared ReadOnly Property Host As IKitHost
            Get
                Return _host
            End Get
        End Property

        Public Shared ReadOnly Property Catalog As KitCatalog
            Get
                Return _catalog
            End Get
        End Property

        Public Shared ReadOnly Property OpenWindows As IReadOnlyList(Of KitWindow)
            Get
                Return New ReadOnlyCollection(Of KitWindow)(_openWindows.ToArray())
            End Get
        End Property

        Friend Shared ReadOnly Property IsClosingAll As Boolean
            Get
                Return _closingAll
            End Get
        End Property

        Public Shared Sub WarmUp(slice As Integer)
            Select Case slice
                Case 0
                    If _host IsNot Nothing AndAlso _catalog IsNot Nothing AndAlso Application.Current Is Nothing Then
                        Ensure(_host, _catalog)
                    End If
                Case 1
                    If Application.Current Is Nothing OrElse _host Is Nothing OrElse _warmedSlice1 Then Return
                    _warmedSlice1 = True
                    Dim startTicks As Long = _host.TimingBegin()

                    Dim childPage As New PageNode("w1", "w1", "app.help")
                    Dim rootPage As New PageNode("w0", "w0", "app.help") With {
                        .Children = New PageNode() {childPage}
                    }
                    Dim tree As New NavTree With {
                        .Sections = New NavSection() {
                            New NavSection("ws", "ws") With {.Entries = New NavEntry() {rootPage}}
                        }
                    }

                    Dim rail As New NavRail()
                    rail.SetRows(NavRailBuilder.Build(tree, _host.Parts, _host.Strings, _catalog))
                    Dim view As New ShellView With {
                        .Kind = WindowKind.Shell,
                        .Rail = rail,
                        .Header = New PageHeader(),
                        .Status = New StatusBand()
                    }
                    view.ApplyTemplate()
                    Dim f As Double = Math.Max(0.5, _host.Metrics().Factor)
                    Dim sz As New Size(980.0 * f, 640.0 * f)
                    view.Measure(sz)
                    view.Arrange(New Rect(0.0, 0.0, sz.Width, sz.Height))
                    view.UpdateLayout()

                    _host.TimingComplete("kit.warmup.1", KitTimingKind.FirstVisit, startTicks)
                Case 2
                    Return
            End Select
        End Sub

        ''' <summary>Opens the modeless window of this spec owned by the given window handle, or activates the
        ''' open one (restoring it when minimised), then goes to pageId / rowId when given. One window per
        ''' WindowSpec.Id per process.</summary>
        Public Shared Function OpenWindow(spec As WindowSpec, ownerHandle As IntPtr,
                                          Optional pageId As String = Nothing,
                                          Optional rowId As String = Nothing) As KitWindow
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            If Not _initialized OrElse _host Is Nothing Then
                Throw New InvalidOperationException("KitApp.Ensure must be called before KitApp.OpenWindow.")
            End If
            If Thread.CurrentThread.ManagedThreadId <> _uiThreadId Then
                Throw New InvalidOperationException("KitApp.OpenWindow must be called on the UI thread that ran KitApp.Ensure.")
            End If
            If spec.Modal Then
                Throw New InvalidOperationException("Use KitApp.OpenModal for a modal WindowSpec ('" & spec.Id & "').")
            End If

            Dim existing As KitWindow = FindWindow(spec.Id)
            If existing IsNot Nothing Then
                If existing.WindowState = WindowState.Minimized Then
                    SystemCommands.RestoreWindow(existing)
                    If existing.WindowState = WindowState.Minimized Then
                        existing.WindowState = WindowState.Normal
                    End If
                End If
                existing.Activate()
                If Not String.IsNullOrEmpty(pageId) Then
                    existing.Navigate(pageId, rowId)
                End If
                Return existing
            End If

            Dim w As New KitWindow(spec, _host)
            If ownerHandle <> IntPtr.Zero Then
                w.OwnerHandle = ownerHandle
            End If
            If Not String.IsNullOrEmpty(pageId) Then
                w.Navigate(pageId, rowId)
            End If
            _host.EnableModelessKeyboard(w)
            w.Show()
            Return w
        End Function

        ''' <summary>Shows a WindowSpec whose Modal is True and returns what IPageSession.CloseWindow was given.</summary>
        Public Shared Function OpenModal(spec As WindowSpec, ownerHandle As IntPtr) As Object
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            If Not _initialized OrElse _host Is Nothing Then
                Throw New InvalidOperationException("KitApp.Ensure must be called before KitApp.OpenModal.")
            End If
            If Thread.CurrentThread.ManagedThreadId <> _uiThreadId Then
                Throw New InvalidOperationException("KitApp.OpenModal must be called on the UI thread that ran KitApp.Ensure.")
            End If
            If Not spec.Modal Then
                Throw New InvalidOperationException("KitApp.OpenModal requires WindowSpec.Modal = True ('" & spec.Id & "').")
            End If

            Dim w As New KitWindow(spec, _host)
            If ownerHandle <> IntPtr.Zero Then
                w.OwnerHandle = ownerHandle
            End If
            w.ShowDialog()
            Return w.ModalResult
        End Function

        ''' <summary>Closes every kit window owned by this handle, newest first. False = at least one stayed open.</summary>
        Public Shared Function CloseOwnedBy(ownerHandle As IntPtr) As Boolean
            Dim list As KitWindow() = _openWindows.ToArray()
            For i As Integer = list.Length - 1 To 0 Step -1
                Dim w As KitWindow = list(i)
                If w.OwnerHandle = ownerHandle Then
                    Try
                        w.Close()
                    Catch
                    End Try
                End If
            Next

            For Each w As KitWindow In _openWindows
                If w.OwnerHandle = ownerHandle Then Return False
            Next
            Return True
        End Function

        Public Shared Sub CloseAll()
            _closingAll = True
            Try
                Dim list As KitWindow() = _openWindows.ToArray()
                For i As Integer = list.Length - 1 To 0 Step -1
                    Try
                        list(i).Close()
                    Catch
                    End Try
                Next
                _openWindows.Clear()
            Finally
                _closingAll = False
            End Try
        End Sub

        Friend Shared Function FindWindow(windowId As String) As KitWindow
            If String.IsNullOrEmpty(windowId) Then Return Nothing
            For Each w As KitWindow In _openWindows
                If w.Spec IsNot Nothing AndAlso String.Equals(w.Spec.Id, windowId, StringComparison.Ordinal) Then
                    Return w
                End If
            Next
            Return Nothing
        End Function

        Friend Shared Sub Register(window As KitWindow)
            If window Is Nothing Then Return
            If Not _openWindows.Contains(window) Then _openWindows.Add(window)
        End Sub

        Friend Shared Sub Unregister(window As KitWindow)
            If window Is Nothing Then Return
            _openWindows.Remove(window)
        End Sub

    End Class

End Namespace
