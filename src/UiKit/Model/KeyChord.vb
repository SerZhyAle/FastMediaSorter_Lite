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
    End Structure

End Namespace
