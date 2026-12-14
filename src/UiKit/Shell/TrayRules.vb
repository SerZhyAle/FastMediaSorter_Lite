Namespace Shell

    ''' <summary>What the user did with the tray icon.</summary>
    Friend Enum TraySignal
        None
        Click
        DoubleClick
        Menu
        BalloonClick
    End Enum

    ''' <summary>Rules of the tray icon that need no window and no native call.</summary>
    Friend NotInheritable Class TrayRules

        ' The text fields of NOTIFYICONDATAW, each without its closing zero.
        Friend Const ToolTipLimit As Integer = 127
        Friend Const BalloonTitleLimit As Integer = 63
        Friend Const BalloonTextLimit As Integer = 255

        Private Const DirectoryHeader As Integer = 6
        Private Const DirectoryEntry As Integer = 16

        Private Sub New()
        End Sub

        ''' <summary>The text cut to what the shell holds, never through the middle of a surrogate pair.
        ''' Nothing gives an empty string.</summary>
        Friend Shared Function Fit(text As String, limit As Integer) As String
            If String.IsNullOrEmpty(text) OrElse limit <= 0 Then Return ""
            If text.Length <= limit Then Return text
            Dim keep As Integer = limit
            If Char.IsHighSurrogate(text(keep - 1)) Then keep -= 1
            Return text.Substring(0, keep)
        End Function

        ''' <summary>Where the picture to draw at this size lies in an .ico file: the narrowest one at least
        ''' that wide, else the widest, and among equals the one with more colours. False for bytes that are
        ''' not an .ico file or hold no whole picture.</summary>
        Friend Shared Function FindIconFrame(ico As Byte(), wanted As Integer,
                                             ByRef offset As Integer, ByRef length As Integer) As Boolean
            offset = 0
            length = 0
            If ico Is Nothing OrElse ico.Length < DirectoryHeader Then Return False
            If BitConverter.ToUInt16(ico, 0) <> 0US OrElse BitConverter.ToUInt16(ico, 2) <> 1US Then Return False

            Dim count As Integer = BitConverter.ToUInt16(ico, 4)
            Dim bestWidth As Integer = 0
            Dim bestBits As Integer = 0
            For index As Integer = 0 To count - 1
                Dim entry As Integer = DirectoryHeader + index * DirectoryEntry
                If entry + DirectoryEntry > ico.Length Then Exit For
                ' A width byte of zero means 256.
                Dim width As Integer = If(ico(entry) = 0, 256, CInt(ico(entry)))
                Dim bits As Integer = BitConverter.ToUInt16(ico, entry + 6)
                Dim size As Long = BitConverter.ToUInt32(ico, entry + 8)
                Dim start As Long = BitConverter.ToUInt32(ico, entry + 12)
                If size = 0L OrElse start + size > ico.Length Then Continue For
                If bestWidth <> 0 AndAlso Not IsBetterFrame(width, bits, bestWidth, bestBits, wanted) Then Continue For
                bestWidth = width
                bestBits = bits
                offset = CInt(start)
                length = CInt(size)
            Next
            Return bestWidth <> 0
        End Function

        Private Shared Function IsBetterFrame(width As Integer, bits As Integer, bestWidth As Integer,
                                              bestBits As Integer, wanted As Integer) As Boolean
            If width = bestWidth Then Return bits > bestBits
            Dim covers As Boolean = width >= wanted
            If covers <> (bestWidth >= wanted) Then Return covers
            Return If(covers, width < bestWidth, width > bestWidth)
        End Function

    End Class

    ''' <summary>Reads the messages the shell sends for a version 4 notification icon. It keeps what it needs
    ''' to tell the second half of a double-click, and the second message of the Enter key, from a new click.</summary>
    Friend NotInheritable Class TrayInput

        Friend Const ContextMenuMessage As Integer = &H7B
        Friend Const LeftDownMessage As Integer = &H201
        Friend Const LeftDoubleClickMessage As Integer = &H203
        Friend Const SelectMessage As Integer = &H400
        Friend Const KeySelectMessage As Integer = &H401
        Friend Const BalloonClickMessage As Integer = &H405

        ''' <summary>The Enter key sends its message twice, one right after the other.</summary>
        Friend Const KeyRepeatMilliseconds As Long = 100L

        Private _afterDoubleClick As Boolean
        Private _lastKeySelect As Long?

        ''' <param name="message">The low word of the callback's lParam.</param>
        ''' <param name="now">A millisecond clock that only goes forward.</param>
        Friend Function Read(message As Integer, now As Long) As TraySignal
            Select Case message
                Case LeftDownMessage
                    ' A new press: whatever follows belongs to it, even if the double-click was never released
                    ' over the icon.
                    _afterDoubleClick = False
                    Return TraySignal.None
                Case LeftDoubleClickMessage
                    _afterDoubleClick = True
                    Return TraySignal.DoubleClick
                Case SelectMessage
                    If _afterDoubleClick Then
                        _afterDoubleClick = False
                        Return TraySignal.None
                    End If
                    Return TraySignal.Click
                Case KeySelectMessage
                    Dim repeated As Boolean = _lastKeySelect.HasValue AndAlso now - _lastKeySelect.Value < KeyRepeatMilliseconds
                    _lastKeySelect = now
                    Return If(repeated, TraySignal.None, TraySignal.Click)
                Case ContextMenuMessage
                    Return TraySignal.Menu
                Case BalloonClickMessage
                    Return TraySignal.BalloonClick
                Case Else
                    Return TraySignal.None
            End Select
        End Function

    End Class

End Namespace
