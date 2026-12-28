Imports System.Collections.ObjectModel
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Threading
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows

Namespace Shell

    Friend NotInheritable Class PageHost

        Private NotInheritable Class CachedEntry
            Public PageId As String
            Public Content As PageContent
            Public Body As IPageBody
            Public IsSettings As Boolean
        End Class

        Private Const MaxNonSettingsCached As Integer = 4

        Private Shared ReadOnly FactoriesSync As New Object()
        Private Shared ReadOnly BodyFactories As New Dictionary(Of Type, Func(Of PageNode, PageContent, IPageSession, IKitHost, IPageBody))()

        Private ReadOnly _window As KitWindow
        Private ReadOnly _host As IKitHost
        Private ReadOnly _session As IPageSession
        Private ReadOnly _cache As New Dictionary(Of String, CachedEntry)(StringComparer.Ordinal)
        Private ReadOnly _lru As New LinkedList(Of String)()
        Private _currentPage As PageNode
        Private _currentBody As IPageBody
        Private _windowActive As Boolean = True

        Shared Sub New()
            RegisterBody(GetType(CustomPage),
                         Function(p, c, s, h) New CustomPageBody(p, DirectCast(c, CustomPage), s, h))
        End Sub

        Friend Sub New(window As KitWindow, host As IKitHost, session As IPageSession)
            If window Is Nothing Then Throw New ArgumentNullException(NameOf(window))
            If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))
            If session Is Nothing Then Throw New ArgumentNullException(NameOf(session))
            _window = window
            _host = host
            _session = session
        End Sub

        Friend Shared Sub RegisterBody(contentType As Type,
                                       factory As Func(Of PageNode, PageContent, IPageSession, IKitHost, IPageBody))
            If contentType Is Nothing Then Throw New ArgumentNullException(NameOf(contentType))
            If factory Is Nothing Then Throw New ArgumentNullException(NameOf(factory))
            SyncLock FactoriesSync
                BodyFactories(contentType) = factory
            End SyncLock
        End Sub

        Friend Shared Function HasBody(contentType As Type) As Boolean
            If contentType Is Nothing Then Return False
            SyncLock FactoriesSync
                Return BodyFactories.ContainsKey(contentType)
            End SyncLock
        End Function

        Friend ReadOnly Property CurrentPage As PageNode
            Get
                Return _currentPage
            End Get
        End Property

        Friend ReadOnly Property CurrentBody As IPageBody
            Get
                Return _currentBody
            End Get
        End Property

        Friend Event Leaving As Action(Of String, IPageBody)
        Friend Event Shown As Action(Of PageNode, PageContent, IPageBody)

        Friend Function Show(page As PageNode, state As PageState) As IPageBody
            If page Is Nothing Then Throw New ArgumentNullException(NameOf(page))

            Dim startTicks As Long = _host.TimingBegin()
            Dim cached As Boolean = IsCached(page.Id)

            Dim entry As CachedEntry = Nothing
            If cached Then
                entry = _cache(page.Id)
                If Not entry.IsSettings Then TouchLru(page.Id)
            Else
                If page.Content Is Nothing Then
                    Throw New InvalidOperationException("Page '" & page.Id & "' declares no Content factory.")
                End If
                Dim content As PageContent = page.Content.Invoke()
                If content Is Nothing Then
                    Throw New InvalidOperationException("Page '" & page.Id & "' returned Nothing from Content().")
                End If
                Dim contentType As Type = content.GetType()
                Dim factory As Func(Of PageNode, PageContent, IPageSession, IKitHost, IPageBody) = Nothing
                SyncLock FactoriesSync
                    BodyFactories.TryGetValue(contentType, factory)
                End SyncLock
                If factory Is Nothing Then
                    Throw New InvalidOperationException("No page body factory registered for " & contentType.FullName & " (page '" & page.Id & "').")
                End If
                Dim built As IPageBody = factory.Invoke(page, content, _session, _host)
                If built Is Nothing Then
                    Throw New InvalidOperationException("Body factory for '" & page.Id & "' returned Nothing.")
                End If
                entry = New CachedEntry With {
                    .PageId = page.Id,
                    .Content = content,
                    .Body = built,
                    .IsSettings = TypeOf content Is SettingsPage
                }
            End If

            If _currentPage IsNot Nothing AndAlso _currentBody IsNot Nothing Then
                RaiseEvent Leaving(_currentPage.Id, _currentBody)
                _currentBody.SetActive(False)
            End If

            If Not cached Then
                _cache(page.Id) = entry
                If Not entry.IsSettings Then
                    TouchLru(page.Id)
                    EvictExcessNonSettings(page.Id)
                End If
            End If

            _currentPage = page
            _currentBody = entry.Body

            If entry.Body.Root IsNot Nothing Then
                AutomationProperties.SetAutomationId(entry.Body.Root, page.Id)
                AutomationProperties.SetName(entry.Body.Root, If(ShellRules.PlainCaption(page.Caption), page.Id))
                AutomationProperties.SetHelpText(entry.Body.Root, If(page.Purpose, ""))
            End If

            If _window.View IsNot Nothing Then
                _window.View.Body = entry.Body.Root
            End If

            entry.Body.RestoreState(state)
            entry.Body.SetActive(_windowActive)

            RaiseEvent Shown(page, entry.Content, entry.Body)

            StartBackgroundRefresh(entry.Body)

            Dim kind As KitTimingKind = If(cached, KitTimingKind.RepeatVisit, KitTimingKind.FirstVisit)
            Dim timingName As String = "kit." & _window.Spec.Id & "." & page.Id
            ' The callback must not capture Me: a probe drains no lower than Background, so a queued ContextIdle
            ' callback outlives its scene and would pin every closed window until the walk entry returns (FMSWIN-1165).
            Dim host As IKitHost = _host
            _window.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,
                                           New Action(Sub() host.TimingComplete(timingName, kind, startTicks)))

            Return entry.Body
        End Function

        Friend Function IsCached(pageId As String) As Boolean
            If String.IsNullOrEmpty(pageId) Then Return False
            Return _cache.ContainsKey(pageId)
        End Function

        Friend Sub DropCache(Optional keepPendingDrafts As Boolean = False)
            Dim toRemove As New List(Of String)()
            For Each kv As KeyValuePair(Of String, CachedEntry) In _cache
                If keepPendingDrafts AndAlso kv.Value.Body IsNot Nothing AndAlso kv.Value.Body.HasPendingDraft Then
                    Continue For
                End If
                toRemove.Add(kv.Key)
            Next

            For Each id As String In toRemove
                Dim entry As CachedEntry = _cache(id)
                _cache.Remove(id)
                _lru.Remove(id)
                If entry.Body IsNot Nothing Then
                    If Object.ReferenceEquals(_currentBody, entry.Body) Then
                        _currentBody = Nothing
                    End If
                    Try
                        entry.Body.SetActive(False)
                        entry.Body.Close()
                    Catch
                    End Try
                End If
            Next
        End Sub

        Friend Sub DropCachedPage(pageId As String)
            If String.IsNullOrEmpty(pageId) Then Return
            Dim entry As CachedEntry = Nothing
            If Not _cache.TryGetValue(pageId, entry) Then Return
            _cache.Remove(pageId)
            _lru.Remove(pageId)
            If entry.Body IsNot Nothing Then
                If Object.ReferenceEquals(_currentBody, entry.Body) Then
                    _currentBody = Nothing
                End If
                Try
                    entry.Body.SetActive(False)
                    entry.Body.Close()
                Catch
                End Try
            End If
        End Sub

        Friend Function BodiesWithDraft() As IReadOnlyList(Of KeyValuePair(Of String, IPageBody))
            Dim result As New List(Of KeyValuePair(Of String, IPageBody))()
            For Each kv As KeyValuePair(Of String, CachedEntry) In _cache
                If kv.Value.Body IsNot Nothing AndAlso kv.Value.Body.HasPendingDraft Then
                    result.Add(New KeyValuePair(Of String, IPageBody)(kv.Key, kv.Value.Body))
                End If
            Next
            Return New ReadOnlyCollection(Of KeyValuePair(Of String, IPageBody))(result)
        End Function

        Friend Sub SetWindowActive(active As Boolean)
            _windowActive = active
            If _currentBody IsNot Nothing Then
                _currentBody.SetActive(active)
            End If
        End Sub

        Friend Sub Close()
            DropCache(keepPendingDrafts:=False)
            _currentPage = Nothing
            _currentBody = Nothing
        End Sub

        Private Sub TouchLru(pageId As String)
            _lru.Remove(pageId)
            _lru.AddLast(pageId)
        End Sub

        Private Sub EvictExcessNonSettings(keepId As String)
            While _lru.Count > MaxNonSettingsCached
                Dim node As LinkedListNode(Of String) = _lru.First
                While node IsNot Nothing AndAlso String.Equals(node.Value, keepId, StringComparison.Ordinal)
                    node = node.Next
                End While
                If node Is Nothing Then Exit While
                Dim evictId As String = node.Value
                _lru.Remove(node)
                Dim oldEntry As CachedEntry = Nothing
                If _cache.TryGetValue(evictId, oldEntry) Then
                    _cache.Remove(evictId)
                    If oldEntry.Body IsNot Nothing Then
                        Try
                            oldEntry.Body.SetActive(False)
                            oldEntry.Body.Close()
                        Catch
                        End Try
                    End If
                End If
            End While
        End Sub

        Private Sub StartBackgroundRefresh(body As IPageBody)
            Try
                Dim t As Task = body.RefreshInPlace()
                If t Is Nothing OrElse t.IsCompletedSuccessfully Then Return
                t.ContinueWith(
                    Sub(completed)
                        If completed.IsFaulted Then
                            Dim dummy = completed.Exception
                            _window.Dispatcher.BeginInvoke(
                                New Action(Sub()
                                               Dim msg As String = If(_host.Strings IsNot Nothing, _host.Strings.CommandFailed, "")
                                               _session.Notify(msg, Tone.Danger)
                                           End Sub))
                        End If
                    End Sub,
                    TaskScheduler.Default)
            Catch
                Dim msg As String = If(_host.Strings IsNot Nothing, _host.Strings.CommandFailed, "")
                _session.Notify(msg, Tone.Danger)
            End Try
        End Sub

    End Class

End Namespace
