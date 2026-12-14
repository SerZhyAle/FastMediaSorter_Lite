Imports System.Globalization
Imports Sza.UiKit.Model

Namespace Rows

    Friend NotInheritable Class NumberRowModel
        Inherits ValueRowModel(Of Integer)
        Implements IEditCommit

        Private _source As NumberSetting
        Private _edited As Decimal?

        Public Sub New(setting As NumberSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _source = setting
            InitializeModel()
        End Sub

        Public ReadOnly Property Source As NumberSetting
            Get
                Return _source
            End Get
        End Property

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As NumberSetting = TryCast(setting, NumberSetting)
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _source) Then Return
            _source = fresh
            MyBase.Rebind(fresh)
            RaiseChanged(NameOf(Source))
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Stacked
            End Get
        End Property

        Public Property Edited As Decimal?
            Get
                Return _edited
            End Get
            Set(value As Decimal?)
                If Nullable.Equals(_edited, value) Then Return
                _edited = value
                RaiseChanged(NameOf(Edited))
                IsEditing = Not (_edited.HasValue AndAlso _edited.Value = Me.Value)
            End Set
        End Property

        Protected Overrides Sub OnValueChanged()
            _edited = Me.Value
            RaiseChanged(NameOf(Edited))
            IsEditing = False
        End Sub

        Protected Overrides Function Coerce(value As Integer) As Integer
            Return Math.Max(Source.Minimum, Math.Min(Source.Maximum, value))
        End Function

        Public Sub CommitEdit() Implements IEditCommit.CommitEdit
            If Not IsEditing Then Return
            If _edited.HasValue Then Commit(CInt(Math.Round(_edited.Value, MidpointRounding.AwayFromZero))) Else CancelEdit()
        End Sub

        Public Sub CancelEdit() Implements IEditCommit.CancelEdit
            ClearRefusal()
            OnValueChanged()
        End Sub

    End Class

    Friend NotInheritable Class DecimalRowModel
        Inherits ValueRowModel(Of Decimal)
        Implements IEditCommit

        Private _source As DecimalSetting
        Private _edited As Decimal?

        Public Sub New(setting As DecimalSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _source = setting
            InitializeModel()
        End Sub

        Public ReadOnly Property Source As DecimalSetting
            Get
                Return _source
            End Get
        End Property

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As DecimalSetting = TryCast(setting, DecimalSetting)
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _source) Then Return
            _source = fresh
            MyBase.Rebind(fresh)
            RaiseChanged(NameOf(Source))
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Stacked
            End Get
        End Property

        Public Property Edited As Decimal?
            Get
                Return _edited
            End Get
            Set(value As Decimal?)
                If Nullable.Equals(_edited, value) Then Return
                _edited = value
                RaiseChanged(NameOf(Edited))
                IsEditing = Not (_edited.HasValue AndAlso _edited.Value = Me.Value)
            End Set
        End Property

        Protected Overrides Sub OnValueChanged()
            _edited = Me.Value
            RaiseChanged(NameOf(Edited))
            IsEditing = False
        End Sub

        Protected Overrides Function Coerce(value As Decimal) As Decimal
            Dim clamped As Decimal = Math.Max(Source.Minimum, Math.Min(Source.Maximum, value))
            Return Math.Round(clamped, Math.Max(0, Source.Decimals), MidpointRounding.AwayFromZero)
        End Function

        Public Sub CommitEdit() Implements IEditCommit.CommitEdit
            If Not IsEditing Then Return
            If _edited.HasValue Then Commit(_edited.Value) Else CancelEdit()
        End Sub

        Public Sub CancelEdit() Implements IEditCommit.CancelEdit
            ClearRefusal()
            OnValueChanged()
        End Sub

    End Class

    Friend NotInheritable Class OptionalNumberRowModel
        Inherits ValueRowModel(Of Integer?)
        Implements IEditCommit

        Private _source As OptionalNumberSetting
        Private _edited As Decimal?
        Private _lastShown As Integer

        Public Sub New(setting As OptionalNumberSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _source = setting
            _lastShown = setting.ValueWhenTicked
            InitializeModel()
        End Sub

        Public ReadOnly Property Source As OptionalNumberSetting
            Get
                Return _source
            End Get
        End Property

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As OptionalNumberSetting = TryCast(setting, OptionalNumberSetting)
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _source) Then Return
            _source = fresh
            MyBase.Rebind(fresh)
            RaiseChanged(NameOf(Source))
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.CheckFirst
            End Get
        End Property

        Public Property IsTicked As Boolean
            Get
                Return Value.HasValue
            End Get
            Set(value As Boolean)
                If value = Me.Value.HasValue Then Return
                If value Then
                    Dim toCommit As Integer = If(_edited.HasValue, CInt(Math.Round(_edited.Value, MidpointRounding.AwayFromZero)), _lastShown)
                    Commit(toCommit)
                Else
                    Commit(Nothing)
                End If
            End Set
        End Property

        Public Property Edited As Decimal?
            Get
                Return _edited
            End Get
            Set(value As Decimal?)
                If Nullable.Equals(_edited, value) Then Return
                _edited = value
                If _edited.HasValue Then _lastShown = CInt(Math.Round(_edited.Value, MidpointRounding.AwayFromZero))
                RaiseChanged(NameOf(Edited))
                IsEditing = Value.HasValue AndAlso Not (_edited.HasValue AndAlso _edited.Value = Value.Value)
            End Set
        End Property

        Protected Overrides Function Coerce(value As Integer?) As Integer?
            If Not value.HasValue Then Return Nothing
            Return Math.Max(Source.Minimum, Math.Min(Source.Maximum, value.Value))
        End Function

        Protected Overrides Sub OnValueChanged()
            If Value.HasValue Then
                _lastShown = Value.Value
                _edited = Value.Value
            Else
                _edited = _lastShown
            End If
            RaiseChanged(NameOf(IsTicked))
            RaiseChanged(NameOf(Edited))
            IsEditing = False
        End Sub

        Protected Overrides Sub OnRefused()
            ReadValue()
        End Sub

        Public Sub CommitEdit() Implements IEditCommit.CommitEdit
            If Not IsTicked Then Return
            If Not IsEditing Then Return
            If _edited.HasValue Then Commit(CInt(Math.Round(_edited.Value, MidpointRounding.AwayFromZero))) Else CancelEdit()
        End Sub

        Public Sub CancelEdit() Implements IEditCommit.CancelEdit
            ClearRefusal()
            OnValueChanged()
        End Sub

    End Class

    Friend NotInheritable Class TimeRowModel
        Inherits ValueRowModel(Of Integer)
        Implements IEditCommit

        Private _source As TimeSetting
        Private _hours As Decimal?
        Private _minutes As Decimal?

        Public Sub New(setting As TimeSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _source = setting
            InitializeModel()
        End Sub

        Public ReadOnly Property Source As TimeSetting
            Get
                Return _source
            End Get
        End Property

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As TimeSetting = TryCast(setting, TimeSetting)
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _source) Then Return
            _source = fresh
            MyBase.Rebind(fresh)
            RaiseChanged(NameOf(Source))
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Stacked
            End Get
        End Property

        Public ReadOnly Property Separator As String
            Get
                Dim culture As CultureInfo = If(Scope.Host.UiCulture, CultureInfo.InvariantCulture)
                Return culture.DateTimeFormat.TimeSeparator
            End Get
        End Property

        Public Property Hours As Decimal?
            Get
                Return _hours
            End Get
            Set(value As Decimal?)
                If Nullable.Equals(_hours, value) Then Return
                _hours = value
                RaiseChanged(NameOf(Hours))
                UpdateEditing()
            End Set
        End Property

        Public Property Minutes As Decimal?
            Get
                Return _minutes
            End Get
            Set(value As Decimal?)
                If Nullable.Equals(_minutes, value) Then Return
                If value.HasValue AndAlso value.Value >= 60D Then
                    Dim curH As Integer = If(_hours.HasValue, CInt(Math.Floor(_hours.Value)), 0)
                    Dim carry As Integer = CInt(Math.Floor(value.Value / 60D))
                    Dim nextH As Integer = Math.Min(23, curH + carry)
                    Dim nextM As Integer = CInt(Math.Floor(value.Value)) Mod 60
                    If curH + carry > 23 Then nextM = 59
                    _hours = nextH
                    _minutes = nextM
                    RaiseChanged(NameOf(Hours))
                    RaiseChanged(NameOf(Minutes))
                    UpdateEditing()
                    Return
                ElseIf value.HasValue AndAlso value.Value < 0D Then
                    Dim curH As Integer = If(_hours.HasValue, CInt(Math.Floor(_hours.Value)), 0)
                    If curH > 0 Then
                        _hours = curH - 1
                        _minutes = 60 + CInt(Math.Floor(value.Value))
                    Else
                        _minutes = 0D
                    End If
                    RaiseChanged(NameOf(Hours))
                    RaiseChanged(NameOf(Minutes))
                    UpdateEditing()
                    Return
                End If
                _minutes = value
                RaiseChanged(NameOf(Minutes))
                UpdateEditing()
            End Set
        End Property

        Protected Overrides Function Coerce(value As Integer) As Integer
            Dim clamped As Integer = Math.Max(0, Math.Min(1439, value))
            Dim stepMin As Integer = Math.Max(1, Source.MinuteStep)
            Dim h As Integer = clamped \ 60
            Dim m As Integer = ((clamped Mod 60) \ stepMin) * stepMin
            Return h * 60 + m
        End Function

        Protected Overrides Sub OnValueChanged()
            Dim clamped As Integer = Math.Max(0, Math.Min(1439, Me.Value))
            _hours = clamped \ 60
            _minutes = clamped Mod 60
            RaiseChanged(NameOf(Hours))
            RaiseChanged(NameOf(Minutes))
            IsEditing = False
        End Sub

        Public Sub CommitEdit() Implements IEditCommit.CommitEdit
            If Not IsEditing Then Return
            If Not _hours.HasValue OrElse Not _minutes.HasValue Then
                CancelEdit()
                Return
            End If
            Dim total As Integer = CInt(Math.Floor(_hours.Value)) * 60 + CInt(Math.Floor(_minutes.Value))
            Commit(total)
        End Sub

        Public Sub CancelEdit() Implements IEditCommit.CancelEdit
            ClearRefusal()
            OnValueChanged()
        End Sub

        Private Sub UpdateEditing()
            If Not _hours.HasValue OrElse Not _minutes.HasValue Then
                IsEditing = True
                Return
            End If
            Dim total As Integer = CInt(Math.Floor(_hours.Value)) * 60 + CInt(Math.Floor(_minutes.Value))
            IsEditing = (total <> Me.Value)
        End Sub

    End Class

    Friend NotInheritable Class DurationRowModel
        Inherits ValueRowModel(Of Integer?)
        Implements IEditCommit

        Private _source As DurationSetting
        Private _major As Decimal?
        Private _minor As Decimal?
        Private _lastTotal As Integer

        Public Sub New(setting As DurationSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _source = setting
            InitializeModel()
        End Sub

        Public ReadOnly Property Source As DurationSetting
            Get
                Return _source
            End Get
        End Property

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As DurationSetting = TryCast(setting, DurationSetting)
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _source) Then Return
            _source = fresh
            MyBase.Rebind(fresh)
            RaiseChanged(NameOf(Source))
            RaiseChanged(NameOf(MinorFactor))
            RaiseChanged(NameOf(MinorMaximum))
            RaiseChanged(NameOf(MajorMaximum))
            RaiseChanged(NameOf(MajorUnit))
            RaiseChanged(NameOf(MinorUnit))
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return If(Source.Optional, RowArrangement.CheckFirst, RowArrangement.Stacked)
            End Get
        End Property

        Public ReadOnly Property MinorFactor As Integer
            Get
                Return If(Source.Parts = DurationParts.DaysHours, 24, 60)
            End Get
        End Property

        Public ReadOnly Property MinorMaximum As Decimal
            Get
                Return MinorFactor - 1
            End Get
        End Property

        Public ReadOnly Property MajorMaximum As Decimal
            Get
                If Source.Maximum > 0 Then Return Source.Maximum \ MinorFactor
                Return 999999D
            End Get
        End Property

        Public ReadOnly Property MajorUnit As String
            Get
                Dim units = If(Source.UnitTexts IsNot Nothing, Source.UnitTexts.Invoke(), Nothing)
                Return If(units IsNot Nothing AndAlso units.Length > 0, units(0), "")
            End Get
        End Property

        Public ReadOnly Property MinorUnit As String
            Get
                Dim units = If(Source.UnitTexts IsNot Nothing, Source.UnitTexts.Invoke(), Nothing)
                Return If(units IsNot Nothing AndAlso units.Length > 1, units(1), "")
            End Get
        End Property

        Public Property IsTicked As Boolean
            Get
                Return Not Source.Optional OrElse Value.HasValue
            End Get
            Set(value As Boolean)
                If Not Source.Optional Then Return
                If value = Me.Value.HasValue Then Return
                If value Then
                    Commit(_lastTotal)
                Else
                    Commit(Nothing)
                End If
            End Set
        End Property

        Public Property Major As Decimal?
            Get
                Return _major
            End Get
            Set(value As Decimal?)
                If Nullable.Equals(_major, value) Then Return
                _major = value
                RaiseChanged(NameOf(Major))
                UpdateEditing()
            End Set
        End Property

        Public Property Minor As Decimal?
            Get
                Return _minor
            End Get
            Set(value As Decimal?)
                If Nullable.Equals(_minor, value) Then Return
                _minor = value
                RaiseChanged(NameOf(Minor))
                UpdateEditing()
            End Set
        End Property

        Protected Overrides Function Coerce(value As Integer?) As Integer?
            If Not value.HasValue Then
                Return If(Source.Optional, CType(Nothing, Integer?), 0)
            End If
            Dim v As Integer = Math.Max(0, value.Value)
            If Source.Maximum > 0 Then v = Math.Min(Source.Maximum, v)
            Return v
        End Function

        Protected Overrides Sub OnValueChanged()
            Dim total As Integer = If(Value.HasValue, Math.Max(0, Value.Value), If(Source.Optional, _lastTotal, 0))
            If Value.HasValue Then _lastTotal = total
            _major = total \ MinorFactor
            _minor = total Mod MinorFactor
            RaiseChanged(NameOf(IsTicked))
            RaiseChanged(NameOf(Major))
            RaiseChanged(NameOf(Minor))
            IsEditing = False
        End Sub

        Public Sub CommitEdit() Implements IEditCommit.CommitEdit
            If Source.Optional AndAlso Not IsTicked Then Return
            If Not IsEditing Then Return
            If Not _major.HasValue OrElse Not _minor.HasValue Then
                CancelEdit()
                Return
            End If
            Dim total As Integer = CInt(Math.Floor(_major.Value)) * MinorFactor + CInt(Math.Floor(_minor.Value))
            Commit(total)
        End Sub

        Public Sub CancelEdit() Implements IEditCommit.CancelEdit
            ClearRefusal()
            OnValueChanged()
        End Sub

        Private Sub UpdateEditing()
            If Not _major.HasValue OrElse Not _minor.HasValue Then
                IsEditing = True
                Return
            End If
            Dim total As Integer = CInt(Math.Floor(_major.Value)) * MinorFactor + CInt(Math.Floor(_minor.Value))
            Dim current As Integer = If(Value.HasValue, Value.Value, 0)
            IsEditing = (total <> current)
        End Sub

    End Class

    Friend NotInheritable Class NumberRangeRowModel
        Inherits ValueRowModel(Of NumberRange)
        Implements IEditCommit

        Private _source As NumberRangeSetting
        Private _low As Decimal?
        Private _high As Decimal?

        Public Sub New(setting As NumberRangeSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _source = setting
            InitializeModel()
        End Sub

        Public ReadOnly Property Source As NumberRangeSetting
            Get
                Return _source
            End Get
        End Property

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As NumberRangeSetting = TryCast(setting, NumberRangeSetting)
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _source) Then Return
            _source = fresh
            MyBase.Rebind(fresh)
            RaiseChanged(NameOf(Source))
            RaiseChanged(NameOf(LowName))
            RaiseChanged(NameOf(HighName))
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Stacked
            End Get
        End Property

        Public ReadOnly Property LowAutomationId As String
            Get
                Return Id & ".low"
            End Get
        End Property

        Public ReadOnly Property HighAutomationId As String
            Get
                Return Id & ".high"
            End Get
        End Property

        Public ReadOnly Property LowName As String
            Get
                Return If(Not String.IsNullOrEmpty(Source.LowLabel), Source.LowLabel, PlainCaption)
            End Get
        End Property

        Public ReadOnly Property HighName As String
            Get
                Return If(Not String.IsNullOrEmpty(Source.HighLabel), Source.HighLabel, PlainCaption)
            End Get
        End Property

        Public Property Low As Decimal?
            Get
                Return _low
            End Get
            Set(value As Decimal?)
                If Nullable.Equals(_low, value) Then Return
                _low = value
                RaiseChanged(NameOf(Low))
                UpdateEditing()
            End Set
        End Property

        Public Property High As Decimal?
            Get
                Return _high
            End Get
            Set(value As Decimal?)
                If Nullable.Equals(_high, value) Then Return
                _high = value
                RaiseChanged(NameOf(High))
                UpdateEditing()
            End Set
        End Property

        Protected Overrides Function Coerce(value As NumberRange) As NumberRange
            Dim lo As Integer = Math.Max(Source.Minimum, Math.Min(Source.Maximum, value.Low))
            Dim hi As Integer = Math.Max(Source.Minimum, Math.Min(Source.Maximum, value.High))
            Return New NumberRange(lo, hi)
        End Function

        Protected Overrides Sub OnValueChanged()
            _low = Me.Value.Low
            _high = Me.Value.High
            RaiseChanged(NameOf(Low))
            RaiseChanged(NameOf(High))
            IsEditing = False
        End Sub

        Public Sub CommitEdit() Implements IEditCommit.CommitEdit
            If Not IsEditing Then Return
            Dim lo As Integer = If(_low.HasValue, CInt(Math.Round(_low.Value, MidpointRounding.AwayFromZero)), Me.Value.Low)
            Dim hi As Integer = If(_high.HasValue, CInt(Math.Round(_high.Value, MidpointRounding.AwayFromZero)), Me.Value.High)
            Commit(New NumberRange(lo, hi))
        End Sub

        Public Sub CancelEdit() Implements IEditCommit.CancelEdit
            ClearRefusal()
            OnValueChanged()
        End Sub

        Private Sub UpdateEditing()
            If Not _low.HasValue OrElse Not _high.HasValue Then
                IsEditing = True
                Return
            End If
            Dim lo As Integer = CInt(Math.Round(_low.Value, MidpointRounding.AwayFromZero))
            Dim hi As Integer = CInt(Math.Round(_high.Value, MidpointRounding.AwayFromZero))
            IsEditing = (lo <> Me.Value.Low OrElse hi <> Me.Value.High)
        End Sub

    End Class

End Namespace
