Imports System.Diagnostics
Imports System.Windows.Input
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Rows

    ''' <summary>The "Press a key" tester row: a well that listens while it holds the focus, and one line that says what
    ''' the pressed chord does in the host's key map. Keeps no value of its own.</summary>
    Friend NotInheritable Class KeyTesterRowModel
        Inherits RowModel

        Private _tester As KeyTesterSetting
        Private _isListening As Boolean
        Private _shown As String = ""
        Private _result As String = ""
        Private _isBound As Boolean

        Public Sub New(setting As KeyTesterSetting, scope As RowScope)
            MyBase.New(setting, scope)
            _tester = setting
            TestCommand = New DelegateUiCommand(Sub(p) TakeBoxed(p))
            InitializeModel()
        End Sub

        Public Overrides ReadOnly Property Arrangement As RowArrangement
            Get
                Return RowArrangement.Stacked
            End Get
        End Property

        Public ReadOnly Property TestCommand As DelegateUiCommand

        ''' <summary>True while the well holds the focus: every key but Tab is a chord to test.</summary>
        Public Property IsListening As Boolean
            Get
                Return _isListening
            End Get
            Set(value As Boolean)
                If _isListening = value Then Return
                _isListening = value
                IsEditing = value
                RaiseChanged(NameOf(IsListening))
            End Set
        End Property

        ''' <summary>The last chord pressed, as the host shows it; "" before the first press.</summary>
        Public ReadOnly Property Shown As String
            Get
                Return _shown
            End Get
        End Property

        ''' <summary>What the last chord does; "" before the first press.</summary>
        Public ReadOnly Property Result As String
            Get
                Return _result
            End Get
        End Property

        Public ReadOnly Property HasResult As Boolean
            Get
                Return _result.Length > 0
            End Get
        End Property

        ''' <summary>True when the host's key map has an action on the last chord.</summary>
        Public ReadOnly Property IsBound As Boolean
            Get
                Return _isBound
            End Get
        End Property

        Public ReadOnly Property ResultId As String
            Get
                Return Id & ".result"
            End Get
        End Property

        Public ReadOnly Property PromptText As String
            Get
                Return TesterWords().TesterPrompt
            End Get
        End Property

        Friend Overrides Sub Rebind(setting As SettingBase)
            Dim fresh As KeyTesterSetting = TryCast(setting, KeyTesterSetting)
            If fresh Is Nothing OrElse Object.ReferenceEquals(fresh, _tester) Then Return
            _tester = fresh
            Adopt(fresh)
        End Sub

        Protected Overrides Sub ReadValue()
        End Sub

        Private Sub TakeBoxed(parameter As Object)
            If TypeOf parameter Is KeyChord Then Test(DirectCast(parameter, KeyChord))
        End Sub

        ''' <summary>Looks one pressed chord up in the host's key map and shows the answer.</summary>
        Public Sub Test(chord As KeyChord)
            Dim words As IKitKeyTesterStrings = TesterWords()
            Dim text As String = ShowChord(chord)
            Dim answer As String = Nothing
            Dim bound As Boolean = False

            If String.IsNullOrEmpty(text) Then
                answer = words.TesterUnreadable
            Else
                Dim action As String = Nothing
                If _tester.Lookup IsNot Nothing Then
                    Try
                        action = _tester.Lookup.Invoke(chord)
                    Catch ex As Exception
                        Trace.TraceWarning("KeyTesterSetting.Lookup failed for " & Id & ": " & ex.GetType().Name)
                        action = Nothing
                    End Try
                End If
                If String.IsNullOrWhiteSpace(action) Then
                    answer = words.TesterNothing(text)
                Else
                    answer = action
                    bound = True
                End If
            End If

            _shown = If(text, "")
            _result = If(answer, "")
            _isBound = bound
            RaiseChanged(NameOf(Shown))
            RaiseChanged(NameOf(Result))
            RaiseChanged(NameOf(HasResult))
            RaiseChanged(NameOf(IsBound))
        End Sub

        Private Function ShowChord(chord As KeyChord) As String
            Dim own As String = Nothing
            If _tester.Format IsNot Nothing Then
                Try
                    own = _tester.Format.Invoke(chord)
                Catch ex As Exception
                    Trace.TraceWarning("KeyTesterSetting.Format failed for " & Id & ": " & ex.GetType().Name)
                    own = Nothing
                End Try
            End If
            If Not String.IsNullOrEmpty(own) Then Return own
            Return FormatChord(chord)
        End Function

        Private Function TesterWords() As IKitKeyTesterStrings
            Return KitKeyTesterWords.For(Scope.Host.Strings)
        End Function

        ''' <summary>The kit's own spelling of a chord: modifiers in the Windows order, then the key.</summary>
        Friend Shared Function FormatChord(chord As KeyChord) As String
            Dim name As String = KeyName(chord.VirtualKey)
            If String.IsNullOrEmpty(name) Then Return ""
            Dim text As String = ""
            If chord.Control Then text &= "Ctrl+"
            If chord.Alt Then text &= "Alt+"
            If chord.Shift Then text &= "Shift+"
            If chord.Windows Then text &= "Win+"
            Return text & name
        End Function

        Private Shared Function KeyName(virtualKey As Integer) As String
            If virtualKey <= 0 Then Return ""
            Dim k As Key = KeyInterop.KeyFromVirtualKey(virtualKey)
            If k = Key.None Then Return ""
            If k >= Key.D0 AndAlso k <= Key.D9 Then Return CStr(CInt(k) - CInt(Key.D0))
            If k >= Key.NumPad0 AndAlso k <= Key.NumPad9 Then Return "Num " & CStr(CInt(k) - CInt(Key.NumPad0))
            Select Case k
                Case Key.Return : Return "Enter"
                Case Key.Escape : Return "Esc"
                Case Key.Back : Return "Backspace"
                Case Key.Prior : Return "Page Up"
                Case Key.Next : Return "Page Down"
                Case Key.Add : Return "Num +"
                Case Key.Subtract : Return "Num -"
                Case Key.Multiply : Return "Num *"
                Case Key.Divide : Return "Num /"
                Case Key.Decimal : Return "Num ."
                Case Key.Capital : Return "Caps Lock"
                Case Key.Snapshot : Return "Print Screen"
                Case Key.Scroll : Return "Scroll Lock"
                Case Key.Space : Return "Space"
                Case Else : Return k.ToString()
            End Select
        End Function

    End Class

End Namespace
