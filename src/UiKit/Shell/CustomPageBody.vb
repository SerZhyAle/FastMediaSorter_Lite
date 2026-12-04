Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Threading
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows

Namespace Shell

    Friend NotInheritable Class CustomPageBody
        Implements IPageBody

        Private ReadOnly _content As CustomPage
        Private ReadOnly _session As IPageSession
        Private ReadOnly _root As FrameworkElement
        Private _timer As DispatcherTimer
        Private _subscription As IDisposable
        Private _closed As Boolean

        Friend Sub New(page As PageNode, content As CustomPage, session As IPageSession, host As IKitHost)
            If content Is Nothing Then Throw New ArgumentNullException(NameOf(content))
            If session Is Nothing Then Throw New ArgumentNullException(NameOf(session))
            _content = content
            _session = session

            Dim created As FrameworkElement = Nothing
            Using KitApp.UseHost(host)
                created = If(content.Create IsNot Nothing, content.Create.Invoke(session), Nothing)
            End Using
            _root = If(created, New Border())

            If content.Subscribe IsNot Nothing Then
                _subscription = content.Subscribe.Invoke(Sub() TriggerRefresh())
            End If

            If content.RefreshEvery > TimeSpan.Zero Then
                _timer = New DispatcherTimer With {.Interval = content.RefreshEvery}
                AddHandler _timer.Tick, Sub(s, e) TriggerRefresh()
            End If
        End Sub

        Public ReadOnly Property Root As FrameworkElement Implements IPageBody.Root
            Get
                Return _root
            End Get
        End Property

        Public ReadOnly Property HasCollapsibleGroups As Boolean Implements IPageBody.HasCollapsibleGroups
            Get
                Return False
            End Get
        End Property

        Public ReadOnly Property AllExpanded As Boolean Implements IPageBody.AllExpanded
            Get
                Return True
            End Get
        End Property

        Public ReadOnly Property AllCollapsed As Boolean Implements IPageBody.AllCollapsed
            Get
                Return True
            End Get
        End Property

        Public ReadOnly Property HasPendingDraft As Boolean Implements IPageBody.HasPendingDraft
            Get
                Return False
            End Get
        End Property

        Public Event StateChanged As EventHandler Implements IPageBody.StateChanged

        Public Sub SetAllGroups(expanded As Boolean) Implements IPageBody.SetAllGroups
        End Sub

        Public Function Reveal(rowId As String) As Boolean Implements IPageBody.Reveal
            Return False
        End Function

        Public Function RefreshInPlace() As Task Implements IPageBody.RefreshInPlace
            If _closed OrElse _content.Refresh Is Nothing Then Return Task.CompletedTask
            Return _content.Refresh.Invoke(_session.Cancel)
        End Function

        Public Function CaptureState() As PageState Implements IPageBody.CaptureState
            Return New PageState With {
                .Groups = New Dictionary(Of String, Boolean)(StringComparer.Ordinal)
            }
        End Function

        Public Sub RestoreState(state As PageState) Implements IPageBody.RestoreState
        End Sub

        Public Sub SetActive(active As Boolean) Implements IPageBody.SetActive
            If _closed OrElse _timer Is Nothing Then Return
            If active Then
                _timer.Start()
            Else
                _timer.Stop()
            End If
        End Sub

        Public Function ApplyDraftsAsync() As Task(Of Boolean) Implements IPageBody.ApplyDraftsAsync
            Return Task.FromResult(True)
        End Function

        Public Sub DiscardDrafts() Implements IPageBody.DiscardDrafts
        End Sub

        Public Sub Close() Implements IPageBody.Close
            If _closed Then Return
            _closed = True
            If _timer IsNot Nothing Then
                _timer.Stop()
                _timer = Nothing
            End If
            If _subscription IsNot Nothing Then
                Try
                    _subscription.Dispose()
                Catch
                End Try
                _subscription = Nothing
            End If
        End Sub

        Private Sub TriggerRefresh()
            If _closed Then Return
            Dim disp As Dispatcher = _root.Dispatcher
            If disp Is Nothing OrElse disp.HasShutdownStarted Then Return
            Dim act As Action =
                Sub()
                    If Not _closed Then
                        Dim unused = RefreshInPlace()
                    End If
                End Sub
            If disp.CheckAccess() Then act() Else disp.BeginInvoke(act)
        End Sub

    End Class

End Namespace
