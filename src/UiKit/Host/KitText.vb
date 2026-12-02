Imports System.Text

Namespace Host

    Public NotInheritable Class KitText

        Private Sub New()
        End Sub

        ''' <summary>A WinForms-marked caption as WPF access text: "&amp;x" -> "_x", "&amp;&amp;" -> "&amp;", "_" -> "__".
        ''' A "&amp;" before white space marks nothing and stays (the product name carries one). Nothing or "" returns "".</summary>
        Public Shared Function ToAccessText(caption As String) As String
            If String.IsNullOrEmpty(caption) Then Return ""
            Dim sb As New StringBuilder(caption.Length + 4)
            Dim i As Integer = 0
            While i < caption.Length
                Dim ch As Char = caption(i)
                If ch = "_"c Then
                    sb.Append("__")
                    i += 1
                ElseIf ch = "&"c Then
                    If i + 1 < caption.Length Then
                        Dim nxt As Char = caption(i + 1)
                        If nxt = "&"c Then
                            sb.Append("&"c)
                            i += 2
                        ElseIf Char.IsWhiteSpace(nxt) Then
                            sb.Append("&"c)
                            i += 1
                        Else
                            sb.Append("_"c)
                            If nxt = "_"c Then
                                sb.Append("__")
                            Else
                                sb.Append(nxt)
                            End If
                            i += 2
                        End If
                    Else
                        sb.Append("&"c)
                        i += 1
                    End If
                Else
                    sb.Append(ch)
                    i += 1
                End If
            End While
            Return sb.ToString()
        End Function

        ''' <summary>The caption with its marker removed: "&amp;x" -> "x", "&amp;&amp;" -> "&amp;"; a "&amp;" before white space
        ''' stays; underscores untouched.</summary>
        Public Shared Function PlainText(caption As String) As String
            If String.IsNullOrEmpty(caption) Then Return ""
            Dim sb As New StringBuilder(caption.Length)
            Dim i As Integer = 0
            While i < caption.Length
                Dim ch As Char = caption(i)
                If ch = "&"c AndAlso i + 1 < caption.Length AndAlso Not Char.IsWhiteSpace(caption(i + 1)) Then
                    sb.Append(caption(i + 1))
                    i += 2
                Else
                    sb.Append(ch)
                    i += 1
                End If
            End While
            Return sb.ToString()
        End Function

    End Class

End Namespace
