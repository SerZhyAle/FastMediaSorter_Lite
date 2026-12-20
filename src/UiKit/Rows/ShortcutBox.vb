Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Automation.Provider
Imports System.Windows.Controls
Imports System.Windows.Input
Imports Sza.UiKit.Model

Namespace Rows

    Friend NotInheritable Class ChordEventArgs
        Inherits EventArgs

        Public Sub New(chord As KeyChord, key As Key, modifiers As ModifierKeys)
            Me.Chord = chord
            Me.Key = key
            Me.Modifiers = modifiers
        End Sub

        Public ReadOnly Property Chord As KeyChord
        Public ReadOnly Property Key As Key
        Public ReadOnly Property Modifiers As ModifierKeys
    End Class

    ''' <summary>One key cap rendered inside a <see cref="ShortcutBox"/> well.</summary>
    Friend NotInheritable Class ShortcutKeyCap

        Public Sub New(text As String, hasJoiner As Boolean)
            Me.Text = If(text, "")
            Me.HasJoiner = hasJoiner
        End Sub

        Public ReadOnly Property Text As String
        Public ReadOnly Property HasJoiner As Boolean

        Public ReadOnly Property Joiner As String
            Get
                Return "+"
            End Get
        End Property
    End Class

    Friend Class ShortcutBox
        Inherits Control

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(ShortcutBox),
                                                     New FrameworkPropertyMetadata(GetType(ShortcutBox)))
        End Sub

        Public Shared ReadOnly TextProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Text), GetType(String), GetType(ShortcutBox),
                                        New FrameworkPropertyMetadata("", AddressOf OnTextChanged))

        Private Shared ReadOnly KeyCapsPropertyKey As DependencyPropertyKey =
            DependencyProperty.RegisterReadOnly(NameOf(KeyCaps), GetType(IReadOnlyList(Of ShortcutKeyCap)), GetType(ShortcutBox),
                                                New FrameworkPropertyMetadata(Array.Empty(Of ShortcutKeyCap)()))

        Public Shared ReadOnly KeyCapsProperty As DependencyProperty = KeyCapsPropertyKey.DependencyProperty

        Public Shared ReadOnly IsCapturingProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(IsCapturing), GetType(Boolean), GetType(ShortcutBox),
                                        New FrameworkPropertyMetadata(False, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, AddressOf OnIsCapturingChanged))

        Public Shared ReadOnly PromptTextProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(PromptText), GetType(String), GetType(ShortcutBox),
                                        New FrameworkPropertyMetadata(""))

        ''' <summary>True = a key tester well (FMSWIN-0897): it listens while it holds the focus, every key but Tab is a
        ''' chord (Enter, Esc, Back and Delete included) and each one goes to <see cref="ChordCommand"/>.</summary>
        Public Shared ReadOnly TestsKeysProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(TestsKeys), GetType(Boolean), GetType(ShortcutBox),
                                        New FrameworkPropertyMetadata(False))

        Public Shared ReadOnly ChordCommandProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(ChordCommand), GetType(ICommand), GetType(ShortcutBox),
                                        New FrameworkPropertyMetadata(Nothing))

        Public Property TestsKeys As Boolean
            Get
                Return CBool(GetValue(TestsKeysProperty))
            End Get
            Set(value As Boolean)
                SetValue(TestsKeysProperty, value)
            End Set
        End Property

        ''' <summary>Receives each chord pressed in a key tester well, as a boxed <see cref="KeyChord"/>.</summary>
        Public Property ChordCommand As ICommand
            Get
                Return TryCast(GetValue(ChordCommandProperty), ICommand)
            End Get
            Set(value As ICommand)
                SetValue(ChordCommandProperty, value)
            End Set
        End Property

        Public Property Text As String
            Get
                Return TryCast(GetValue(TextProperty), String)
            End Get
            Set(value As String)
                SetValue(TextProperty, value)
            End Set
        End Property

        Public ReadOnly Property KeyCaps As IReadOnlyList(Of ShortcutKeyCap)
            Get
                Return DirectCast(GetValue(KeyCapsProperty), IReadOnlyList(Of ShortcutKeyCap))
            End Get
        End Property

        ''' <summary>Splits a displayed chord into individual key-cap labels, keeping a literal "+" key
        ''' ("+", "Num +", "Ctrl+Num +", "Ctrl++") intact.</summary>
        Friend Shared Function SplitChord(text As String) As IReadOnlyList(Of String)
            If String.IsNullOrWhiteSpace(text) Then Return Array.Empty(Of String)()
            Dim s As String = text.Trim()
            Dim caps As New List(Of String)()
            Dim segStart As Integer = 0
            For i As Integer = 0 To s.Length - 1
                If s(i) = "+"c Then
                    Dim before As String = s.Substring(segStart, i - segStart).Trim()
                    Dim after As String = s.Substring(i + 1).Trim()
                    If before.Length > 0 AndAlso after.Length > 0 Then
                        caps.Add(before)
                        segStart = i + 1
                    End If
                End If
            Next
            Dim tail As String = s.Substring(segStart).Trim()
            If tail.Length > 0 Then caps.Add(tail)
            Return caps
        End Function

        Public Property IsCapturing As Boolean
            Get
                Return CBool(GetValue(IsCapturingProperty))
            End Get
            Set(value As Boolean)
                SetValue(IsCapturingProperty, value)
            End Set
        End Property

        Public Property PromptText As String
            Get
                Return TryCast(GetValue(PromptTextProperty), String)
            End Get
            Set(value As String)
                SetValue(PromptTextProperty, value)
            End Set
        End Property

        Public Event ChordPressed As EventHandler(Of ChordEventArgs)

        Protected Overrides Sub OnPreviewKeyDown(e As KeyEventArgs)
            MyBase.OnPreviewKeyDown(e)
            If TestsKeys Then
                TestKey(e)
                Return
            End If
            If Not IsCapturing Then Return

            Dim key As Key = If(e.Key = Key.System, e.SystemKey, e.Key)
            Dim mods As ModifierKeys = Keyboard.Modifiers
            Dim model As ShortcutRowModel = TryCast(DataContext, ShortcutRowModel)

            If mods = ModifierKeys.None Then
                If key = Key.Enter Then
                    If model IsNot Nothing Then model.AcceptPending()
                    e.Handled = True
                    Return
                End If
                If key = Key.Escape OrElse key = Key.Tab Then
                    If model IsNot Nothing Then model.CancelCapture()
                    e.Handled = (key = Key.Escape)
                    Return
                End If
                If key = Key.Back OrElse key = Key.Delete Then
                    If model IsNot Nothing AndAlso model.CanClear Then
                        model.ClearBinding()
                        e.Handled = True
                        Return
                    End If
                End If
            ElseIf mods = ModifierKeys.Shift AndAlso key = Key.Tab Then
                If model IsNot Nothing Then model.CancelCapture()
                Return
            End If

            If IsModifierOnly(key) Then
                e.Handled = True
                Return
            End If

            Dim chord As KeyChord = ChordOf(key, mods)

            RaiseEvent ChordPressed(Me, New ChordEventArgs(chord, key, mods))
            If model IsNot Nothing Then model.TakeChord(chord)
            e.Handled = True
        End Sub

        ''' <summary>The chord of a key and the modifiers held with it.</summary>
        Friend Shared Function ChordOf(key As Key, mods As ModifierKeys) As KeyChord
            Dim vk As Integer = KeyInterop.VirtualKeyFromKey(key)
            Return New KeyChord With {
                .VirtualKey = vk,
                .Control = (mods And ModifierKeys.Control) = ModifierKeys.Control,
                .Alt = (mods And ModifierKeys.Alt) = ModifierKeys.Alt,
                .Shift = (mods And ModifierKeys.Shift) = ModifierKeys.Shift,
                .Windows = (mods And ModifierKeys.Windows) = ModifierKeys.Windows,
                .Extended = IsExtendedKeyMessage(vk)
            }
        End Function

        ''' <summary>FMSWIN-0908: WPF reports keypad Enter as Key.Return, so the extended-key flag is read from
        ''' the raw key-down message being dispatched (lParam bit 24), when that message is for this key.</summary>
        Friend Shared Function IsExtendedKeyMessage(vk As Integer) As Boolean
            Const WM_KEYDOWN As Integer = &H100
            Const WM_SYSKEYDOWN As Integer = &H104
            Dim msg As System.Windows.Interop.MSG = System.Windows.Interop.ComponentDispatcher.CurrentKeyboardMessage
            If msg.message <> WM_KEYDOWN AndAlso msg.message <> WM_SYSKEYDOWN Then Return False
            If (msg.wParam.ToInt64() And &HFFL) <> (vk And &HFF) Then Return False
            Return (msg.lParam.ToInt64() And &H1000000L) <> 0L
        End Function

        ''' <summary>A key of a tester well: Tab (alone or with Shift) leaves the well, a modifier alone waits for its
        ''' partner, anything else is a chord for <see cref="ChordCommand"/>.</summary>
        Private Sub TestKey(e As KeyEventArgs)
            Dim key As Key = If(e.Key = Key.System, e.SystemKey, e.Key)
            If key = Key.ImeProcessed Then key = e.ImeProcessedKey
            Dim mods As ModifierKeys = Keyboard.Modifiers
            If key = Key.Tab AndAlso (mods = ModifierKeys.None OrElse mods = ModifierKeys.Shift) Then Return
            If key = Key.None OrElse IsModifierOnly(key) Then
                e.Handled = True
                Return
            End If

            Dim chord As KeyChord = ChordOf(key, mods)
            RaiseEvent ChordPressed(Me, New ChordEventArgs(chord, key, mods))
            Dim command As ICommand = ChordCommand
            Dim boxed As Object = chord
            If command IsNot Nothing AndAlso command.CanExecute(boxed) Then command.Execute(boxed)
            e.Handled = True
        End Sub

        Protected Overrides Sub OnGotKeyboardFocus(e As KeyboardFocusChangedEventArgs)
            MyBase.OnGotKeyboardFocus(e)
            If TestsKeys Then IsCapturing = True
        End Sub

        Protected Overrides Sub OnLostKeyboardFocus(e As KeyboardFocusChangedEventArgs)
            MyBase.OnLostKeyboardFocus(e)
            If IsCapturing Then
                Dim model As ShortcutRowModel = TryCast(DataContext, ShortcutRowModel)
                If model IsNot Nothing Then model.CancelCapture() Else IsCapturing = False
            End If
        End Sub

        Private Shared Sub OnTextChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim box As ShortcutBox = TryCast(d, ShortcutBox)
            If box Is Nothing Then Return
            box.UpdateKeyCaps()
        End Sub

        Private Sub UpdateKeyCaps()
            Dim labels As IReadOnlyList(Of String) = SplitChord(Text)
            If labels.Count = 0 Then
                SetValue(KeyCapsPropertyKey, Array.Empty(Of ShortcutKeyCap)())
                Return
            End If
            Dim parts(labels.Count - 1) As ShortcutKeyCap
            For i As Integer = 0 To labels.Count - 1
                parts(i) = New ShortcutKeyCap(labels(i), i > 0)
            Next
            SetValue(KeyCapsPropertyKey, DirectCast(parts, IReadOnlyList(Of ShortcutKeyCap)))
        End Sub

        Private Shared Sub OnIsCapturingChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim box As ShortcutBox = TryCast(d, ShortcutBox)
            If box Is Nothing Then Return
            If CBool(e.NewValue) Then
                box.Focus()
            End If
        End Sub

        Private Shared Function IsModifierOnly(key As Key) As Boolean
            Select Case key
                Case Key.LeftCtrl, Key.RightCtrl, Key.LeftAlt, Key.RightAlt,
                     Key.LeftShift, Key.RightShift, Key.LWin, Key.RWin, Key.System
                    Return True
                Case Else
                    Return False
            End Select
        End Function

        Protected Overrides Function OnCreateAutomationPeer() As AutomationPeer
            Return New ShortcutBoxAutomationPeer(Me)
        End Function

    End Class

    ''' <summary>UIA peer of the shortcut well: a read-only edit whose value is the chord shown, or the capture prompt while capturing.</summary>
    Friend NotInheritable Class ShortcutBoxAutomationPeer
        Inherits FrameworkElementAutomationPeer
        Implements IValueProvider

        Public Sub New(owner As ShortcutBox)
            MyBase.New(owner)
        End Sub

        Protected Overrides Function GetAutomationControlTypeCore() As AutomationControlType
            Return AutomationControlType.Edit
        End Function

        Protected Overrides Function GetClassNameCore() As String
            Return NameOf(ShortcutBox)
        End Function

        Protected Overrides Function GetChildrenCore() As List(Of AutomationPeer)
            Return New List(Of AutomationPeer)()
        End Function

        Public Overrides Function GetPattern(patternInterface As PatternInterface) As Object
            If patternInterface = PatternInterface.Value Then Return Me
            Return MyBase.GetPattern(patternInterface)
        End Function

        Public ReadOnly Property IsReadOnly As Boolean Implements IValueProvider.IsReadOnly
            Get
                Return True
            End Get
        End Property

        Public ReadOnly Property Value As String Implements IValueProvider.Value
            Get
                Dim box As ShortcutBox = DirectCast(Owner, ShortcutBox)
                Dim shown As String = If(box.IsCapturing, box.PromptText, box.Text)
                Return If(shown, "")
            End Get
        End Property

        Public Sub SetValue(value As String) Implements IValueProvider.SetValue
            Throw New ElementNotEnabledException()
        End Sub
    End Class

End Namespace
