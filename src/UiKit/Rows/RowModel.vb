Imports System.ComponentModel
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model

Namespace Rows

    Friend Enum RowArrangement
        CheckFirst = 0
        Stacked = 1
        Wide = 2
    End Enum

    Friend NotInheritable Class RowScope
        Public Sub New(host As IKitHost, session As IPageSession, pageId As String)
            If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))
            Me.Host = host
            Me.Session = session
            Me.PageId = If(pageId, "")
        End Sub

        Public ReadOnly Property Host As IKitHost
        Public ReadOnly Property Session As IPageSession
        Public ReadOnly Property PageId As String
        Public Property AfterCommit As Action(Of String)          ' SettingsPage.AfterCommit; Nothing in a dialog frame
        Public Property Reevaluate As Action                      ' re-reads the conditions of every row of the body
        Public Property Container As Func(Of Availability)        ' the resolved state of the page or group around the row (03-K)
        Public Property CommandContext As Func(Of CommandContext) ' what a KitCommandBar of this body is built with (KIT_API 4.8)
        Public Property Reveal As Action(Of String)               ' scrolls to a row, opens its group, focuses its editor (03-N; Nothing in a bench)
        Public Property Drafts As DraftSession
    End Class

    Friend MustInherit Class RowModel
        Implements INotifyPropertyChanged

        Private _description As String
        Private _isReasonShown As Boolean
        Private _containerReason As String
        Private _stateText As String
        Private _stateTone As Tone
        Private _stateGlyph As String
        Private _isRefused As Boolean
        Private _isBrokenState As Boolean
        Private _isShown As Boolean = True
        Private _isEnabled As Boolean = True
        Private _isPending As Boolean
        Private _isBusy As Boolean
        Private _isEditing As Boolean

        Protected Sub New(setting As SettingBase, scope As RowScope)
            If setting Is Nothing Then Throw New ArgumentNullException(NameOf(setting))
            If scope Is Nothing Then Throw New ArgumentNullException(NameOf(scope))
            Me.Setting = setting
            Me.Scope = scope
            Me.Id = setting.Id
            Me.Caption = KitText.ToAccessText(setting.Caption)
            Me.PlainCaption = KitText.PlainText(setting.Caption)
            Me.HelpAnchor = If(String.IsNullOrEmpty(setting.HelpAnchor), setting.Id, setting.HelpAnchor)
            Me.Command = setting.Command
            _description = setting.Description
        End Sub

        Public ReadOnly Property Setting As SettingBase
        Public ReadOnly Property Scope As RowScope
        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As String
        Public ReadOnly Property PlainCaption As String
        Public ReadOnly Property HelpAnchor As String
        Public ReadOnly Property Command As KitCommand
        Public MustOverride ReadOnly Property Arrangement As RowArrangement

        ''' <summary>The command the row frame draws after the editor. A row that draws its command inside its own
        ''' body answers Nothing, so one command is never drawn twice.</summary>
        Public Overridable ReadOnly Property FrameCommand As KitCommand
            Get
                Return Command
            End Get
        End Property

        Public Property Description As String
            Get
                Return _description
            End Get
            Set(value As String)
                If String.Equals(_description, value, StringComparison.Ordinal) Then Return
                _description = value
                RaiseChanged(NameOf(Description))
            End Set
        End Property

        Public Property IsReasonShown As Boolean
            Get
                Return _isReasonShown
            End Get
            Set(value As Boolean)
                If _isReasonShown = value Then Return
                _isReasonShown = value
                RaiseChanged(NameOf(IsReasonShown))
            End Set
        End Property

        ''' <summary>Never Nothing when read: a template binds it to AutomationProperties.HelpText, which
        ''' rejects null.</summary>
        Public Property ContainerReason As String
            Get
                Return If(_containerReason, "")
            End Get
            Set(value As String)
                If String.Equals(_containerReason, value, StringComparison.Ordinal) Then Return
                _containerReason = value
                RaiseChanged(NameOf(ContainerReason))
            End Set
        End Property

        Public Property StateText As String
            Get
                Return _stateText
            End Get
            Set(value As String)
                If String.Equals(_stateText, value, StringComparison.Ordinal) Then Return
                _stateText = value
                RaiseChanged(NameOf(StateText))
                RaiseChanged(NameOf(EffectiveHelpText))
            End Set
        End Property

        Public Property StateTone As Tone
            Get
                Return _stateTone
            End Get
            Set(value As Tone)
                If _stateTone = value Then Return
                _stateTone = value
                RaiseChanged(NameOf(StateTone))
            End Set
        End Property

        Public Property StateGlyph As String
            Get
                Return _stateGlyph
            End Get
            Set(value As String)
                If String.Equals(_stateGlyph, value, StringComparison.Ordinal) Then Return
                _stateGlyph = value
                RaiseChanged(NameOf(StateGlyph))
            End Set
        End Property

        Public Property IsRefused As Boolean
            Get
                Return _isRefused
            End Get
            Protected Set(value As Boolean)
                If _isRefused = value Then Return
                _isRefused = value
                RaiseChanged(NameOf(IsRefused))
            End Set
        End Property

        Public Property IsShown As Boolean
            Get
                Return _isShown
            End Get
            Set(value As Boolean)
                If _isShown = value Then Return
                _isShown = value
                RaiseChanged(NameOf(IsShown))
            End Set
        End Property

        Public Property IsEnabled As Boolean
            Get
                Return _isEnabled
            End Get
            Set(value As Boolean)
                If _isEnabled = value Then Return
                _isEnabled = value
                RaiseChanged(NameOf(IsEnabled))
                OnEnabledChanged()
            End Set
        End Property

        Public Property IsPending As Boolean
            Get
                Return _isPending
            End Get
            Set(value As Boolean)
                If _isPending = value Then Return
                _isPending = value
                RaiseChanged(NameOf(IsPending))
                SyncPendingIndicator()
            End Set
        End Property

        Public Property IsBusy As Boolean
            Get
                Return _isBusy
            End Get
            Set(value As Boolean)
                If _isBusy = value Then Return
                _isBusy = value
                RaiseChanged(NameOf(IsBusy))
            End Set
        End Property

        Public Property IsEditing As Boolean
            Get
                Return _isEditing
            End Get
            Set(value As Boolean)
                If _isEditing = value Then Return
                _isEditing = value
                RaiseChanged(NameOf(IsEditing))
            End Set
        End Property

        Public ReadOnly Property EffectiveHelpText As String
            Get
                If _isRefused AndAlso Not String.IsNullOrEmpty(_stateText) Then Return _stateText
                If _isPending AndAlso Not String.IsNullOrEmpty(_stateText) Then Return _stateText
                If Not String.IsNullOrEmpty(_containerReason) Then Return _containerReason
                Return If(_description, "")
            End Get
        End Property

        Protected Sub InitializeModel()
            RegisterWithDrafts()
            ReadValue()
            Reevaluate()
        End Sub

        Protected Overridable Sub RegisterWithDrafts()
        End Sub

        Public Sub Refresh()
            If IsEditing Then Return
            ReadValue()
            Reevaluate()
        End Sub

        Public Overridable Sub Reevaluate()
            Dim own As Availability = ModelWalk.StateOf(Setting, Scope.Host.Parts)
            Dim around As Availability = If(Scope.Container Is Nothing, Availability.Ready, If(Scope.Container.Invoke(), Availability.Ready))

            Select Case own.State
                Case PartState.Absent
                    IsShown = False
                    Return
                Case PartState.Off, PartState.Restricted
                    IsShown = True
                    IsEnabled = False
                    ContainerReason = Nothing
                    If _isBrokenState Then
                        _isBrokenState = False
                        ClearRefusal()
                    End If
                    ShowReason(own.Reason, If(own.State = PartState.Restricted, "status.locked", Nothing))
                    Return
                Case PartState.Broken
                    IsShown = True
                    IsEnabled = PartStateRules.RowsEnabled(around.State)
                    Description = Setting.Description
                    IsReasonShown = False
                    ContainerReason = Nothing
                    _isBrokenState = True
                    Refuse(own.Reason)
                    Return
            End Select

            ' Ready
            If _isBrokenState Then
                _isBrokenState = False
                ClearRefusal()
            End If
            IsShown = Setting.VisibleWhen Is Nothing OrElse Setting.VisibleWhen.Invoke()
            Dim enabled As Boolean = PartStateRules.RowsEnabled(around.State) AndAlso
                                     (Setting.EnabledWhen Is Nothing OrElse Setting.EnabledWhen.Invoke())
            IsEnabled = enabled
            Dim why As String = Nothing
            If Not enabled Then
                If Not PartStateRules.RowsEnabled(around.State) Then
                    why = If(around.State = PartState.Restricted, around.Reason, Nothing)
                ElseIf Setting.DisabledReason IsNot Nothing Then
                    why = Setting.DisabledReason.Invoke()
                End If
            End If
            If String.IsNullOrEmpty(why) Then
                Description = Setting.Description
                IsReasonShown = False
                If Not _isRefused AndAlso Not _isPending Then
                    StateGlyph = Nothing
                End If
                ContainerReason = If(enabled, Nothing, around.Reason)
            Else
                ContainerReason = Nothing
                ShowReason(why, If(around.State = PartState.Restricted, "status.locked", Nothing))
            End If
        End Sub

        Protected MustOverride Sub ReadValue()

        Friend Overridable Function Revalidate() As Boolean
            Return True
        End Function

        Friend Overridable Sub Close()
        End Sub

        Public Sub Refuse(message As String)
            IsRefused = True
            StateText = message
            StateTone = Tone.Danger
            StateGlyph = "status.error"
        End Sub

        Public Sub ClearRefusal()
            IsRefused = False
            If IsPending Then
                SyncPendingIndicator()
            Else
                StateText = Nothing
                StateTone = Tone.Neutral
                If Not IsReasonShown Then StateGlyph = Nothing
            End If
        End Sub

        Friend Sub ShowWarning(message As String)
            IsRefused = False
            StateText = message
            StateTone = Tone.Warning
            StateGlyph = "status.warning"
        End Sub

        Private Sub SyncPendingIndicator()
            If IsRefused Then Return
            If IsPending Then
                StateText = If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.Pending, "Pending")
                StateTone = Tone.Info
                StateGlyph = Nothing
            Else
                StateText = Nothing
                StateTone = Tone.Neutral
                If Not IsReasonShown Then StateGlyph = Nothing
            End If
        End Sub

        Private Sub ShowReason(text As String, glyph As String)
            Description = text
            IsReasonShown = True
            If Not IsRefused Then
                StateGlyph = glyph
            End If
        End Sub

        Protected Overridable Sub OnEnabledChanged()
        End Sub

        Protected Sub RaiseChanged(name As String)
            RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(name))
        End Sub

        Public Event PropertyChanged As PropertyChangedEventHandler Implements INotifyPropertyChanged.PropertyChanged

    End Class

    Friend MustInherit Class ValueRowModel(Of T)
        Inherits RowModel

        Private _value As T

        Protected Sub New(setting As ValueSetting(Of T), scope As RowScope)
            MyBase.New(setting, scope)
            Me.ValueSetting = setting
        End Sub

        Protected ReadOnly Property ValueSetting As ValueSetting(Of T)

        Public Property Value As T
            Get
                Return _value
            End Get
            Set(value As T)
                If EqualityComparer(Of T).Default.Equals(_value, value) Then Return
                _value = value
                RaiseChanged(NameOf(Value))
            End Set
        End Property

        Protected Overrides Sub RegisterWithDrafts()
            Dim drafts As DraftSession = Scope.Drafts
            If drafts IsNot Nothing AndAlso drafts.IsDraft(Setting) Then
                drafts.Register(Me, Function() If(ValueSetting.Read Is Nothing, CObj(Nothing), CObj(ValueSetting.Read.Invoke())))
            End If
        End Sub

        Public Sub Commit(value As T)
            Dim coerced As T = Coerce(value)
            Dim drafts As DraftSession = Scope.Drafts
            If drafts IsNot Nothing AndAlso drafts.IsDraft(Setting) Then
                drafts.SetPending(Me, coerced)
                Me.Value = coerced
                OnValueChanged()
                Dim check = ValueSetting.Validate
                Dim message As String = If(check Is Nothing, Nothing, check.Invoke(coerced))
                If String.IsNullOrEmpty(message) Then ClearRefusal() Else Refuse(message)
                IsPending = drafts.IsChanged(Me)
                Dim again = Scope.Reevaluate
                If again IsNot Nothing Then again.Invoke()
                Return
            End If

            Dim validate = ValueSetting.Validate
            Dim done As Boolean = CommitPipeline.Run(Me,
                Function() If(validate Is Nothing, Nothing, validate.Invoke(coerced)),
                Sub()
                    If ValueSetting.Write IsNot Nothing Then ValueSetting.Write.Invoke(coerced)
                End Sub,
                Sub() ReadValue())
            If Not done Then OnRefused()
        End Sub

        Protected Overrides Sub ReadValue()
            Dim drafts As DraftSession = Scope.Drafts
            If drafts IsNot Nothing AndAlso drafts.IsDraft(Setting) Then
                Value = drafts.Current(Of T)(Me)
                IsPending = drafts.IsChanged(Me)
            Else
                Value = If(ValueSetting.Read Is Nothing, Nothing, ValueSetting.Read.Invoke())
                IsPending = False
            End If
            OnValueChanged()
        End Sub

        Friend Overrides Function Revalidate() As Boolean
            Dim check = ValueSetting.Validate
            If check Is Nothing Then
                ClearRefusal()
                Return True
            End If
            Dim message As String = check.Invoke(Value)
            If String.IsNullOrEmpty(message) Then
                ClearRefusal()
                Return True
            End If
            Refuse(message)
            Return False
        End Function

        Protected Overridable Function Coerce(value As T) As T
            Return value
        End Function

        Protected Overridable Sub OnValueChanged()
        End Sub

        Protected Overridable Sub OnRefused()
        End Sub

    End Class

    Friend NotInheritable Class BoolRowModel
        Inherits ValueRowModel(Of Boolean)

        Public Sub New(setting As BoolSetting, scope As RowScope)
            MyBase.New(setting, scope)
            InitializeModel()
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.CheckFirst
            End Get
        End Property

        ''' <summary>What the check box binds to, two-way: a click commits at once.</summary>
        Public Property Checked As Boolean
            Get
                Return Value
            End Get
            Set(value As Boolean)
                If value = Me.Value AndAlso Not IsRefused Then Return
                Commit(value)
            End Set
        End Property

        Protected Overrides Sub OnValueChanged()
            RaiseChanged(NameOf(Checked))
        End Sub

        Protected Overrides Sub OnRefused()
            ReadValue()
        End Sub

    End Class

End Namespace
