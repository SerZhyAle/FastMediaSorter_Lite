Imports System.ComponentModel
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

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
        ''' <summary>False in a dialog frame: one answer saves the whole draft, and a state line that appears when a field loses focus moves the answer buttons before the click lands (FMSWIN-0729).</summary>
        Public Property ShowPendingLine As Boolean = True
        ''' <summary>False hides the visible-row count on every group in this scope (SettingsPage.ShowRowCounts).</summary>
        Public Property ShowRowCounts As Boolean = True
    End Class

    Friend MustInherit Class RowModel
        Implements INotifyPropertyChanged

        Private _setting As SettingBase
        Private _caption As String
        Private _plainCaption As String
        Private _helpAnchor As String
        Private _command As KitCommand
        Private _frameCommandStrip As RowCommandStrip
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
        Private ReadOnly _readers As New ReadGuard()

        Protected Sub New(setting As SettingBase, scope As RowScope)
            If setting Is Nothing Then Throw New ArgumentNullException(NameOf(setting))
            If scope Is Nothing Then Throw New ArgumentNullException(NameOf(scope))
            _setting = setting
            Me.Scope = scope
            Me.Id = setting.Id
            _caption = KitText.ToAccessText(setting.Caption)
            _plainCaption = KitText.PlainText(setting.Caption)
            _helpAnchor = If(String.IsNullOrEmpty(setting.HelpAnchor), setting.Id, setting.HelpAnchor)
            _command = setting.Command
            _description = setting.Description
        End Sub

        Public ReadOnly Property Setting As SettingBase
            Get
                Return _setting
            End Get
        End Property

        Public ReadOnly Property Scope As RowScope
        Public ReadOnly Property Id As String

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

        Public Overridable ReadOnly Property HasCaption As Boolean
            Get
                Return Not String.IsNullOrWhiteSpace(_plainCaption)
            End Get
        End Property

        ''' <summary>The name announced by UI Automation for this row container. A row with nothing to say has no
        ''' name: the setting id is never read out (FMSWIN-1195).</summary>
        Public Overridable ReadOnly Property AccessibleName As String
            Get
                Return If(Not String.IsNullOrWhiteSpace(_plainCaption), _plainCaption, "")
            End Get
        End Property

        Public Overrides Function ToString() As String
            Return If(AccessibleName, "")
        End Function

        Public ReadOnly Property HelpAnchor As String
            Get
                Return _helpAnchor
            End Get
        End Property

        Public ReadOnly Property Command As KitCommand
            Get
                Return _command
            End Get
        End Property

        Public MustOverride ReadOnly Property Arrangement As RowArrangement

        Protected Overridable Function HasVisibleContent() As Boolean
            Return True
        End Function

        ''' <summary>A refresh handed this row id another descriptor object. A row kind whose DynamicRows capture
        ''' values in the descriptor overrides this and takes it over in place, keeping its visual and focus; the
        ''' others keep their first descriptor, whose delegates read live.</summary>
        Friend Overridable Sub Rebind(setting As SettingBase)
        End Sub

        ''' <summary>Takes over a descriptor of the same id and kind: caption, help anchor and command. The value, state
        ''' and description follow in the Refresh that comes after.</summary>
        Protected Sub Adopt(setting As SettingBase)
            _setting = setting
            Dim access As String = KitText.ToAccessText(setting.Caption)
            If Not String.Equals(access, _caption, StringComparison.Ordinal) Then
                _caption = access
                _plainCaption = KitText.PlainText(setting.Caption)
                RaiseChanged(NameOf(Caption))
                RaiseChanged(NameOf(PlainCaption))
                RaiseChanged(NameOf(HasCaption))
                RaiseChanged(NameOf(AccessibleName))
            End If
            Dim anchor As String = If(String.IsNullOrEmpty(setting.HelpAnchor), setting.Id, setting.HelpAnchor)
            If Not String.Equals(anchor, _helpAnchor, StringComparison.Ordinal) Then
                _helpAnchor = anchor
                RaiseChanged(NameOf(HelpAnchor))
            End If
            If Not Object.ReferenceEquals(_command, setting.Command) Then
                _command = setting.Command
                RaiseChanged(NameOf(Command))
                RaiseChanged(NameOf(FrameCommand))
                If _frameCommandStrip IsNot Nothing AndAlso FrameCommand IsNot Nothing Then
                    _frameCommandStrip.Retarget(New KitCommand() {FrameCommand})
                End If
            End If
        End Sub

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
                RaiseChanged(NameOf(DescriptionLine))
            End Set
        End Property

        ''' <summary>The description as the row draws it. Empty while the state line below says the same words
        ''' (a refusal that repeats the field's hint), so one sentence is never written twice.</summary>
        Public ReadOnly Property DescriptionLine As String
            Get
                If String.Equals(_description, _stateText, StringComparison.Ordinal) Then Return ""
                Return If(_description, "")
            End Get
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
                RaiseChanged(NameOf(DescriptionLine))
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

        ''' <summary>Re-reads the row. A reader that throws costs this row its new value and nothing else: the last one
        ''' stays on screen and the fault goes to the log (FMSWIN-0779).</summary>
        Public Sub Refresh()
            If IsEditing Then Return
            ReadAgain(AddressOf ReadValue)
            ReevaluateGuarded()
        End Sub

        ''' <summary>The conditions of a row that is already drawn, under the same guard as <see cref="Refresh"/>.</summary>
        Friend Sub ReevaluateGuarded()
            ReadAgain(AddressOf Reevaluate)
        End Sub

        Friend Sub ReadAgain(read As Action)
            _readers.Run("row " & Scope.PageId & "/" & Id, read)
        End Sub

        Public Overridable Sub Reevaluate()
            Try
                Dim own As Availability = ModelWalk.StateOf(Setting, Scope.Host.Parts)
                Dim around As Availability = If(Scope.Container Is Nothing, Availability.Ready, If(Scope.Container.Invoke(), Availability.Ready))

                Select Case own.State
                    Case PartState.Absent
                        IsShown = False
                        Return
                    Case PartState.Off, PartState.Restricted
                        IsShown = HasVisibleContent()
                        IsEnabled = False
                        ContainerReason = Nothing
                        If _isBrokenState Then
                            _isBrokenState = False
                            ClearRefusal()
                        End If
                        ShowReason(own.Reason, If(own.State = PartState.Restricted, "status.locked", Nothing))
                        Return
                    Case PartState.Broken
                        IsShown = HasVisibleContent()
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
                IsShown = (Setting.VisibleWhen Is Nothing OrElse Setting.VisibleWhen.Invoke()) AndAlso HasVisibleContent()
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
            Finally
                RefreshFrameCommand()
            End Try
        End Sub

        Friend Sub AttachFrameCommandStrip(strip As RowCommandStrip)
            _frameCommandStrip = strip
        End Sub

        Private Sub RefreshFrameCommand()
            If _frameCommandStrip IsNot Nothing Then _frameCommandStrip.RefreshEnabled()
        End Sub

        Protected MustOverride Sub ReadValue()

        Friend Overridable Function Revalidate() As Boolean
            Return True
        End Function

        Friend Overridable Sub Close()
            _frameCommandStrip = Nothing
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
            If IsPending AndAlso Scope.ShowPendingLine Then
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

        Private _valueSetting As ValueSetting(Of T)
        Private _value As T

        Protected Sub New(setting As ValueSetting(Of T), scope As RowScope)
            MyBase.New(setting, scope)
            _valueSetting = setting
        End Sub

        Protected ReadOnly Property ValueSetting As ValueSetting(Of T)
            Get
                Return _valueSetting
            End Get
        End Property

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As ValueSetting(Of T) = TryCast(setting, ValueSetting(Of T))
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _valueSetting) Then Return
            _valueSetting = fresh
            Adopt(fresh)
        End Sub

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
