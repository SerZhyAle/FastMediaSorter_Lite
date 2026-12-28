Imports System.Collections.ObjectModel
Imports System.Diagnostics
Imports System.IO
Imports System.Security
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Input
Imports Sza.UiKit.Model
Imports Microsoft.Win32

Namespace Rows

    Friend NotInheritable Class DelegateUiCommand
        Implements ICommand

        Private ReadOnly _execute As Action(Of Object)
        Private ReadOnly _canExecute As Func(Of Object, Boolean)

        Friend Sub New(execute As Action(Of Object), Optional canExecute As Func(Of Object, Boolean) = Nothing)
            _execute = execute
            _canExecute = canExecute
        End Sub

        Public Event CanExecuteChanged As EventHandler Implements ICommand.CanExecuteChanged

        Public Function CanExecute(parameter As Object) As Boolean Implements ICommand.CanExecute
            Return _canExecute Is Nothing OrElse _canExecute.Invoke(parameter)
        End Function

        Public Sub Execute(parameter As Object) Implements ICommand.Execute
            If _execute IsNot Nothing AndAlso CanExecute(parameter) Then
                _execute.Invoke(parameter)
            End If
        End Sub

        Friend Sub RaiseCanExecuteChanged()
            RaiseEvent CanExecuteChanged(Me, EventArgs.Empty)
        End Sub
    End Class

    Friend NotInheritable Class PathRowModel
        Inherits ValueRowModel(Of String)
        Implements IEditCommit

        Private _pathSetting As PathSetting
        Private _text As String = ""

        Public Sub New(setting As PathSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _pathSetting = setting
            BrowseCommand = New DelegateUiCommand(Sub(p) Browse(TryCast(p, Window)))
            OpenInExplorerCommand = New DelegateUiCommand(Sub(p) OpenInExplorer(), Function(p) Not String.IsNullOrWhiteSpace(Value))
            InitializeModel()
        End Sub

        Public ReadOnly Property Source As PathSetting
            Get
                Return _pathSetting
            End Get
        End Property

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As PathSetting = TryCast(setting, PathSetting)
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _pathSetting) Then Return
            _pathSetting = fresh
            MyBase.Rebind(fresh)
            RaiseChanged(NameOf(Source))
            RaiseChanged(NameOf(BrowseGlyph))
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Stacked
            End Get
        End Property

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

        Public ReadOnly Property BrowseGlyph As String
            Get
                Return If(_pathSetting.PathKind = PathKind.Folder, "action.choose-folder", "action.choose-file")
            End Get
        End Property

        Public ReadOnly Property BrowseCaption As String
            Get
                Return If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.Browse, "Browse..")
            End Get
        End Property

        Public ReadOnly Property OpenInExplorerCaption As String
            Get
                Return If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.OpenInExplorer, "Open in Explorer")
            End Get
        End Property

        Public ReadOnly Property BrowseCommand As DelegateUiCommand
        Public ReadOnly Property OpenInExplorerCommand As DelegateUiCommand

        Public Sub Browse(owner As Window)
            Dim chosen As String = Nothing
            Select Case _pathSetting.PathKind
                Case PathKind.Folder
                    Dim dlg As New OpenFolderDialog()
                    If Not String.IsNullOrEmpty(Value) AndAlso Directory.Exists(Value) Then
                        dlg.InitialDirectory = Value
                    End If
                    Dim ok As Boolean? = If(owner IsNot Nothing, dlg.ShowDialog(owner), dlg.ShowDialog())
                    If ok.GetValueOrDefault() Then chosen = dlg.FolderName
                Case PathKind.File
                    Dim dlg As New OpenFileDialog With {
                        .Filter = If(_pathSetting.Filter, ""),
                        .CheckFileExists = _pathSetting.MustExist
                    }
                    If Not String.IsNullOrEmpty(Value) Then
                        Dim dir As String = Path.GetDirectoryName(Value)
                        If Not String.IsNullOrEmpty(dir) AndAlso Directory.Exists(dir) Then dlg.InitialDirectory = dir
                    End If
                    Dim ok As Boolean? = If(owner IsNot Nothing, dlg.ShowDialog(owner), dlg.ShowDialog())
                    If ok.GetValueOrDefault() Then chosen = dlg.FileName
                Case PathKind.SaveFile
                    Dim dlg As New SaveFileDialog With {
                        .Filter = If(_pathSetting.Filter, "")
                    }
                    If Not String.IsNullOrEmpty(Value) Then
                        Dim dir As String = Path.GetDirectoryName(Value)
                        If Not String.IsNullOrEmpty(dir) AndAlso Directory.Exists(dir) Then dlg.InitialDirectory = dir
                        dlg.FileName = Path.GetFileName(Value)
                    End If
                    Dim ok As Boolean? = If(owner IsNot Nothing, dlg.ShowDialog(owner), dlg.ShowDialog())
                    If ok.GetValueOrDefault() Then chosen = dlg.FileName
            End Select

            If Not String.IsNullOrEmpty(chosen) Then
                CommitPath(chosen)
            End If
        End Sub

        Public Sub OpenInExplorer()
            If String.IsNullOrWhiteSpace(Value) Then Return
            Try
                If _pathSetting.PathKind = PathKind.Folder Then
                    Process.Start(New ProcessStartInfo With {.FileName = Value, .UseShellExecute = True})
                Else
                    Process.Start(New ProcessStartInfo With {.FileName = "explorer.exe", .Arguments = "/select,""" & Value & """", .UseShellExecute = True})
                End If
            Catch
                Refuse(If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.CommandFailed, "Failed"))
            End Try
        End Sub

        Protected Overrides Sub OnValueChanged()
            _text = If(Me.Value, "")
            RaiseChanged(NameOf(Text))
            OpenInExplorerCommand.RaiseCanExecuteChanged()
            IsEditing = False
        End Sub

        Public Sub CommitEdit() Implements IEditCommit.CommitEdit
            If Not IsEditing Then Return
            CommitPath(_text)
        End Sub

        Public Sub CancelEdit() Implements IEditCommit.CancelEdit
            ClearRefusal()
            OnValueChanged()
        End Sub

        Friend Overrides Function Revalidate() As Boolean
            ' An unaccepted typed path must keep refusing Save/Apply until it resolves or is reverted.
            If IsEditing AndAlso _pathSetting.MustExist AndAlso Not String.IsNullOrWhiteSpace(_text) Then
                Dim exists As Boolean = If(_pathSetting.PathKind = PathKind.Folder, Directory.Exists(_text), File.Exists(_text))
                If Not exists Then
                    Refuse(If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.PathNotFound, "Path not found"))
                    Return False
                End If
            End If
            Return MyBase.Revalidate()
        End Function

        Private Sub CommitPath(candidate As String)
            If _pathSetting.MustExist AndAlso Not String.IsNullOrWhiteSpace(candidate) Then
                Dim exists As Boolean = If(_pathSetting.PathKind = PathKind.Folder, Directory.Exists(candidate), File.Exists(candidate))
                If Not exists Then
                    Dim notFound As String = If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.PathNotFound, "Path not found")
                    Refuse(notFound)
                    Return
                End If
            End If
            Commit(candidate)
        End Sub

    End Class

    Friend NotInheritable Class SecretRowModel
        Inherits RowModel

        Private _secret As SecretSetting
        Private _hasValue As Boolean

        Public Sub New(setting As SecretSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _secret = setting
            ClearCommand = New DelegateUiCommand(Sub(p) ClearSecret(), Function(p) CanClear)
            InitializeModel()
        End Sub

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As SecretSetting = TryCast(setting, SecretSetting)
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _secret) Then Return
            _secret = fresh
            Adopt(fresh)
            RaiseChanged(NameOf(CanClear))
            RaiseChanged(NameOf(ClearLabel))
            ClearCommand.RaiseCanExecuteChanged()
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Stacked
            End Get
        End Property

        Public ReadOnly Property HasValue As Boolean
            Get
                Return _hasValue
            End Get
        End Property

        Public ReadOnly Property CanClear As Boolean
            Get
                Return _secret.Clear IsNot Nothing AndAlso _hasValue
            End Get
        End Property

        Public ReadOnly Property SecretSetLabel As String
            Get
                Return If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.SecretSet, "set")
            End Get
        End Property

        Public ReadOnly Property ClearLabel As String
            Get
                If Not String.IsNullOrEmpty(_secret.ClearCaption) Then Return _secret.ClearCaption
                Return If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.Clear, "Clear")
            End Get
        End Property

        Public ReadOnly Property ClearCommand As DelegateUiCommand

        Protected Overrides Sub RegisterWithDrafts()
            Dim drafts As DraftSession = Scope.Drafts
            If drafts IsNot Nothing AndAlso drafts.IsDraft(Setting) Then
                drafts.Register(Me, Function() CObj(Nothing))
            End If
        End Sub

        Protected Overrides Sub ReadValue()
            Dim stored As Boolean = _secret.HasValue IsNot Nothing AndAlso _secret.HasValue.Invoke()
            Dim drafts As DraftSession = Scope.Drafts
            If drafts IsNot Nothing AndAlso drafts.IsDraft(Setting) Then
                IsPending = drafts.IsChanged(Me)
            Else
                IsPending = False
            End If
            If stored = _hasValue Then Return
            _hasValue = stored
            RaiseChanged(NameOf(HasValue))
            RaiseChanged(NameOf(CanClear))
            ClearCommand.RaiseCanExecuteChanged()
        End Sub

        ''' <summary>The typed secret lives in the PasswordBox only. It is read here, handed to Write or DraftSession, and the box is emptied.</summary>
        Public Sub CommitSecret(box As PasswordBox)
            If box Is Nothing Then Return
            Using password = box.SecurePassword
                If password.Length = 0 Then Return
            End Using
            Dim drafts As DraftSession = Scope.Drafts
            If drafts IsNot Nothing AndAlso drafts.IsDraft(Setting) Then
                Dim check = _secret.Validate
                If check IsNot Nothing Then
                    Dim typedCheck As String = box.Password
                    Dim msg As String = check.Invoke(typedCheck)
                    typedCheck = Nothing
                    If Not String.IsNullOrEmpty(msg) Then
                        Refuse(msg)
                        IsEditing = True
                        Return
                    End If
                End If
                drafts.SetSecret(Me, box.SecurePassword)
                box.Clear()
                ClearRefusal()
                IsPending = drafts.IsChanged(Me)
                IsEditing = False
                Dim again = Scope.Reevaluate
                If again IsNot Nothing Then again.Invoke()
                Return
            End If

            Dim typed As String = box.Password
            Dim validate = _secret.Validate
            Dim done As Boolean = CommitPipeline.Run(Me,
                Function() If(validate Is Nothing, Nothing, validate.Invoke(typed)),
                Sub()
                    If _secret.Write IsNot Nothing Then _secret.Write.Invoke(typed)
                End Sub,
                Sub() ReadValue())
            typed = Nothing
            If done Then box.Clear()
            IsEditing = Not done
        End Sub

        Public Sub ClearSecret()
            If _secret.Clear Is Nothing Then Return
            CommitPipeline.Run(Me, Nothing, Sub() _secret.Clear.Invoke(), Sub() ReadValue())
        End Sub

    End Class

    Friend NotInheritable Class PickerModel
        Implements System.ComponentModel.INotifyPropertyChanged

        Private _isShown As Boolean = True
        Private _disabledReason As String

        Public Sub New(id As String, caption As String, glyph As String, run As Func(Of Task))
            Me.Id = id
            Me.Caption = caption
            Me.Glyph = glyph
            Me.Run = run
            Me.Command = New DelegateUiCommand(
                Async Sub(p)
                    If Me.Run IsNot Nothing Then Await Me.Run.Invoke()
                End Sub,
                Function(p) String.IsNullOrEmpty(_disabledReason))
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As String
        Public ReadOnly Property Glyph As String
        Public ReadOnly Property Run As Func(Of Task)
        Public ReadOnly Property Command As DelegateUiCommand

        Public Property IsShown As Boolean
            Get
                Return _isShown
            End Get
            Friend Set(value As Boolean)
                If _isShown = value Then Return
                _isShown = value
                RaiseEvent PropertyChanged(Me, New System.ComponentModel.PropertyChangedEventArgs(NameOf(IsShown)))
            End Set
        End Property

        Public Property DisabledReason As String
            Get
                Return _disabledReason
            End Get
            Friend Set(value As String)
                If String.Equals(_disabledReason, value, StringComparison.Ordinal) Then Return
                _disabledReason = value
                RaiseEvent PropertyChanged(Me, New System.ComponentModel.PropertyChangedEventArgs(NameOf(DisabledReason)))
                RaiseEvent PropertyChanged(Me, New System.ComponentModel.PropertyChangedEventArgs(NameOf(HelpText)))
                RaiseEvent PropertyChanged(Me, New System.ComponentModel.PropertyChangedEventArgs(NameOf(IsEnabled)))
                Command.RaiseCanExecuteChanged()
            End Set
        End Property

        ''' <summary>The disabled reason for AutomationProperties.HelpText, which rejects null. The tooltip
        ''' stays on DisabledReason: an empty string would still open one.</summary>
        Public ReadOnly Property HelpText As String
            Get
                Return If(_disabledReason, "")
            End Get
        End Property

        Public ReadOnly Property IsEnabled As Boolean
            Get
                Return String.IsNullOrEmpty(_disabledReason)
            End Get
        End Property

        Public Overrides Function ToString() As String
            Dim plain As String = Host.KitText.PlainText(Caption)
            Return If(Not String.IsNullOrWhiteSpace(plain), plain, If(Id, ""))
        End Function

        Public Event PropertyChanged As System.ComponentModel.PropertyChangedEventHandler _
            Implements System.ComponentModel.INotifyPropertyChanged.PropertyChanged

    End Class

    Friend MustInherit Class PickRowModel
        Inherits RowModel
        Implements IEditCommit

        Private _text As String = ""
        Private _displayedText As String = ""
        Private ReadOnly _directPickers As New ObservableCollection(Of PickerModel)()
        Private ReadOnly _overflowPickers As New ObservableCollection(Of PickerModel)()
        Private _hasOverflowPickers As Boolean

        Protected Sub New(setting As PickSettingBase, scope As RowScope)
            MyBase.New(setting, scope)
            Me.Placeholder = setting.Placeholder
            Me.LtrValue = setting.LtrValue
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Stacked
            End Get
        End Property

        Public Property Text As String
            Get
                Return _text
            End Get
            Set(value As String)
                Dim typed As String = If(value, "")
                If String.Equals(_text, typed, StringComparison.Ordinal) Then Return
                _text = typed
                RaiseChanged(NameOf(Text))
                If CanType Then IsEditing = True
            End Set
        End Property

        Public MustOverride ReadOnly Property CanType As Boolean

        Public ReadOnly Property IsReadOnly As Boolean
            Get
                Return Not CanType
            End Get
        End Property

        Public ReadOnly Property Placeholder As String
        Public ReadOnly Property LtrValue As Boolean

        Public ReadOnly Property MoreCaption As String
            Get
                Return If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.More, "More")
            End Get
        End Property

        Public MustOverride ReadOnly Property Pickers As IReadOnlyList(Of PickerModel)

        Public ReadOnly Property DirectPickers As IReadOnlyList(Of PickerModel)
            Get
                Return _directPickers
            End Get
        End Property

        Public ReadOnly Property OverflowPickers As IReadOnlyList(Of PickerModel)
            Get
                Return _overflowPickers
            End Get
        End Property

        Public ReadOnly Property HasOverflowPickers As Boolean
            Get
                Return _hasOverflowPickers
            End Get
        End Property

        Protected ReadOnly Property DisplayedText As String
            Get
                Return _displayedText
            End Get
        End Property

        Protected Sub SetDisplayedText(text As String)
            Dim normalized As String = If(text, "")
            _displayedText = normalized
            If Not String.Equals(_text, normalized, StringComparison.Ordinal) Then
                _text = normalized
                RaiseChanged(NameOf(Me.Text))
            End If
            IsEditing = False
        End Sub

        ''' <summary>Updates the observable direct/overflow collections in place so unchanged picker buttons keep their
        ''' containers and UIA AutomationId/Name across Reevaluate() calls (FMSWIN-1067).</summary>
        Protected Sub SyncPickerCollections()
            Dim list As IReadOnlyList(Of PickerModel) = Pickers
            Dim hasOverflow As Boolean = list.Count >= 3
            Dim targetDirect As IReadOnlyList(Of PickerModel) = If(hasOverflow,
                New PickerModel() {list(0)},
                list)
            Dim targetOverflow As IReadOnlyList(Of PickerModel) = If(hasOverflow,
                list.Skip(1).ToArray(),
                Array.Empty(Of PickerModel)())

            Dim directChanged As Boolean = SyncCollection(_directPickers, targetDirect)
            Dim overflowChanged As Boolean = SyncCollection(_overflowPickers, targetOverflow)
            If _hasOverflowPickers <> hasOverflow Then
                _hasOverflowPickers = hasOverflow
                RaiseChanged(NameOf(HasOverflowPickers))
            End If
            If directChanged OrElse overflowChanged Then
                RaiseChanged(NameOf(Pickers))
            End If
        End Sub

        Private Shared Function SyncCollection(target As ObservableCollection(Of PickerModel),
                                               desired As IReadOnlyList(Of PickerModel)) As Boolean
            Dim changed As Boolean = False
            For i As Integer = target.Count - 1 To 0 Step -1
                If Not desired.Contains(target(i)) Then
                    target.RemoveAt(i)
                    changed = True
                End If
            Next
            For i As Integer = 0 To desired.Count - 1
                Dim item As PickerModel = desired(i)
                If i < target.Count AndAlso Object.ReferenceEquals(target(i), item) Then Continue For
                Dim existing As Integer = target.IndexOf(item)
                If existing >= 0 Then
                    target.Move(existing, i)
                Else
                    target.Insert(i, item)
                End If
                changed = True
            Next
            Return changed
        End Function

        Public MustOverride Sub CommitEdit() Implements IEditCommit.CommitEdit
        Public MustOverride Sub CancelEdit() Implements IEditCommit.CancelEdit

    End Class

    Friend NotInheritable Class PickRowModel(Of T As Class)
        Inherits PickRowModel

        Private ReadOnly _setting As PickSetting(Of T)
        Private ReadOnly _allPickers As New List(Of Tuple(Of ValuePicker(Of T), PickerModel))()
        Private _current As T
        Private _unparsedText As String

        Public Sub New(setting As PickSetting(Of T), scope As RowScope)
            MyBase.New(setting, scope)
            _setting = setting
            If setting.Pickers IsNot Nothing Then
                For Each p As ValuePicker(Of T) In setting.Pickers
                    If p Is Nothing Then Continue For
                    Dim captured As ValuePicker(Of T) = p
                    Dim pm As New PickerModel(p.Id, p.Caption, p.Glyph, Function() RunPickerAsync(captured))
                    _allPickers.Add(Tuple.Create(p, pm))
                Next
            End If
            InitializeModel()
        End Sub

        Public Overrides ReadOnly Property CanType As Boolean
            Get
                Return _setting.Parse IsNot Nothing
            End Get
        End Property

        Public Overrides ReadOnly Property Pickers As IReadOnlyList(Of PickerModel)
            Get
                Dim shown As New List(Of PickerModel)()
                For Each pair As Tuple(Of ValuePicker(Of T), PickerModel) In _allPickers
                    If pair.Item2.IsShown Then shown.Add(pair.Item2)
                Next
                Return New ReadOnlyCollection(Of PickerModel)(shown)
            End Get
        End Property

        Protected Overrides Sub RegisterWithDrafts()
            Dim drafts As DraftSession = Scope.Drafts
            If drafts IsNot Nothing AndAlso drafts.IsDraft(Setting) Then
                drafts.Register(Me, Function() If(_setting.Read Is Nothing, CObj(Nothing), CObj(_setting.Read.Invoke())))
            End If
        End Sub

        Protected Overrides Sub ReadValue()
            _unparsedText = Nothing
            Dim drafts As DraftSession = Scope.Drafts
            If drafts IsNot Nothing AndAlso drafts.IsDraft(Setting) Then
                _current = drafts.Current(Of T)(Me)
                IsPending = drafts.IsChanged(Me)
            Else
                _current = If(_setting.Read Is Nothing, Nothing, _setting.Read.Invoke())
                IsPending = False
            End If
            Dim shown As String = If(_setting.Display IsNot Nothing, _setting.Display.Invoke(_current), If(_current Is Nothing, "", _current.ToString()))
            SetDisplayedText(shown)
        End Sub

        Public Overrides Sub Reevaluate()
            MyBase.Reevaluate()
            For Each pair As Tuple(Of ValuePicker(Of T), PickerModel) In _allPickers
                Dim desc As ValuePicker(Of T) = pair.Item1
                Dim pm As PickerModel = pair.Item2
                pm.IsShown = desc.VisibleWhen Is Nothing OrElse desc.VisibleWhen.Invoke()
                pm.DisabledReason = If(desc.DisabledReason Is Nothing, Nothing, desc.DisabledReason.Invoke())
            Next
            SyncPickerCollections()
        End Sub

        Friend Overrides Function Revalidate() As Boolean
            If _unparsedText IsNot Nothing AndAlso String.Equals(_unparsedText, Text, StringComparison.Ordinal) Then
                Refuse(UnrecognizedMessage())
                Return False
            End If
            If CanType AndAlso IsEditing Then
                CommitEdit()
                If _unparsedText IsNot Nothing Then Return False
            End If
            Dim check = _setting.Validate
            If check Is Nothing Then
                ClearRefusal()
                Return True
            End If
            Dim msg As String = check.Invoke(_current)
            If String.IsNullOrEmpty(msg) Then
                ClearRefusal()
                Return True
            End If
            Refuse(msg)
            Return False
        End Function

        Public Overrides Sub CommitEdit()
            If Not CanType OrElse Not IsEditing Then Return
            If String.Equals(Text, DisplayedText, StringComparison.Ordinal) Then
                _unparsedText = Nothing
                IsEditing = False
                Revalidate()
                Return
            End If
            Dim parsed As T = Nothing
            If Not String.IsNullOrEmpty(Text) Then
                parsed = _setting.Parse.Invoke(Text)
                If parsed Is Nothing Then
                    _unparsedText = Text
                    Refuse(UnrecognizedMessage())
                    Return
                End If
            End If
            _unparsedText = Nothing
            CommitPicked(parsed)
        End Sub

        Public Overrides Sub CancelEdit()
            _unparsedText = Nothing
            ClearRefusal()
            ReadValue()
        End Sub

        Private Async Function RunPickerAsync(picker As ValuePicker(Of T)) As Task
            If picker.Pick Is Nothing Then Return
            IsBusy = True
            Try
                Dim chosen As T = Await picker.Pick.Invoke(Scope.Session, _current)
                If chosen IsNot Nothing Then
                    CommitPicked(chosen)
                End If
            Catch
                Refuse(If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.CommandFailed, "Failed"))
            Finally
                IsBusy = False
            End Try
        End Function

        Private Sub CommitPicked(val As T)
            _unparsedText = Nothing
            Dim drafts As DraftSession = Scope.Drafts
            If drafts IsNot Nothing AndAlso drafts.IsDraft(Setting) Then
                drafts.SetPending(Me, val)
                _current = val
                Dim shown As String = If(_setting.Display IsNot Nothing, _setting.Display.Invoke(_current), If(_current Is Nothing, "", _current.ToString()))
                SetDisplayedText(shown)
                Dim check = _setting.Validate
                Dim msg As String = If(check Is Nothing, Nothing, check.Invoke(val))
                If String.IsNullOrEmpty(msg) Then ClearRefusal() Else Refuse(msg)
                IsPending = drafts.IsChanged(Me)
                Dim again = Scope.Reevaluate
                If again IsNot Nothing Then again.Invoke()
                Return
            End If

            Dim validate = _setting.Validate
            CommitPipeline.Run(Me,
                Function() If(validate Is Nothing, Nothing, validate.Invoke(val)),
                Sub()
                    If _setting.Write IsNot Nothing Then _setting.Write.Invoke(val)
                End Sub,
                Sub() ReadValue())
        End Sub

        Private Function UnrecognizedMessage() As String
            Return If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.ValueNotUnderstood, "Value not recognized")
        End Function

    End Class

    Friend NotInheritable Class ShortcutRowModel
        Inherits ValueRowModel(Of String)
        Implements IEditCommit

        Private ReadOnly _shortcut As ShortcutSetting
        Private _isCapturing As Boolean
        Private _pendingCombo As String

        Public Sub New(setting As ShortcutSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _shortcut = setting
            ChangeCommand = New DelegateUiCommand(Sub(p) BeginCapture())
            CancelCommand = New DelegateUiCommand(Sub(p) CancelCapture())
            ResetCommand = New DelegateUiCommand(Sub(p) ResetToDefault(), Function(p) CanReset)
            InitializeModel()
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Stacked
            End Get
        End Property

        Public Property IsCapturing As Boolean
            Get
                Return _isCapturing
            End Get
            Set(value As Boolean)
                If _isCapturing = value Then Return
                _isCapturing = value
                IsEditing = value
                RaiseChanged(NameOf(IsCapturing))
                RaiseChanged(NameOf(Shown))
                _shortcut.CaptureChanged?.Invoke(value)
            End Set
        End Property

        Public ReadOnly Property Shown As String
            Get
                Dim combo As String = If(_pendingCombo, If(Value, ""))
                If _shortcut.Display Is Nothing OrElse combo.Length = 0 Then Return combo
                Return If(_shortcut.Display.Invoke(combo), combo)
            End Get
        End Property

        Public ReadOnly Property CanReset As Boolean
            Get
                If _shortcut.Reset Is Nothing Then Return False
                If _shortcut.IsDefault IsNot Nothing AndAlso _shortcut.IsDefault.Invoke() Then Return False
                Return True
            End Get
        End Property

        Public ReadOnly Property CanClear As Boolean
            Get
                Return _shortcut.Clear IsNot Nothing AndAlso Not String.IsNullOrEmpty(Value)
            End Get
        End Property

        Public ReadOnly Property ChangeCaption As String
            Get
                Return If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.ChangeShortcut, "Change..")
            End Get
        End Property

        Public ReadOnly Property ResetCaption As String
            Get
                Return If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.Reset, "Reset")
            End Get
        End Property

        Public ReadOnly Property CancelCaption As String
            Get
                Return If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.Cancel, "Cancel")
            End Get
        End Property

        Public ReadOnly Property PressChordPrompt As String
            Get
                Return If(Scope.Host.Strings IsNot Nothing, Scope.Host.Strings.PressChord, "Press a key combination..")
            End Get
        End Property

        Public ReadOnly Property ChangeCommand As DelegateUiCommand
        Public ReadOnly Property CancelCommand As DelegateUiCommand
        Public ReadOnly Property ResetCommand As DelegateUiCommand

        Public Sub BeginCapture()
            _pendingCombo = Nothing
            ClearRefusal()
            IsCapturing = True
            RaiseChanged(NameOf(Shown))
        End Sub

        Public Sub TakeChord(chord As KeyChord)
            If Not _isCapturing Then Return
            Dim formatted As String = If(_shortcut.Format Is Nothing, Nothing, _shortcut.Format.Invoke(chord))
            If String.IsNullOrEmpty(formatted) Then Return

            _pendingCombo = formatted
            RaiseChanged(NameOf(Shown))

            Dim warning As String = If(_shortcut.Check Is Nothing, Nothing, _shortcut.Check.Invoke(formatted))
            If Not String.IsNullOrEmpty(warning) Then
                ShowWarning(warning)
            Else
                AcceptPending()
            End If
        End Sub

        Public Sub AcceptPending()
            If Not _isCapturing Then Return
            Dim toCommit As String = _pendingCombo
            _pendingCombo = Nothing
            IsCapturing = False
            ' A warning shown for the pending chord goes away with the confirmation.
            ClearRefusal()
            If String.IsNullOrEmpty(toCommit) Then
                RaiseChanged(NameOf(Shown))
                Return
            End If
            Commit(toCommit)
        End Sub

        ''' <summary>OK and Apply flush every row: a clean pending chord is saved, anything unconfirmed is dropped.</summary>
        Public Sub CommitEdit() Implements IEditCommit.CommitEdit
            If Not _isCapturing Then Return
            If Not String.IsNullOrEmpty(_pendingCombo) AndAlso
               String.IsNullOrEmpty(_shortcut.Check?.Invoke(_pendingCombo)) Then
                AcceptPending()
            Else
                CancelCapture()
            End If
        End Sub

        Public Sub CancelEdit() Implements IEditCommit.CancelEdit
            If _isCapturing Then CancelCapture()
        End Sub

        Friend Overrides Sub Close()
            CancelEdit()
            MyBase.Close()
        End Sub

        Public Sub CancelCapture()
            _pendingCombo = Nothing
            ClearRefusal()
            IsCapturing = False
            RaiseChanged(NameOf(Shown))
        End Sub

        Public Sub ResetToDefault()
            If _shortcut.Reset Is Nothing Then Return
            _pendingCombo = Nothing
            IsCapturing = False
            CommitPipeline.Run(Me, Nothing, Sub() _shortcut.Reset.Invoke(), Sub() ReadValue())
        End Sub

        Public Sub ClearBinding()
            If _shortcut.Clear Is Nothing Then Return
            _pendingCombo = Nothing
            IsCapturing = False
            CommitPipeline.Run(Me, Nothing, Sub() _shortcut.Clear.Invoke(), Sub() ReadValue())
        End Sub

        Public Overrides Sub Reevaluate()
            MyBase.Reevaluate()
            If Not _isCapturing Then
                ReadValue()
            End If
            RaiseChanged(NameOf(CanReset))
            ResetCommand.RaiseCanExecuteChanged()
        End Sub

        Protected Overrides Sub OnValueChanged()
            RaiseChanged(NameOf(Shown))
            RaiseChanged(NameOf(CanClear))
            RaiseChanged(NameOf(CanReset))
            ResetCommand.RaiseCanExecuteChanged()
        End Sub

    End Class

End Namespace
