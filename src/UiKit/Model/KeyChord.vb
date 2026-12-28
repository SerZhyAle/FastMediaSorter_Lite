Namespace Model

    Public Structure KeyChord
        Public VirtualKey As Integer
        Public Control As Boolean
        Public Alt As Boolean
        Public Shift As Boolean
        Public Windows As Boolean
        ''' <summary>The key message carried the extended-key flag (lParam bit 24): keypad Enter is
        ''' VK_RETURN with this flag set (INPUT-CHORD token NumpadEnter). False by default, so every
        ''' existing chord keeps its meaning; <see cref="ToKeyData"/> ignores it.</summary>
        Public Extended As Boolean

        ''' <summary>Key code, Shift = &amp;H10000, Control = &amp;H20000, Alt = &amp;H40000 - the bit layout of
        ''' System.Windows.Forms.Keys, as an Integer. The Windows key has no bit there and is dropped.</summary>
        Public Function ToKeyData() As Integer
            Dim result As Integer = VirtualKey And &HFFFF
            If Shift Then result = result Or &H10000
            If Control Then result = result Or &H20000
            If Alt Then result = result Or &H40000
            Return result
        End Function

        ''' <summary>Parses a stored INPUT-CHORD 0.8 keyboard chord token into a <see cref="KeyChord"/>.
        ''' Accepts modifier aliases and case-insensitive spellings, collapses duplicate modifiers and
        ''' empty segments, and rejects unknown tokens, missing triggers, multiple triggers, and mouse tokens.</summary>
        Friend Shared Function TryParseToken(token As String, ByRef chord As KeyChord) As Boolean
            chord = Nothing
            If String.IsNullOrWhiteSpace(token) Then Return False

            Dim ctrl As Boolean
            Dim shift As Boolean
            Dim alt As Boolean
            Dim win As Boolean
            Dim hasTrigger As Boolean
            Dim vk As Integer
            Dim extended As Boolean

            For Each rawPart As String In token.Split("+"c)
                Dim part As String = rawPart.Trim()
                If part.Length = 0 Then Continue For

                Dim lower As String = part.ToLowerInvariant()
                Select Case lower
                    Case "ctrl", "control"
                        ctrl = True
                    Case "shift"
                        shift = True
                    Case "alt"
                        alt = True
                    Case "win", "meta", "super"
                        win = True
                    Case Else
                        If hasTrigger Then Return False
                        If Not TryParseTriggerToken(part, lower, vk, extended) Then Return False
                        hasTrigger = True
                End Select
            Next

            If Not hasTrigger Then Return False
            chord = New KeyChord With {
                .VirtualKey = vk,
                .Control = ctrl,
                .Shift = shift,
                .Alt = alt,
                .Windows = win,
                .Extended = extended
            }
            Return True
        End Function

        ''' <summary>Formats this chord using the canonical INPUT-CHORD 0.8 ASCII token rules
        ''' (modifier order Ctrl, Shift, Alt, Win, then the canonical trigger name). Returns empty
        ''' when the trigger virtual key is outside the canonical vocabulary.</summary>
        Friend Function ToCanonicalToken() As String
            Dim trigger As String = CanonicalTriggerName(VirtualKey, Extended)
            If trigger.Length = 0 Then Return String.Empty
            Dim text As New Text.StringBuilder(32)
            If Control Then text.Append("Ctrl+")
            If Shift Then text.Append("Shift+")
            If Alt Then text.Append("Alt+")
            If Windows Then text.Append("Win+")
            text.Append(trigger)
            Return text.ToString()
        End Function

        Private Shared Function TryParseTriggerToken(part As String, lower As String, ByRef vk As Integer, ByRef extended As Boolean) As Boolean
            vk = 0
            extended = False

            If part.Length = 1 Then
                Dim ch As Char = part(0)
                If ch >= "0"c AndAlso ch <= "9"c Then
                    vk = &H30 + (AscW(ch) - AscW("0"c))
                    Return True
                End If
                If ch >= "A"c AndAlso ch <= "Z"c Then
                    vk = &H41 + (AscW(ch) - AscW("A"c))
                    Return True
                End If
                If ch >= "a"c AndAlso ch <= "z"c Then
                    vk = &H41 + (AscW(ch) - AscW("a"c))
                    Return True
                End If
                Return False
            End If

            If lower(0) = "f"c AndAlso (lower.Length = 2 OrElse lower.Length = 3) Then
                Dim fNum As Integer = 0
                If lower.Length = 2 AndAlso lower(1) >= "1"c AndAlso lower(1) <= "9"c Then
                    fNum = AscW(lower(1)) - AscW("0"c)
                ElseIf lower.Length = 3 AndAlso lower(1) = "1"c AndAlso lower(2) >= "0"c AndAlso lower(2) <= "9"c Then
                    fNum = 10 + (AscW(lower(2)) - AscW("0"c))
                ElseIf lower.Length = 3 AndAlso lower(1) = "2"c AndAlso lower(2) >= "0"c AndAlso lower(2) <= "4"c Then
                    fNum = 20 + (AscW(lower(2)) - AscW("0"c))
                End If
                If fNum >= 1 AndAlso fNum <= 24 Then
                    vk = &H70 + (fNum - 1)
                    Return True
                End If
                Return False
            End If

            If lower.Length = 7 AndAlso lower.StartsWith("numpad", StringComparison.Ordinal) AndAlso
               lower(6) >= "0"c AndAlso lower(6) <= "9"c Then
                vk = &H60 + (AscW(lower(6)) - AscW("0"c))
                Return True
            End If

            Select Case lower
                Case "space" : vk = &H20 : Return True
                Case "enter", "return" : vk = &H0D : extended = False : Return True
                Case "numpadenter" : vk = &H0D : extended = True : Return True
                Case "tab" : vk = &H09 : Return True
                Case "esc", "escape" : vk = &H1B : Return True
                Case "backspace" : vk = &H08 : Return True
                Case "delete", "del" : vk = &H2E : Return True
                Case "insert", "ins" : vk = &H2D : Return True
                Case "home" : vk = &H24 : Return True
                Case "end" : vk = &H23 : Return True
                Case "pageup", "pgup" : vk = &H21 : Return True
                Case "pagedown", "pgdn" : vk = &H22 : Return True
                Case "printscreen", "prtsc", "prtscn" : vk = &H2C : Return True
                Case "left" : vk = &H25 : Return True
                Case "up" : vk = &H26 : Return True
                Case "right" : vk = &H27 : Return True
                Case "down" : vk = &H28 : Return True
                Case "numpadmultiply" : vk = &H6A : Return True
                Case "numpadadd" : vk = &H6B : Return True
                Case "numpadsubtract" : vk = &H6D : Return True
                Case "numpaddecimal" : vk = &H6E : Return True
                Case "numpaddivide" : vk = &H6F : Return True
                Case "bracketleft" : vk = &HDB : Return True
                Case "bracketright" : vk = &HDD : Return True
                Case "period" : vk = &HBE : Return True
                Case "comma" : vk = &HBC : Return True
                Case "equal" : vk = &HBB : Return True
                Case "minus" : vk = &HBD : Return True
                Case "backslash" : vk = &HDC : Return True
                Case "backquote" : vk = &HC0 : Return True
                Case "intlbackslash" : vk = &HE2 : Return True
                Case "mediaplaypause" : vk = &HB3 : Return True
                Case "mediatracknext" : vk = &HB0 : Return True
                Case "mediatrackprevious" : vk = &HB1 : Return True
                Case "audiovolumeup" : vk = &HAF : Return True
                Case "audiovolumedown" : vk = &HAE : Return True
                Case "audiovolumemute" : vk = &HAD : Return True
                Case Else : Return False
            End Select
        End Function

        Private Shared Function CanonicalTriggerName(virtualKey As Integer, extended As Boolean) As String
            If virtualKey >= &H30 AndAlso virtualKey <= &H39 Then Return ChrW(virtualKey).ToString()
            If virtualKey >= &H41 AndAlso virtualKey <= &H5A Then Return ChrW(virtualKey).ToString()
            If virtualKey >= &H70 AndAlso virtualKey <= &H87 Then Return "F" & CStr(virtualKey - &H70 + 1)
            If virtualKey >= &H60 AndAlso virtualKey <= &H69 Then Return "Numpad" & ChrW(AscW("0"c) + (virtualKey - &H60))

            Select Case virtualKey
                Case &H20 : Return "Space"
                Case &H0D : Return If(extended, "NumpadEnter", "Enter")
                Case &H09 : Return "Tab"
                Case &H1B : Return "Esc"
                Case &H08 : Return "Backspace"
                Case &H2E : Return "Delete"
                Case &H2D : Return "Insert"
                Case &H24 : Return "Home"
                Case &H23 : Return "End"
                Case &H21 : Return "PageUp"
                Case &H22 : Return "PageDown"
                Case &H2C : Return "PrintScreen"
                Case &H25 : Return "Left"
                Case &H26 : Return "Up"
                Case &H27 : Return "Right"
                Case &H28 : Return "Down"
                Case &H6A : Return "NumpadMultiply"
                Case &H6B : Return "NumpadAdd"
                Case &H6D : Return "NumpadSubtract"
                Case &H6E : Return "NumpadDecimal"
                Case &H6F : Return "NumpadDivide"
                Case &HDB : Return "BracketLeft"
                Case &HDD : Return "BracketRight"
                Case &HBE : Return "Period"
                Case &HBC : Return "Comma"
                Case &HBB : Return "Equal"
                Case &HBD : Return "Minus"
                Case &HDC : Return "Backslash"
                Case &HC0 : Return "Backquote"
                Case &HE2 : Return "IntlBackslash"
                Case &HB3 : Return "MediaPlayPause"
                Case &HB0 : Return "MediaTrackNext"
                Case &HB1 : Return "MediaTrackPrevious"
                Case &HAF : Return "AudioVolumeUp"
                Case &HAE : Return "AudioVolumeDown"
                Case &HAD : Return "AudioVolumeMute"
                Case Else : Return String.Empty
            End Select
        End Function
    End Structure

End Namespace
