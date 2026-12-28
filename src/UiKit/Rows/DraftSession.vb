Imports System.ComponentModel
Imports System.Security
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

Namespace Rows

    Friend NotInheritable Class DraftSession

        Private ReadOnly _scope As RowScope
        Private ReadOnly _sets As New Dictionary(Of String, DraftSet)(StringComparer.Ordinal)
        Private ReadOnly _setOrder As New List(Of String)()
        Private ReadOnly _values As New Dictionary(Of String, DraftValues)(StringComparer.Ordinal)
        Private ReadOnly _rowsBySet As New Dictionary(Of String, List(Of RowModel))(StringComparer.Ordinal)
        Private ReadOnly _bars As New Dictionary(Of String, DraftBarRowModel)(StringComparer.Ordinal)
        Private ReadOnly _frameValues As DraftValues
        Private Const FrameSetId As String = "@frame"

        Public Sub New(sets As IEnumerable(Of DraftSet), scope As RowScope)
            If scope Is Nothing Then Throw New ArgumentNullException(NameOf(scope))
            _scope = scope
            If sets IsNot Nothing Then
                For Each ds As DraftSet In sets
                    If ds Is Nothing OrElse String.IsNullOrEmpty(ds.Id) Then Continue For
                    _sets(ds.Id) = ds
                    _setOrder.Add(ds.Id)
                    Dim vals As DraftValues = If(ds.Values, New DraftValues())
                    ds.Values = vals
                    _values(ds.Id) = vals
                    _rowsBySet(ds.Id) = New List(Of RowModel)()
                    _bars(ds.Id) = New DraftBarRowModel(ds, vals, Me, scope)
                Next
            End If
        End Sub

        ''' <summary>A dialog frame: every value row of the frame is a draft of the frame's one value set.</summary>
        Public Sub New(frameValues As DraftValues, scope As RowScope)
            If frameValues Is Nothing Then Throw New ArgumentNullException(NameOf(frameValues))
            If scope Is Nothing Then Throw New ArgumentNullException(NameOf(scope))
            _scope = scope
            _frameValues = frameValues
            _values(FrameSetId) = frameValues
            _rowsBySet(FrameSetId) = New List(Of RowModel)()
        End Sub

        Public ReadOnly Property IsFrameMode As Boolean
            Get
                Return _frameValues IsNot Nothing
            End Get
        End Property

        Public Function SetOf(row As SettingBase) As DraftSet
            If row Is Nothing Then Return Nothing
            If _frameValues IsNot Nothing Then Return Nothing
            If row.Apply <> ApplyMode.Draft Then Return Nothing
            Dim ds As DraftSet = Nothing
            If String.IsNullOrEmpty(row.DraftSet) OrElse Not _sets.TryGetValue(row.DraftSet, ds) Then
                Throw New InvalidOperationException("Draft row '" & row.Id & "' references unknown DraftSet '" & If(row.DraftSet, "") & "'.")
            End If
            Return ds
        End Function

        Public Function IsDraft(row As SettingBase) As Boolean
            If row Is Nothing Then Return False
            If _frameValues IsNot Nothing Then Return True
            If row.Apply <> ApplyMode.Draft Then Return False
            Dim unused = SetOf(row)
            Return True
        End Function

        Public Sub Register(row As RowModel, read As Func(Of Object))
            If row Is Nothing Then Return
            Dim setId As String = ResolveSetId(row.Setting)
            If String.IsNullOrEmpty(setId) Then Return
            _values(setId).Bind(row.Id, read)
            Dim list As List(Of RowModel) = _rowsBySet(setId)
            If Not list.Contains(row) Then list.Add(row)
        End Sub

        Public Sub SetPending(row As RowModel, value As Object)
            If row Is Nothing Then Return
            Dim setId As String = ResolveSetId(row.Setting)
            If String.IsNullOrEmpty(setId) Then Return
            _values(setId).SetPending(row.Id, value)
            UpdateBar(setId)
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Public Sub SetSecret(row As RowModel, value As SecureString)
            If row Is Nothing Then Return
            Dim setId As String = ResolveSetId(row.Setting)
            If String.IsNullOrEmpty(setId) Then Return
            _values(setId).SetSecret(row.Id, value)
            UpdateBar(setId)
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Public Function Current(Of T)(row As RowModel) As T
            If row Is Nothing Then Return Nothing
            Dim setId As String = ResolveSetId(row.Setting)
            If String.IsNullOrEmpty(setId) Then Return Nothing
            Return _values(setId).Get(Of T)(row.Id)
        End Function

        Public Function IsChanged(row As RowModel) As Boolean
            If row Is Nothing Then Return False
            Dim setId As String = ResolveSetId(row.Setting)
            If String.IsNullOrEmpty(setId) Then Return False
            Return _values(setId).IsChanged(row.Id)
        End Function

        Public ReadOnly Property HasPending As Boolean
            Get
                For Each vals As DraftValues In _values.Values
                    If vals.ChangedIds.Count > 0 Then Return True
                Next
                Return False
            End Get
        End Property

        Friend Function BarFor(setId As String) As DraftBarRowModel
            Dim bar As DraftBarRowModel = Nothing
            If Not String.IsNullOrEmpty(setId) AndAlso _bars.TryGetValue(setId, bar) Then Return bar
            Return Nothing
        End Function

        Friend Sub AttachBars(groups As IEnumerable(Of GroupModel))
            If _frameValues IsNot Nothing OrElse groups Is Nothing Then Return
            Dim groupList As List(Of GroupModel) = groups.ToList()
            Dim wanted As New Dictionary(Of GroupModel, List(Of DraftBarRowModel))()
            For Each g As GroupModel In groupList
                wanted(g) = New List(Of DraftBarRowModel)()
            Next
            For Each setId As String In _setOrder
                Dim ownerGroup As GroupModel = Nothing
                For Each g As GroupModel In groupList
                    For Each r As RowModel In g.Rows
                        If r.Setting.Apply = ApplyMode.Draft AndAlso String.Equals(r.Setting.DraftSet, setId, StringComparison.Ordinal) Then
                            ownerGroup = g
                        End If
                    Next
                Next
                If ownerGroup IsNot Nothing Then
                    Dim bar As DraftBarRowModel = BarFor(setId)
                    If bar IsNot Nothing Then wanted(ownerGroup).Add(bar)
                End If
            Next
            ' Every page refresh comes here; update each group's DraftBars in place so surviving bars keep their
            ' visual containers. Clearing and re-adding creates a new container while WPF keeps the automation peer
            ' of the old one with the children it had when the bar was hidden (FMSWIN-1103).
            For Each g As GroupModel In groupList
                Dim desired As List(Of DraftBarRowModel) = wanted(g)
                For i As Integer = g.DraftBars.Count - 1 To 0 Step -1
                    If Not desired.Contains(g.DraftBars(i)) Then g.DraftBars.RemoveAt(i)
                Next
            Next
            For Each g As GroupModel In groupList
                Dim desired As List(Of DraftBarRowModel) = wanted(g)
                For i As Integer = 0 To desired.Count - 1
                    Dim target As DraftBarRowModel = desired(i)
                    If i < g.DraftBars.Count AndAlso Object.ReferenceEquals(g.DraftBars(i), target) Then Continue For
                    Dim oldIdx As Integer = g.DraftBars.IndexOf(target)
                    If oldIdx >= 0 Then
                        g.DraftBars.Move(oldIdx, i)
                    Else
                        g.DraftBars.Insert(i, target)
                    End If
                Next
            Next
        End Sub

        Public Async Function ApplyAsync(setId As String) As Task(Of Boolean)
            Dim draftSet As DraftSet = Nothing
            If String.IsNullOrEmpty(setId) OrElse Not _sets.TryGetValue(setId, draftSet) Then Return False

            Dim shownRows As List(Of RowModel) = ShownRowsOf(setId)
            Dim firstRefused As RowModel = Nothing
            For Each row As RowModel In shownRows
                If Not row.Revalidate() AndAlso firstRefused Is Nothing Then
                    firstRefused = row
                End If
            Next
            If firstRefused IsNot Nothing Then
                RevealRow(firstRefused)
                Return False
            End If

            SetBarMessage(setId, Nothing)
            SetBusy(setId, True)
            Dim vals As DraftValues = _values(setId)
            Dim result As DraftResult
            Try
                result = Await draftSet.Apply.Invoke(vals)
                If result Is Nothing Then result = DraftResult.Applied
            Catch ex As Exception
                Dim msg As String = If(_scope.Host.Strings IsNot Nothing, _scope.Host.Strings.CommandFailed, "Failed")
                result = DraftResult.Refused(msg)
            Finally
                SetBusy(setId, False)
                vals.WipeSecrets()
            End Try

            If Not result.IsApplied Then
                ShowIssues(setId, result.Issues)
                UpdateBar(setId)
                Return False
            End If

            Dim changedIds As String() = vals.ChangedIds.ToArray()
            vals.Revert()
            For Each row As RowModel In _rowsBySet(setId)
                row.ClearRefusal()
                row.Refresh()
            Next
            UpdateBar(setId)

            Dim after = _scope.AfterCommit
            If after IsNot Nothing Then
                For Each id As String In changedIds
                    after.Invoke(id)
                Next
            End If
            If _scope.Reevaluate IsNot Nothing Then _scope.Reevaluate.Invoke()
            RaiseEvent Changed(Me, EventArgs.Empty)
            Return True
        End Function

        Public Sub Revert(setId As String)
            Dim vals As DraftValues = Nothing
            If String.IsNullOrEmpty(setId) OrElse Not _values.TryGetValue(setId, vals) Then Return
            vals.Revert()
            SetBarMessage(setId, Nothing)
            For Each row As RowModel In _rowsBySet(setId)
                row.ClearRefusal()
                row.IsEditing = False
                row.Refresh()
            Next
            UpdateBar(setId)
            If _scope.Reevaluate IsNot Nothing Then _scope.Reevaluate.Invoke()
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Public Async Function ApplyAllAsync() As Task(Of Boolean)
            For Each setId As String In _setOrder
                If _values(setId).ChangedIds.Count = 0 Then Continue For
                Dim ok As Boolean = Await ApplyAsync(setId)
                If Not ok Then Return False
            Next
            Return True
        End Function

        Public Sub RevertAll()
            If _frameValues IsNot Nothing Then
                Revert(FrameSetId)
                Return
            End If
            For Each setId As String In _setOrder
                If _values(setId).ChangedIds.Count > 0 Then
                    Revert(setId)
                End If
            Next
        End Sub

        Public Event Changed As EventHandler

        Private Function ResolveSetId(setting As SettingBase) As String
            If _frameValues IsNot Nothing Then Return FrameSetId
            Dim ds As DraftSet = SetOf(setting)
            Return If(ds IsNot Nothing, ds.Id, Nothing)
        End Function

        Private Function ShownRowsOf(setId As String) As List(Of RowModel)
            Dim list As New List(Of RowModel)()
            Dim allRows As List(Of RowModel) = Nothing
            If _rowsBySet.TryGetValue(setId, allRows) Then
                For Each r As RowModel In allRows
                    If r.IsShown Then list.Add(r)
                Next
            End If
            Return list
        End Function

        Private Sub SetBusy(setId As String, busy As Boolean)
            Dim bar As DraftBarRowModel = BarFor(setId)
            If bar IsNot Nothing Then bar.SetBusy(busy)
            Dim rows As List(Of RowModel) = Nothing
            If _rowsBySet.TryGetValue(setId, rows) Then
                For Each r As RowModel In rows
                    r.IsBusy = busy
                Next
            End If
        End Sub

        Private Sub SetBarMessage(setId As String, message As String)
            Dim bar As DraftBarRowModel = BarFor(setId)
            If bar IsNot Nothing Then bar.SetMessage(message)
        End Sub

        Private Sub UpdateBar(setId As String)
            Dim bar As DraftBarRowModel = BarFor(setId)
            If bar IsNot Nothing Then bar.Update()
        End Sub

        Private Sub ShowIssues(setId As String, issues As IReadOnlyList(Of RowIssue))
            If issues Is Nothing OrElse issues.Count = 0 Then Return
            Dim firstRow As RowModel = Nothing
            Dim setMessages As New List(Of String)()
            Dim allRows As List(Of RowModel) = _rowsBySet(setId)
            For Each issue As RowIssue In issues
                If issue Is Nothing Then Continue For
                If String.IsNullOrEmpty(issue.RowId) Then
                    setMessages.Add(issue.Message)
                Else
                    Dim row As RowModel = allRows.FirstOrDefault(Function(r) String.Equals(r.Id, issue.RowId, StringComparison.Ordinal))
                    If row IsNot Nothing Then
                        row.Refuse(issue.Message)
                        If firstRow Is Nothing Then firstRow = row
                    Else
                        setMessages.Add(issue.Message)
                    End If
                End If
            Next
            If setMessages.Count > 0 Then
                SetBarMessage(setId, String.Join(" ", setMessages))
            End If
            If firstRow IsNot Nothing Then
                RevealRow(firstRow)
            End If
        End Sub

        Private Sub RevealRow(row As RowModel)
            If row Is Nothing Then Return
            If _scope.Reveal IsNot Nothing Then _scope.Reveal.Invoke(row.Id)
        End Sub

    End Class

    Friend NotInheritable Class DraftBarRowModel
        Implements INotifyPropertyChanged

        Private ReadOnly _draftSet As DraftSet
        Private ReadOnly _values As DraftValues
        Private ReadOnly _session As DraftSession
        Private ReadOnly _scope As RowScope
        Private _isShown As Boolean
        Private _pendingText As String = ""
        Private _message As String
        Private _isBusy As Boolean
        Private ReadOnly _commands As KitCommand()
        Private _commandHost As RowCommandStrip

        Friend Sub New(draftSet As DraftSet, values As DraftValues, session As DraftSession, scope As RowScope)
            _draftSet = draftSet
            _values = values
            _session = session
            _scope = scope

            Dim revertCaption As String = If(Not String.IsNullOrEmpty(draftSet.RevertCaption),
                                             draftSet.RevertCaption,
                                             If(scope.Host.Strings IsNot Nothing, scope.Host.Strings.RevertDraft, "Discard changes"))
            Dim revertCmd As New KitCommand(draftSet.Id & ".revert", revertCaption,
                                            Function(ctx)
                                                _session.Revert(_draftSet.Id)
                                                Return Task.CompletedTask
                                            End Function) With {
                .CanRun = Function(ctx) Not _isBusy
            }
            Dim applyCmd As New KitCommand(draftSet.Id & ".apply", draftSet.ApplyCaption,
                                           Async Function(ctx)
                                               Await _session.ApplyAsync(_draftSet.Id)
                                           End Function) With {
                .Rank = CommandRank.Primary,
                .Elevated = draftSet.Elevated,
                .CanRun = Function(ctx) Not _isBusy
            }
            _commands = New KitCommand() {revertCmd, applyCmd}
            Update()
        End Sub

        Public ReadOnly Property SetId As String
            Get
                Return _draftSet.Id
            End Get
        End Property

        Public ReadOnly Property IsShown As Boolean
            Get
                Return _isShown
            End Get
        End Property

        Public ReadOnly Property PendingText As String
            Get
                Return _pendingText
            End Get
        End Property

        Public Overrides Function ToString() As String
            Return If(Not String.IsNullOrWhiteSpace(_pendingText), _pendingText, If(SetId, ""))
        End Function

        Public ReadOnly Property Message As String
            Get
                Return _message
            End Get
        End Property

        Public ReadOnly Property IsBusy As Boolean
            Get
                Return _isBusy
            End Get
        End Property

        Public ReadOnly Property Commands As KitCommand()
            Get
                Return _commands
            End Get
        End Property

        Public ReadOnly Property CommandBarHost As Object
            Get
                If _commandHost Is Nothing Then
                    _commandHost = New RowCommandStrip(_commands, _scope.CommandContext, _scope.Host.Parts)
                End If
                Return _commandHost
            End Get
        End Property

        Friend Sub SetBusy(busy As Boolean)
            If _isBusy = busy Then Return
            _isBusy = busy
            RaiseChanged(NameOf(IsBusy))
            If _commandHost IsNot Nothing Then _commandHost.RefreshEnabled()
        End Sub

        Friend Sub SetMessage(message As String)
            If String.Equals(_message, message, StringComparison.Ordinal) Then Return
            _message = message
            RaiseChanged(NameOf(Message))
        End Sub

        Friend Sub Update()
            Dim shown As Boolean = _values.ChangedIds.Count > 0
            If shown <> _isShown Then
                _isShown = shown
                RaiseChanged(NameOf(IsShown))
            End If
            Dim text As String = ""
            If shown Then
                If _draftSet.PendingText IsNot Nothing Then
                    text = If(_draftSet.PendingText.Invoke(_values), "")
                Else
                    text = If(_scope.Host.Strings IsNot Nothing, _scope.Host.Strings.Pending, "Pending")
                End If
            End If
            If Not String.Equals(text, _pendingText, StringComparison.Ordinal) Then
                _pendingText = text
                RaiseChanged(NameOf(PendingText))
            End If
            If _commandHost IsNot Nothing Then _commandHost.RefreshEnabled()
        End Sub

        Private Sub RaiseChanged(name As String)
            RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(name))
        End Sub

        Public Event PropertyChanged As PropertyChangedEventHandler Implements INotifyPropertyChanged.PropertyChanged

    End Class

End Namespace
