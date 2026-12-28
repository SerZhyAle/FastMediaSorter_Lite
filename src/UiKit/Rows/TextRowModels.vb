Imports System.Collections.ObjectModel
Imports System.Globalization
Imports Sza.UiKit.Model

Namespace Rows

    Friend Class ChoiceRowModel
        Inherits ValueRowModel(Of String)

        Private _choice As ChoiceSetting
        Private _isDropDownOpen As Boolean
        Private _committing As Boolean
        Private _syncingChoices As Boolean

        Public Sub New(setting As ChoiceSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _choice = setting
            Me.Items = New ObservableCollection(Of ChoiceItem)()
            InitializeModel()
        End Sub

        Public ReadOnly Property Source As ChoiceSetting
            Get
                Return _choice
            End Get
        End Property

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As ChoiceSetting = TryCast(setting, ChoiceSetting)
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _choice) Then Return
            _choice = fresh
            MyBase.Rebind(fresh)
            RaiseChanged(NameOf(Source))
        End Sub

        Public ReadOnly Property Items As ObservableCollection(Of ChoiceItem)

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Stacked
            End Get
        End Property

        Public Property IsDropDownOpen As Boolean
            Get
                Return _isDropDownOpen
            End Get
            Set(value As Boolean)
                If _isDropDownOpen = value Then Return
                _isDropDownOpen = value
                IsEditing = value
                RaiseChanged(NameOf(IsDropDownOpen))
            End Set
        End Property

        Public Property SelectedId As String
            Get
                If Value Is Nothing Then Return Nothing
                For Each item As ChoiceItem In Items
                    If String.Equals(item.Id, Value, StringComparison.Ordinal) Then Return Value
                Next
                Return Nothing
            End Get
            Set(value As String)
                If _committing OrElse _syncingChoices Then Return
                If String.Equals(value, Me.Value, StringComparison.Ordinal) Then Return
                If value Is Nothing OrElse Not HasSelectableChoice(value) Then
                    RaiseChanged(NameOf(SelectedId))
                    Return
                End If
                _committing = True
                Try
                    Commit(value)
                Finally
                    _committing = False
                End Try
            End Set
        End Property

        Protected Overrides Sub ReadValue()
            SyncChoices()
            MyBase.ReadValue()
        End Sub

        Protected Overrides Sub OnValueChanged()
            RaiseChanged(NameOf(SelectedId))
        End Sub

        Protected Overrides Sub OnRefused()
            ReadValue()
        End Sub

        Private Function HasSelectableChoice(id As String) As Boolean
            For Each item As ChoiceItem In Items
                If String.Equals(item.Id, id, StringComparison.Ordinal) Then Return item.IsEnabled
            Next
            Return False
        End Function

        Private Sub SyncChoices()
            Dim nextItems As ChoiceItem() = If(_choice.Choices IsNot Nothing, _choice.Choices.Invoke(), Nothing)
            If nextItems Is Nothing Then nextItems = Array.Empty(Of ChoiceItem)()

            Dim existingById As New Dictionary(Of String, ChoiceItem)(StringComparer.Ordinal)
            For Each item As ChoiceItem In Items
                If item IsNot Nothing AndAlso item.Id IsNot Nothing AndAlso Not existingById.ContainsKey(item.Id) Then
                    existingById(item.Id) = item
                End If
            Next

            Dim merged As New List(Of ChoiceItem)(nextItems.Length)
            For Each candidate As ChoiceItem In nextItems
                If candidate Is Nothing Then Continue For
                Dim prev As ChoiceItem = Nothing
                If candidate.Id IsNot Nothing AndAlso existingById.TryGetValue(candidate.Id, prev) AndAlso
                   String.Equals(prev.Text, candidate.Text, StringComparison.Ordinal) AndAlso
                   String.Equals(prev.Description, candidate.Description, StringComparison.Ordinal) AndAlso
                   String.Equals(prev.Image, candidate.Image, StringComparison.Ordinal) AndAlso
                   String.Equals(prev.AutomationId, candidate.AutomationId, StringComparison.Ordinal) AndAlso
                   prev.IsEnabled = candidate.IsEnabled Then
                    merged.Add(prev)
                Else
                    merged.Add(candidate)
                End If
            Next

            _syncingChoices = True
            Try
                For i As Integer = Items.Count - 1 To 0 Step -1
                    If Not merged.Contains(Items(i)) Then Items.RemoveAt(i)
                Next
                For i As Integer = 0 To merged.Count - 1
                    Dim target As ChoiceItem = merged(i)
                    If i < Items.Count AndAlso Object.ReferenceEquals(Items(i), target) Then Continue For
                    Dim idx As Integer = Items.IndexOf(target)
                    If idx >= 0 Then
                        Items.Move(idx, i)
                    Else
                        Items.Insert(i, target)
                    End If
                Next
            Finally
                _syncingChoices = False
            End Try
        End Sub

    End Class

    Friend NotInheritable Class RadioOptionModel
        Implements System.ComponentModel.INotifyPropertyChanged

        Private ReadOnly _owner As RadioRowModel
        Private ReadOnly _item As ChoiceItem

        Friend Sub New(owner As RadioRowModel, item As ChoiceItem)
            _owner = owner
            _item = item
        End Sub

        Friend ReadOnly Property Item As ChoiceItem
            Get
                Return _item
            End Get
        End Property

        Public ReadOnly Property Id As String
            Get
                Return _item.Id
            End Get
        End Property

        Public ReadOnly Property AutomationId As String
            Get
                Return If(Not String.IsNullOrEmpty(_item.AutomationId), _item.AutomationId, _item.Id)
            End Get
        End Property

        Public ReadOnly Property Text As String
            Get
                Return _item.Text
            End Get
        End Property

        Public ReadOnly Property Description As String
            Get
                Return If(_item.Description, "")
            End Get
        End Property

        Public ReadOnly Property IsEnabled As Boolean
            Get
                Return _item.IsEnabled
            End Get
        End Property

        Public ReadOnly Property GroupName As String
            Get
                Return _owner.Id
            End Get
        End Property

        Public Property IsSelected As Boolean
            Get
                Return String.Equals(_owner.SelectedId, _item.Id, StringComparison.Ordinal)
            End Get
            Set(value As Boolean)
                If value AndAlso _item.IsEnabled Then
                    _owner.SelectedId = _item.Id
                End If
            End Set
        End Property

        Friend Sub NotifySelection()
            RaiseEvent PropertyChanged(Me, New System.ComponentModel.PropertyChangedEventArgs(NameOf(IsSelected)))
        End Sub

        Public Overrides Function ToString() As String
            Dim plain As String = Host.KitBidi.Plain(_item.Text)
            Return If(Not String.IsNullOrWhiteSpace(plain), plain, If(_item.Id, ""))
        End Function

        Public Event PropertyChanged As System.ComponentModel.PropertyChangedEventHandler _
            Implements System.ComponentModel.INotifyPropertyChanged.PropertyChanged
    End Class

    Friend NotInheritable Class RadioRowModel
        Inherits ChoiceRowModel

        Public Sub New(setting As ChoiceSetting, scope As RowScope)
            MyBase.New(setting, scope)
            RebuildRadioOptions()
        End Sub

        Public ReadOnly Property RadioOptions As New ObservableCollection(Of RadioOptionModel)()

        Protected Overrides Sub ReadValue()
            MyBase.ReadValue()
            If RadioOptions IsNot Nothing Then
                RebuildRadioOptions()
            End If
        End Sub

        Protected Overrides Sub OnValueChanged()
            MyBase.OnValueChanged()
            If RadioOptions IsNot Nothing Then
                For Each opt As RadioOptionModel In RadioOptions
                    opt.NotifySelection()
                Next
            End If
        End Sub

        Private Sub RebuildRadioOptions()
            Dim existing As New Dictionary(Of String, RadioOptionModel)(StringComparer.Ordinal)
            For Each opt As RadioOptionModel In RadioOptions
                If Not existing.ContainsKey(opt.Id) Then existing(opt.Id) = opt
            Next

            Dim nextList As New List(Of RadioOptionModel)()
            For Each item As ChoiceItem In Items
                Dim opt As RadioOptionModel = Nothing
                If existing.TryGetValue(item.Id, opt) AndAlso Object.ReferenceEquals(opt.Item, item) Then
                    nextList.Add(opt)
                Else
                    nextList.Add(New RadioOptionModel(Me, item))
                End If
            Next

            For i As Integer = RadioOptions.Count - 1 To 0 Step -1
                If Not nextList.Contains(RadioOptions(i)) Then RadioOptions.RemoveAt(i)
            Next
            For i As Integer = 0 To nextList.Count - 1
                Dim target As RadioOptionModel = nextList(i)
                If i < RadioOptions.Count AndAlso Object.ReferenceEquals(RadioOptions(i), target) Then Continue For
                Dim idx As Integer = RadioOptions.IndexOf(target)
                If idx >= 0 Then
                    RadioOptions.Move(idx, i)
                Else
                    RadioOptions.Insert(i, target)
                End If
            Next
            For Each opt As RadioOptionModel In RadioOptions
                opt.NotifySelection()
            Next
        End Sub

    End Class

    Friend NotInheritable Class TextRowModel
        Inherits ValueRowModel(Of String)
        Implements IEditCommit

        Private _source As TextSetting
        Private _text As String = ""

        Public Sub New(setting As TextSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _source = setting
            InitializeModel()
        End Sub

        Public ReadOnly Property Source As TextSetting
            Get
                Return _source
            End Get
        End Property

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As TextSetting = TryCast(setting, TextSetting)
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _source) Then Return
            _source = fresh
            MyBase.Rebind(fresh)
            RaiseChanged(NameOf(Source))
            RaiseChanged(NameOf(IsMultiLine))
        End Sub

        Public ReadOnly Property IsMultiLine As Boolean
            Get
                Return Source.Lines > 1
            End Get
        End Property

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Stacked
            End Get
        End Property

        ''' <summary>The text in the box. Typing changes it and marks the row as being edited; nothing is stored.</summary>
        Public Property Text As String
            Get
                Return _text
            End Get
            Set(value As String)
                Dim typed As String = If(value, "")
                If String.Equals(_text, typed, StringComparison.Ordinal) Then Return
                _text = typed
                RaiseChanged(NameOf(Text))
                IsEditing = Not String.Equals(_text, If(Me.Value, ""), StringComparison.Ordinal)
            End Set
        End Property

        Protected Overrides Sub OnValueChanged()
            _text = If(Me.Value, "")
            RaiseChanged(NameOf(Text))
            IsEditing = False
        End Sub

        Public Sub CommitEdit() Implements IEditCommit.CommitEdit
            If IsEditing Then Commit(_text)
        End Sub

        Public Sub CancelEdit() Implements IEditCommit.CancelEdit
            ClearRefusal()
            ReadValue()
        End Sub

    End Class

    Friend NotInheritable Class SliderRowModel
        Inherits ValueRowModel(Of Integer)
        Implements IEditCommit

        Private _source As SliderSetting
        Private _position As Double
        Private _notifyingFromModel As Boolean

        Public Sub New(setting As SliderSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _source = setting
            InitializeModel()
        End Sub

        Friend ReadOnly Property IsNotifyingFromModel As Boolean
            Get
                Return _notifyingFromModel
            End Get
        End Property

        Public ReadOnly Property Source As SliderSetting
            Get
                Return _source
            End Get
        End Property

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As SliderSetting = TryCast(setting, SliderSetting)
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _source) Then Return
            _source = fresh
            MyBase.Rebind(fresh)
            RaiseChanged(NameOf(Source))
            RaiseChanged(NameOf(LargeChange))
        End Sub

        Public ReadOnly Property LargeChange As Double
            Get
                If Source.TickEvery > 0 Then Return Source.TickEvery
                Dim span As Integer = Math.Max(1, Source.Maximum - Source.Minimum)
                Return Math.Max(1, span \ 10)
            End Get
        End Property

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Stacked
            End Get
        End Property

        Public Property Position As Double
            Get
                Return _position
            End Get
            Set(value As Double)
                If Math.Abs(_position - value) < 0.0001 Then Return
                _position = value
                Dim rounded As Integer = CInt(Math.Round(_position))
                If Source.Live Then
                    RaisePositionChanged()
                    If Coerce(rounded) <> Me.Value Then
                        Commit(rounded)
                    Else
                        OnValueChanged()
                    End If
                Else
                    IsEditing = (rounded <> Me.Value)
                    RaisePositionChanged()
                End If
            End Set
        End Property

        Public ReadOnly Property PositionText As String
            Get
                Dim v As Integer = CInt(Math.Round(_position))
                If Source.ValueText IsNot Nothing Then Return Source.ValueText.Invoke(v)
                Dim culture As CultureInfo = If(Scope.Host.UiCulture, CultureInfo.InvariantCulture)
                Return v.ToString(culture)
            End Get
        End Property

        Protected Overrides Function Coerce(value As Integer) As Integer
            Return Math.Max(Source.Minimum, Math.Min(Source.Maximum, value))
        End Function

        Protected Overrides Sub OnValueChanged()
            _position = Me.Value
            IsEditing = False
            RaisePositionChanged()
        End Sub

        Private Sub RaisePositionChanged()
            _notifyingFromModel = True
            Try
                RaiseChanged(NameOf(Position))
                RaiseChanged(NameOf(PositionText))
            Finally
                _notifyingFromModel = False
            End Try
        End Sub

        Public Sub CommitEdit() Implements IEditCommit.CommitEdit
            Dim rounded As Integer = CInt(Math.Round(_position))
            If Not IsEditing AndAlso Coerce(rounded) = Me.Value Then Return
            Commit(rounded)
        End Sub

        Public Sub CancelEdit() Implements IEditCommit.CancelEdit
            ClearRefusal()
            OnValueChanged()
        End Sub

    End Class

End Namespace
