Imports System.Collections.ObjectModel
Imports System.ComponentModel
Imports System.Diagnostics
Imports System.Threading.Tasks
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Rows

    Friend NotInheritable Class ChoiceTableColumnModel
        Implements INotifyPropertyChanged

        Private _heading As String
        Private _accessibleLabel As String
        Private _automationId As String
        Private _index As Integer

        Friend Sub New(id As String, heading As String, accessibleLabel As String, index As Integer, Optional automationId As String = Nothing)
            Me.Id = id
            _heading = If(heading, "")
            _accessibleLabel = If(accessibleLabel, "")
            _automationId = If(automationId, "")
            _index = index
        End Sub

        Public ReadOnly Property Id As String

        Public ReadOnly Property Heading As String
            Get
                Return _heading
            End Get
        End Property

        Public ReadOnly Property AccessibleLabel As String
            Get
                Return _accessibleLabel
            End Get
        End Property

        Public ReadOnly Property AutomationId As String
            Get
                Return _automationId
            End Get
        End Property

        Public ReadOnly Property Index As Integer
            Get
                Return _index
            End Get
        End Property

        Friend Function Update(heading As String, accessibleLabel As String, index As Integer, Optional automationId As String = Nothing) As Boolean
            Dim changed As Boolean = False
            Dim h As String = If(heading, "")
            If Not String.Equals(_heading, h, StringComparison.Ordinal) Then
                _heading = h
                RaiseChanged(NameOf(Me.Heading))
            End If
            Dim autoId As String = If(automationId, "")
            If Not String.Equals(_automationId, autoId, StringComparison.Ordinal) Then
                _automationId = autoId
                RaiseChanged(NameOf(Me.AutomationId))
            End If
            Dim spoken As String = If(accessibleLabel, "")
            If Not String.Equals(_accessibleLabel, spoken, StringComparison.Ordinal) Then
                _accessibleLabel = spoken
                RaiseChanged(NameOf(Me.AccessibleLabel))
                changed = True
            End If
            If _index <> index Then
                _index = index
                RaiseChanged(NameOf(Me.Index))
            End If
            Return changed
        End Function

        Private Sub RaiseChanged(name As String)
            RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(name))
        End Sub

        Public Event PropertyChanged As PropertyChangedEventHandler Implements INotifyPropertyChanged.PropertyChanged

    End Class

    Friend NotInheritable Class ChoiceTableCellModel
        Implements INotifyPropertyChanged

        Private _columnIndex As Integer
        Private _isOffered As Boolean
        Private _isTabStopCell As Boolean
        Private _automationId As String = ""
        Private _accessibleName As String = ""
        Private _helpText As String = ""

        Friend Sub New(owner As ChoiceTableLineModel, column As ChoiceTableColumnModel, offered As Boolean)
            Me.Owner = owner
            Me.ColumnId = column.Id
            Me.GroupName = owner.RadioGroupName
            _automationId = ComputeAutomationId(owner, column.Id)
            Update(column, offered)
        End Sub

        Public ReadOnly Property Owner As ChoiceTableLineModel
        Public ReadOnly Property ColumnId As String
        Public ReadOnly Property GroupName As String

        Public ReadOnly Property AutomationId As String
            Get
                Return _automationId
            End Get
        End Property

        Private Shared Function ComputeAutomationId(owner As ChoiceTableLineModel, columnId As String) As String
            If Not String.IsNullOrEmpty(owner.CellIdPrefix) Then
                Return owner.CellIdPrefix & "." & columnId
            End If
            Return owner.OwnerTableId & "." & owner.Key & "." & columnId
        End Function

        Public ReadOnly Property ColumnIndex As Integer
            Get
                Return _columnIndex
            End Get
        End Property

        Public ReadOnly Property IsOffered As Boolean
            Get
                Return _isOffered
            End Get
        End Property

        Public Property IsTabStopCell As Boolean
            Get
                Return _isTabStopCell
            End Get
            Friend Set(value As Boolean)
                If _isTabStopCell = value Then Return
                _isTabStopCell = value
                RaiseChanged(NameOf(IsTabStopCell))
            End Set
        End Property

        Public ReadOnly Property AccessibleName As String
            Get
                Return _accessibleName
            End Get
        End Property

        Public ReadOnly Property HelpText As String
            Get
                Return _helpText
            End Get
        End Property

        Public Property IsSelected As Boolean
            Get
                Return _isOffered AndAlso String.Equals(Owner.SelectedColumnId, ColumnId, StringComparison.Ordinal)
            End Get
            Set(value As Boolean)
                If value AndAlso _isOffered Then
                    Owner.RequestSelect(ColumnId)
                End If
            End Set
        End Property

        Friend Sub Update(column As ChoiceTableColumnModel, offered As Boolean)
            Dim nextAutoId As String = ComputeAutomationId(Owner, column.Id)
            If Not String.Equals(_automationId, nextAutoId, StringComparison.Ordinal) Then
                _automationId = nextAutoId
                RaiseChanged(NameOf(AutomationId))
            End If
            If _columnIndex <> column.Index Then
                _columnIndex = column.Index
                RaiseChanged(NameOf(ColumnIndex))
            End If
            If _isOffered <> offered Then
                _isOffered = offered
                RaiseChanged(NameOf(IsOffered))
            End If
            Dim nextName As String = FormatAccessibleName(Owner.PlainCaption, column.AccessibleLabel)
            If Not String.Equals(_accessibleName, nextName, StringComparison.Ordinal) Then
                _accessibleName = nextName
                RaiseChanged(NameOf(AccessibleName))
            End If
            Dim nextHelp As String = If(Owner.Description, "")
            If Not String.Equals(_helpText, nextHelp, StringComparison.Ordinal) Then
                _helpText = nextHelp
                RaiseChanged(NameOf(HelpText))
            End If
            NotifySelection()
        End Sub

        Friend Sub NotifySelection()
            RaiseChanged(NameOf(IsSelected))
        End Sub

        Private Shared Function FormatAccessibleName(caption As String, levelWord As String) As String
            Dim c As String = If(caption, "").Trim()
            Dim w As String = If(levelWord, "").Trim()
            If c.Length = 0 Then Return w
            If w.Length = 0 Then Return c
            Return c & ", " & w
        End Function

        Private Sub RaiseChanged(name As String)
            RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(name))
        End Sub

        Public Event PropertyChanged As PropertyChangedEventHandler Implements INotifyPropertyChanged.PropertyChanged

    End Class

    Friend NotInheritable Class ChoiceTableLineModel
        Implements INotifyPropertyChanged

        Private ReadOnly _ownerTable As ChoiceTableRowModel
        Private _caption As String = ""
        Private _plainCaption As String = ""
        Private _description As String = ""
        Private _badge As String = ""
        Private _badgeTone As Tone = Tone.Warning
        Private _selectable As Boolean = True
        Private _isLineEnabled As Boolean = True
        Private _selectedColumnId As String
        Private _focusedColumnId As String
        Private _automationId As String = ""
        Private _cellIdPrefix As String = ""

        Friend Sub New(ownerTable As ChoiceTableRowModel, key As String, isGroup As Boolean, groupId As String, rowId As String, instanceKey As String)
            _ownerTable = ownerTable
            Me.Key = key
            Me.IsGroup = isGroup
            Me.GroupId = groupId
            Me.RowId = rowId
            Me.OwnerTableId = ownerTable.Id
            Me.RadioGroupName = instanceKey & "." & key
            Me.Cells = New ObservableCollection(Of ChoiceTableCellModel)()
        End Sub

        Public ReadOnly Property Key As String
        Public ReadOnly Property IsGroup As Boolean
        Public ReadOnly Property GroupId As String
        Public ReadOnly Property RowId As String
        Public ReadOnly Property OwnerTableId As String
        Public ReadOnly Property RadioGroupName As String
        Public ReadOnly Property Cells As ObservableCollection(Of ChoiceTableCellModel)

        Public ReadOnly Property Caption As String
            Get
                Return _caption
            End Get
        End Property

        Public ReadOnly Property PlainCaption As String
            Get
                Return _plainCaption
            End Get
        End Property

        Public ReadOnly Property Description As String
            Get
                Return _description
            End Get
        End Property

        Public ReadOnly Property Badge As String
            Get
                Return _badge
            End Get
        End Property

        Public ReadOnly Property BadgeTone As Tone
            Get
                Return _badgeTone
            End Get
        End Property

        Public ReadOnly Property Selectable As Boolean
            Get
                Return _selectable
            End Get
        End Property

        Public ReadOnly Property IsLineEnabled As Boolean
            Get
                Return _isLineEnabled
            End Get
        End Property

        Public ReadOnly Property SelectedColumnId As String
            Get
                Return _selectedColumnId
            End Get
        End Property

        Public ReadOnly Property AutomationId As String
            Get
                Return _automationId
            End Get
        End Property

        Friend ReadOnly Property CellIdPrefix As String
            Get
                Return _cellIdPrefix
            End Get
        End Property

        Friend Sub UpdateFrom(caption As String, description As String, badge As String, badgeTone As Tone,
                              selectable As Boolean, enabled As Boolean, selectedColumnId As String,
                              unavailable As String(), columns As IReadOnlyList(Of ChoiceTableColumnModel),
                              Optional automationId As String = Nothing, Optional cellIdPrefix As String = Nothing)
            Dim nextAutoId As String = If(automationId, "")
            If Not String.Equals(_automationId, nextAutoId, StringComparison.Ordinal) Then
                _automationId = nextAutoId
                RaiseChanged(NameOf(Me.AutomationId))
            End If
            _cellIdPrefix = If(cellIdPrefix, "")
            Dim cap As String = If(caption, "")
            If Not String.Equals(_caption, cap, StringComparison.Ordinal) Then
                _caption = cap
                _plainCaption = KitBidi.Plain(KitText.PlainText(cap))
                RaiseChanged(NameOf(Me.Caption))
                RaiseChanged(NameOf(PlainCaption))
            End If
            Dim desc As String = If(description, "")
            If Not String.Equals(_description, desc, StringComparison.Ordinal) Then
                _description = desc
                RaiseChanged(NameOf(Me.Description))
            End If
            Dim b As String = If(badge, "")
            If Not String.Equals(_badge, b, StringComparison.Ordinal) Then
                _badge = b
                RaiseChanged(NameOf(Me.Badge))
            End If
            If _badgeTone <> badgeTone Then
                _badgeTone = badgeTone
                RaiseChanged(NameOf(Me.BadgeTone))
            End If
            If _selectable <> selectable Then
                _selectable = selectable
                RaiseChanged(NameOf(Me.Selectable))
            End If
            If _isLineEnabled <> enabled Then
                _isLineEnabled = enabled
                RaiseChanged(NameOf(IsLineEnabled))
            End If
            Dim sel As String = If(String.IsNullOrEmpty(selectedColumnId), Nothing, selectedColumnId)
            If Not String.Equals(_selectedColumnId, sel, StringComparison.Ordinal) Then
                _selectedColumnId = sel
                RaiseChanged(NameOf(Me.SelectedColumnId))
            End If

            Dim blocked As HashSet(Of String) = Nothing
            If unavailable IsNot Nothing AndAlso unavailable.Length > 0 Then
                blocked = New HashSet(Of String)(StringComparer.Ordinal)
                For Each colId As String In unavailable
                    If Not String.IsNullOrEmpty(colId) Then blocked.Add(colId)
                Next
            End If

            SyncCells(columns, blocked)
            UpdateTabStops()
        End Sub

        Friend Sub NotifyCellsSelection()
            For Each cell As ChoiceTableCellModel In Cells
                cell.NotifySelection()
            Next
            UpdateTabStops()
        End Sub

        Friend Sub SetTabStop(columnId As String)
            If String.IsNullOrEmpty(columnId) Then Return
            _focusedColumnId = columnId
            UpdateTabStops()
        End Sub

        Friend Sub RequestSelect(columnId As String)
            _ownerTable.RequestSelect(Me, columnId)
        End Sub

        Private Sub SyncCells(columns As IReadOnlyList(Of ChoiceTableColumnModel), blocked As HashSet(Of String))
            Dim existingById As New Dictionary(Of String, ChoiceTableCellModel)(StringComparer.Ordinal)
            For Each c As ChoiceTableCellModel In Cells
                If Not existingById.ContainsKey(c.ColumnId) Then existingById(c.ColumnId) = c
            Next

            Dim desired As New List(Of ChoiceTableCellModel)(columns.Count)
            For Each col As ChoiceTableColumnModel In columns
                Dim offered As Boolean = _selectable AndAlso (blocked Is Nothing OrElse Not blocked.Contains(col.Id))
                Dim existing As ChoiceTableCellModel = Nothing
                If existingById.TryGetValue(col.Id, existing) Then
                    existing.Update(col, offered)
                    desired.Add(existing)
                    existingById.Remove(col.Id)
                Else
                    desired.Add(New ChoiceTableCellModel(Me, col, offered))
                End If
            Next

            For i As Integer = Cells.Count - 1 To 0 Step -1
                If Not desired.Contains(Cells(i)) Then
                    Cells.RemoveAt(i)
                End If
            Next
            For i As Integer = 0 To desired.Count - 1
                Dim target As ChoiceTableCellModel = desired(i)
                If i < Cells.Count AndAlso Object.ReferenceEquals(Cells(i), target) Then Continue For
                Dim oldIdx As Integer = Cells.IndexOf(target)
                If oldIdx >= 0 Then
                    Cells.Move(oldIdx, i)
                Else
                    Cells.Insert(i, target)
                End If
            Next
        End Sub

        Private Sub UpdateTabStops()
            Dim chosen As ChoiceTableCellModel = Nothing
            If Not String.IsNullOrEmpty(_focusedColumnId) Then
                For Each c As ChoiceTableCellModel In Cells
                    If c.IsOffered AndAlso String.Equals(c.ColumnId, _focusedColumnId, StringComparison.Ordinal) Then
                        chosen = c
                        Exit For
                    End If
                Next
            End If
            If chosen Is Nothing AndAlso Not String.IsNullOrEmpty(_selectedColumnId) Then
                For Each c As ChoiceTableCellModel In Cells
                    If c.IsOffered AndAlso String.Equals(c.ColumnId, _selectedColumnId, StringComparison.Ordinal) Then
                        chosen = c
                        Exit For
                    End If
                Next
            End If
            If chosen Is Nothing Then
                For Each c As ChoiceTableCellModel In Cells
                    If c.IsOffered Then
                        chosen = c
                        Exit For
                    End If
                Next
            End If

            For Each c As ChoiceTableCellModel In Cells
                c.IsTabStopCell = Object.ReferenceEquals(c, chosen)
            Next
        End Sub

        Private Sub RaiseChanged(name As String)
            RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(name))
        End Sub

        Public Event PropertyChanged As PropertyChangedEventHandler Implements INotifyPropertyChanged.PropertyChanged

    End Class

    Friend NotInheritable Class ChoiceTableRowModel
        Inherits RowModel

        Private _tableSetting As ChoiceTableSetting
        Private ReadOnly _instanceKey As String = Guid.NewGuid().ToString("N")
        Private _captionHeading As String = ""
        Private _captionHeadingAutomationId As String = ""
        Private _emptyText As String = ""
        Private _hasLines As Boolean
        Private _committing As Boolean

        Public Sub New(setting As ChoiceTableSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _tableSetting = setting
            Me.Columns = New ObservableCollection(Of ChoiceTableColumnModel)()
            Me.Lines = New ObservableCollection(Of ChoiceTableLineModel)()
            InitializeModel()
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Wide
            End Get
        End Property

        Public ReadOnly Property Columns As ObservableCollection(Of ChoiceTableColumnModel)
        Public ReadOnly Property Lines As ObservableCollection(Of ChoiceTableLineModel)

        Public ReadOnly Property CaptionHeading As String
            Get
                Return _captionHeading
            End Get
        End Property

        Public ReadOnly Property CaptionHeadingAutomationId As String
            Get
                Return _captionHeadingAutomationId
            End Get
        End Property

        Public ReadOnly Property EmptyText As String
            Get
                Return _emptyText
            End Get
        End Property

        Public ReadOnly Property HasLines As Boolean
            Get
                Return _hasLines
            End Get
        End Property

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As ChoiceTableSetting = TryCast(setting, ChoiceTableSetting)
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _tableSetting) Then Return
            _tableSetting = fresh
            Adopt(fresh)
        End Sub

        Protected Overrides Sub ReadValue()
            Dim data As ChoiceTableData = If(_tableSetting.Read IsNot Nothing, _tableSetting.Read.Invoke(), Nothing)
            Dim capHeading As String = If(data IsNot Nothing AndAlso data.CaptionHeading IsNot Nothing, data.CaptionHeading, "")
            If Not String.Equals(_captionHeading, capHeading, StringComparison.Ordinal) Then
                _captionHeading = capHeading
                RaiseChanged(NameOf(CaptionHeading))
            End If
            Dim capHeadingAutoId As String = If(data IsNot Nothing AndAlso data.CaptionHeadingAutomationId IsNot Nothing, data.CaptionHeadingAutomationId, "")
            If Not String.Equals(_captionHeadingAutomationId, capHeadingAutoId, StringComparison.Ordinal) Then
                _captionHeadingAutomationId = capHeadingAutoId
                RaiseChanged(NameOf(CaptionHeadingAutomationId))
            End If
            Dim empty As String = If(data IsNot Nothing AndAlso data.EmptyText IsNot Nothing, data.EmptyText, "")
            If Not String.Equals(_emptyText, empty, StringComparison.Ordinal) Then
                _emptyText = empty
                RaiseChanged(NameOf(EmptyText))
            End If

            SyncColumns(If(data IsNot Nothing, data.Columns, Nothing))
            SyncLines(If(data IsNot Nothing, data.Groups, Nothing))

            Dim anyLines As Boolean = Lines.Count > 0
            If _hasLines <> anyLines Then
                _hasLines = anyLines
                RaiseChanged(NameOf(HasLines))
            End If
        End Sub

        Friend Sub RequestSelect(line As ChoiceTableLineModel, columnId As String)
            If line Is Nothing Then Return
            If _committing OrElse Not IsEnabled OrElse Not line.IsLineEnabled OrElse _tableSetting.SelectCell Is Nothing Then
                line.NotifyCellsSelection()
                Return
            End If
            If String.Equals(line.SelectedColumnId, columnId, StringComparison.Ordinal) Then Return
            Dim offered As Boolean = False
            For Each c As ChoiceTableCellModel In line.Cells
                If c.IsOffered AndAlso String.Equals(c.ColumnId, columnId, StringComparison.Ordinal) Then
                    offered = True
                    Exit For
                End If
            Next
            If Not offered Then
                line.NotifyCellsSelection()
                Return
            End If

            _committing = True
            Try
                Dim sel As New ChoiceTableSelection(line.IsGroup, line.GroupId, If(line.IsGroup, Nothing, line.RowId), columnId, Scope.Session)
                Dim pending As Task = _tableSetting.SelectCell.Invoke(sel)
                If pending Is Nothing OrElse pending.IsCompleted Then
                    HandleSelectCompletion(pending, line)
                    Return
                End If
                Dim disp As System.Windows.Threading.Dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher
                pending.ContinueWith(
                    Sub(doneTask)
                        Dim apply As Action = Sub() HandleSelectCompletion(doneTask, line)
                        If disp.CheckAccess() Then
                            apply()
                        Else
                            disp.BeginInvoke(apply)
                        End If
                    End Sub,
                    TaskScheduler.Default)
            Catch ex As OperationCanceledException
                _committing = False
                ReadValue()
                line.NotifyCellsSelection()
                Scope.Reevaluate?.Invoke()
            Catch ex As Exception
                Trace.TraceWarning("ChoiceTableSetting.SelectCell failed for {0}: {1}", Id, ex.GetType().Name)
                Refuse(If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.CommandFailed, "Failed"))
                _committing = False
                ReadValue()
                line.NotifyCellsSelection()
                Scope.Reevaluate?.Invoke()
            End Try
        End Sub

        Private Sub HandleSelectCompletion(completed As Task, line As ChoiceTableLineModel)
            If completed IsNot Nothing Then
                If completed.IsCanceled Then
                    _committing = False
                    ReadValue()
                    line.NotifyCellsSelection()
                    Scope.Reevaluate?.Invoke()
                    Return
                End If
                If completed.IsFaulted Then
                    Dim inner As Exception = completed.Exception?.InnerException
                    If TypeOf inner Is OperationCanceledException Then
                        _committing = False
                        ReadValue()
                        line.NotifyCellsSelection()
                        Scope.Reevaluate?.Invoke()
                        Return
                    End If
                    Dim faultType As String = If(inner IsNot Nothing, inner.GetType().Name, completed.Exception.GetType().Name)
                    Trace.TraceWarning("ChoiceTableSetting.SelectCell failed for {0}: {1}", Id, faultType)
                    Refuse(If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.CommandFailed, "Failed"))
                    _committing = False
                    ReadValue()
                    line.NotifyCellsSelection()
                    Scope.Reevaluate?.Invoke()
                    Return
                End If
            End If
            ClearRefusal()
            _committing = False
            ReadValue()
            line.NotifyCellsSelection()
            Scope.AfterCommit?.Invoke(Id)
            Scope.Reevaluate?.Invoke()
        End Sub

        Private Sub SyncColumns(sourceColumns As ChoiceTableColumn())
            Dim existingById As New Dictionary(Of String, ChoiceTableColumnModel)(StringComparer.Ordinal)
            For Each c As ChoiceTableColumnModel In Columns
                If Not existingById.ContainsKey(c.Id) Then existingById(c.Id) = c
            Next

            Dim desired As New List(Of ChoiceTableColumnModel)()
            Dim seenIds As New HashSet(Of String)(StringComparer.Ordinal)
            If sourceColumns IsNot Nothing Then
                For i As Integer = 0 To sourceColumns.Length - 1
                    Dim col As ChoiceTableColumn = sourceColumns(i)
                    If col Is Nothing OrElse Not seenIds.Add(col.Id) Then Continue For
                    Dim idx As Integer = desired.Count
                    Dim existing As ChoiceTableColumnModel = Nothing
                    If existingById.TryGetValue(col.Id, existing) Then
                        existing.Update(col.Heading, col.AccessibleLabel, idx, col.AutomationId)
                        desired.Add(existing)
                        existingById.Remove(col.Id)
                    Else
                        desired.Add(New ChoiceTableColumnModel(col.Id, col.Heading, col.AccessibleLabel, idx, col.AutomationId))
                    End If
                Next
            End If

            For i As Integer = Columns.Count - 1 To 0 Step -1
                If Not desired.Contains(Columns(i)) Then
                    Columns.RemoveAt(i)
                End If
            Next
            For i As Integer = 0 To desired.Count - 1
                Dim target As ChoiceTableColumnModel = desired(i)
                If i < Columns.Count AndAlso Object.ReferenceEquals(Columns(i), target) Then Continue For
                Dim oldIdx As Integer = Columns.IndexOf(target)
                If oldIdx >= 0 Then
                    Columns.Move(oldIdx, i)
                Else
                    Columns.Insert(i, target)
                End If
            Next
        End Sub

        Private Sub SyncLines(groups As ChoiceTableGroup())
            Dim existingByKey As New Dictionary(Of String, ChoiceTableLineModel)(StringComparer.Ordinal)
            For Each l As ChoiceTableLineModel In Lines
                If Not existingByKey.ContainsKey(l.Key) Then existingByKey(l.Key) = l
            Next

            Dim desired As New List(Of ChoiceTableLineModel)()
            Dim usedKeys As New HashSet(Of String)(StringComparer.Ordinal)

            If groups IsNot Nothing Then
                For Each grp As ChoiceTableGroup In groups
                    If grp Is Nothing Then Continue For
                    Dim showHeading As Boolean = Not String.IsNullOrWhiteSpace(grp.Caption) OrElse grp.Selectable
                    If showHeading Then
                        Dim gKey As String = UniqueKey("G:" & grp.Id, usedKeys)
                        Dim line As ChoiceTableLineModel = TakeOrCreateLine(existingByKey, gKey, isGroup:=True, grp.Id, Nothing)
                        line.UpdateFrom(grp.Caption, grp.Description, grp.Badge, grp.BadgeTone, grp.Selectable, grp.IsEnabled, grp.SelectedColumnId, grp.UnavailableColumns, Columns, grp.AutomationId, grp.CellIdPrefix)
                        desired.Add(line)
                    End If

                    If grp.Rows IsNot Nothing Then
                        For Each row As ChoiceTableRow In grp.Rows
                            If row Is Nothing Then Continue For
                            Dim rKey As String = UniqueKey("R:" & row.Id, usedKeys)
                            Dim line As ChoiceTableLineModel = TakeOrCreateLine(existingByKey, rKey, isGroup:=False, grp.Id, row.Id)
                            line.UpdateFrom(row.Caption, row.Description, row.Badge, row.BadgeTone, selectable:=True, row.IsEnabled, row.SelectedColumnId, row.UnavailableColumns, Columns, row.AutomationId, row.CellIdPrefix)
                            desired.Add(line)
                        Next
                    End If
                Next
            End If

            For i As Integer = Lines.Count - 1 To 0 Step -1
                If Not desired.Contains(Lines(i)) Then
                    Lines.RemoveAt(i)
                End If
            Next
            For i As Integer = 0 To desired.Count - 1
                Dim target As ChoiceTableLineModel = desired(i)
                If i < Lines.Count AndAlso Object.ReferenceEquals(Lines(i), target) Then Continue For
                Dim oldIdx As Integer = Lines.IndexOf(target)
                If oldIdx >= 0 Then
                    Lines.Move(oldIdx, i)
                Else
                    Lines.Insert(i, target)
                End If
            Next
        End Sub

        Private Function TakeOrCreateLine(existingByKey As Dictionary(Of String, ChoiceTableLineModel),
                                          key As String, isGroup As Boolean, groupId As String, rowId As String) As ChoiceTableLineModel
            Dim existing As ChoiceTableLineModel = Nothing
            If existingByKey.TryGetValue(key, existing) AndAlso existing.IsGroup = isGroup Then
                existingByKey.Remove(key)
                Return existing
            End If
            Return New ChoiceTableLineModel(Me, key, isGroup, groupId, rowId, _instanceKey)
        End Function

        Private Shared Function UniqueKey(baseKey As String, used As HashSet(Of String)) As String
            If used.Add(baseKey) Then Return baseKey
            Dim suffix As Integer = 2
            Do
                Dim candidate As String = baseKey & "#" & suffix.ToString(Globalization.CultureInfo.InvariantCulture)
                If used.Add(candidate) Then Return candidate
                suffix += 1
            Loop
        End Function

    End Class

End Namespace
