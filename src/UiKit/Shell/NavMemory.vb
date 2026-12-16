Imports System.Windows.Threading
Imports Sza.UiKit.Host

Namespace Shell

    ''' <summary>The remembered navigation state of one window and its saving. Holds no visual.</summary>
    Friend NotInheritable Class NavMemory

        Private ReadOnly _host As IKitHost
        Private ReadOnly _contextKey As String
        Private ReadOnly _state As NavState
        Private ReadOnly _saveTimer As DispatcherTimer
        Private _saveDelay As TimeSpan = TimeSpan.FromMilliseconds(500)
        Private _dirty As Boolean

        Friend Sub New(host As IKitHost, contextKey As String)
            If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))
            _host = host
            _contextKey = contextKey

            Dim loaded As NavState = Nothing
            If Not String.IsNullOrWhiteSpace(contextKey) Then
                loaded = host.LoadNavState(contextKey)
            End If

            _state = New NavState With {
                .LastPageId = If(loaded IsNot Nothing, loaded.LastPageId, Nothing),
                .Pages = New Dictionary(Of String, PageState)(StringComparer.Ordinal),
                .Sections = New Dictionary(Of String, Boolean)(StringComparer.Ordinal),
                .RailWidthUnits = If(loaded IsNot Nothing AndAlso loaded.RailWidthUnits > 0, loaded.RailWidthUnits, 0)
            }
            If loaded IsNot Nothing AndAlso loaded.Pages IsNot Nothing Then
                For Each kv As KeyValuePair(Of String, PageState) In loaded.Pages
                    If Not String.IsNullOrEmpty(kv.Key) AndAlso kv.Value IsNot Nothing Then
                        _state.Pages(kv.Key) = Copy(kv.Value)
                    End If
                Next
            End If
            If loaded IsNot Nothing AndAlso loaded.Sections IsNot Nothing Then
                For Each kv As KeyValuePair(Of String, Boolean) In loaded.Sections
                    If Not String.IsNullOrEmpty(kv.Key) Then
                        _state.Sections(kv.Key) = kv.Value
                    End If
                Next
            End If

            _saveTimer = New DispatcherTimer With {.Interval = _saveDelay}
            AddHandler _saveTimer.Tick, AddressOf OnSaveTimerTick
        End Sub

        Friend ReadOnly Property State As NavState
            Get
                Return _state
            End Get
        End Property

        Friend Property LastPageId As String
            Get
                Return _state.LastPageId
            End Get
            Set(value As String)
                If String.Equals(_state.LastPageId, value, StringComparison.Ordinal) Then Return
                _state.LastPageId = value
                Touch()
            End Set
        End Property

        Friend Property RailWidthUnits As Integer
            Get
                Return _state.RailWidthUnits
            End Get
            Set(value As Integer)
                Dim normalized As Integer = If(value > 0, value, 0)
                If _state.RailWidthUnits = normalized Then Return
                _state.RailWidthUnits = normalized
                Touch()
            End Set
        End Property

        Friend Property SaveDelay As TimeSpan
            Get
                Return _saveDelay
            End Get
            Set(value As TimeSpan)
                _saveDelay = If(value < TimeSpan.Zero, TimeSpan.Zero, value)
                _saveTimer.Interval = _saveDelay
            End Set
        End Property

        Friend Event SaveDue As EventHandler

        Friend Function PageStateOf(pageId As String) As PageState
            If String.IsNullOrEmpty(pageId) Then Return Nothing
            Dim found As PageState = Nothing
            If _state.Pages.TryGetValue(pageId, found) AndAlso found IsNot Nothing Then
                Return Copy(found)
            End If
            Return Nothing
        End Function

        Friend Sub Capture(pageId As String, state As PageState)
            If String.IsNullOrEmpty(pageId) OrElse state Is Nothing Then Return
            _state.Pages(pageId) = Copy(state)
            Touch()
        End Sub

        Friend Function SectionExpandedOf(sectionId As String) As Boolean?
            If String.IsNullOrEmpty(sectionId) OrElse _state.Sections Is Nothing Then Return Nothing
            Dim expanded As Boolean
            If _state.Sections.TryGetValue(sectionId, expanded) Then Return expanded
            Return Nothing
        End Function

        Friend Sub SetSectionExpanded(sectionId As String, expanded As Boolean)
            If String.IsNullOrEmpty(sectionId) Then Return
            If _state.Sections Is Nothing Then
                _state.Sections = New Dictionary(Of String, Boolean)(StringComparer.Ordinal)
            End If
            Dim existing As Boolean
            If _state.Sections.TryGetValue(sectionId, existing) AndAlso existing = expanded Then Return
            _state.Sections(sectionId) = expanded
            Touch()
        End Sub

        Friend Sub Touch()
            _dirty = True
            If String.IsNullOrWhiteSpace(_contextKey) Then Return
            _saveTimer.Stop()
            _saveTimer.Interval = _saveDelay
            _saveTimer.Start()
        End Sub

        Friend Sub Flush()
            _saveTimer.Stop()
            If Not _dirty Then Return
            _dirty = False
            If String.IsNullOrWhiteSpace(_contextKey) Then Return

            Dim snapshot As New NavState With {
                .LastPageId = _state.LastPageId,
                .Pages = New Dictionary(Of String, PageState)(StringComparer.Ordinal),
                .Sections = CopyCappedSections(_state.Sections),
                .RailWidthUnits = _state.RailWidthUnits
            }
            For Each kv As KeyValuePair(Of String, PageState) In _state.Pages
                snapshot.Pages(kv.Key) = CopyCapped(kv.Value)
            Next
            _host.SaveNavState(_contextKey, snapshot)
        End Sub

        Friend Shared Function Copy(state As PageState) As PageState
            If state Is Nothing Then Return Nothing
            Dim groups As New Dictionary(Of String, Boolean)(StringComparer.Ordinal)
            If state.Groups IsNot Nothing Then
                For Each kv As KeyValuePair(Of String, Boolean) In state.Groups
                    If kv.Key IsNot Nothing Then groups(kv.Key) = kv.Value
                Next
            End If
            Return New PageState With {
                .Groups = groups,
                .AnchorId = state.AnchorId,
                .AnchorOffset = state.AnchorOffset,
                .FocusId = state.FocusId,
                .View = state.View
            }
        End Function

        Private Shared Function CopyCapped(state As PageState) As PageState
            Dim cloned As PageState = Copy(state)
            If cloned IsNot Nothing AndAlso cloned.Groups IsNot Nothing AndAlso cloned.Groups.Count > 63 Then
                Dim keys As New List(Of String)(cloned.Groups.Keys)
                keys.Sort(StringComparer.Ordinal)
                Dim capped As New Dictionary(Of String, Boolean)(63, StringComparer.Ordinal)
                For i As Integer = 0 To Math.Min(62, keys.Count - 1)
                    capped(keys(i)) = cloned.Groups(keys(i))
                Next
                cloned.Groups = capped
            End If
            Return cloned
        End Function

        Private Shared Function CopyCappedSections(sections As Dictionary(Of String, Boolean)) As Dictionary(Of String, Boolean)
            Dim result As New Dictionary(Of String, Boolean)(StringComparer.Ordinal)
            If sections Is Nothing OrElse sections.Count = 0 Then Return result
            Dim keys As New List(Of String)()
            For Each k As String In sections.Keys
                If Not String.IsNullOrEmpty(k) Then keys.Add(k)
            Next
            keys.Sort(StringComparer.Ordinal)
            For i As Integer = 0 To Math.Min(63, keys.Count - 1)
                result(keys(i)) = sections(keys(i))
            Next
            Return result
        End Function

        Private Sub OnSaveTimerTick(sender As Object, e As EventArgs)
            _saveTimer.Stop()
            RaiseEvent SaveDue(Me, EventArgs.Empty)
            Flush()
        End Sub

    End Class

End Namespace
