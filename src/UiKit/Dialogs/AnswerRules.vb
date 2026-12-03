Imports Fms.UiKit.Host
Imports Fms.UiKit.Model

Namespace Dialogs

    ''' <summary>Pure rules for the dialog answer bar (G37, R-15, BUTTONS 2.0).</summary>
    Friend NotInheritable Class AnswerRules
        Private Sub New()
        End Sub

        ''' <summary>Drawing order in reading direction: Other (declared order), then at reading end
        ''' Cancel, Negative, Apply, Affirmative, Destructive.</summary>
        Friend Shared Function Order(answers As IReadOnlyList(Of DialogAnswer)) As Integer()
            If answers Is Nothing OrElse answers.Count = 0 Then Return Array.Empty(Of Integer)()
            Return Enumerable.Range(0, answers.Count).
                OrderBy(Function(i) RankOf(answers(i).Role)).
                ThenBy(Function(i) i).
                ToArray()
        End Function

        ''' <summary>The index Enter runs: declared IsDefault unless Destructive or disabled; else first enabled
        ''' Affirmative; else first enabled Cancel; else first enabled non-destructive; never a Destructive or
        ''' disabled answer.</summary>
        Friend Shared Function DefaultIndex(answers As IReadOnlyList(Of DialogAnswer)) As Integer
            If answers Is Nothing OrElse answers.Count = 0 Then Return -1
            For i As Integer = 0 To answers.Count - 1
                If answers(i).Enabled AndAlso answers(i).IsDefault AndAlso answers(i).Role <> AnswerRole.Destructive Then
                    Return i
                End If
            Next
            For i As Integer = 0 To answers.Count - 1
                If answers(i).Enabled AndAlso answers(i).Role = AnswerRole.Affirmative Then Return i
            Next
            For i As Integer = 0 To answers.Count - 1
                If answers(i).Enabled AndAlso answers(i).Role = AnswerRole.Cancel Then Return i
            Next
            For i As Integer = 0 To answers.Count - 1
                If answers(i).Enabled AndAlso answers(i).Role <> AnswerRole.Destructive Then Return i
            Next
            Return -1
        End Function

        ''' <summary>The index Esc and close box run: first Cancel; with exactly one answer, 0; else -1.</summary>
        Friend Shared Function CancelIndex(answers As IReadOnlyList(Of DialogAnswer)) As Integer
            If answers Is Nothing OrElse answers.Count = 0 Then Return -1
            For i As Integer = 0 To answers.Count - 1
                If answers(i).Role = AnswerRole.Cancel Then Return i
            Next
            If answers.Count = 1 Then Return 0
            Return -1
        End Function

        ''' <summary>Problems reported by model check M21: empty answers, two defaults, a Destructive or disabled
        ''' default, or OnPress on the Cancel role.</summary>
        Friend Shared Function Problems(answers As IReadOnlyList(Of DialogAnswer)) As IReadOnlyList(Of String)
            Dim issues As New List(Of String)()
            If answers Is Nothing OrElse answers.Count = 0 Then
                issues.Add("No answers declared.")
                Return issues
            End If
            Dim defaultCount As Integer = 0
            For Each a As DialogAnswer In answers
                If a Is Nothing Then
                    issues.Add("Null answer entry.")
                    Continue For
                End If
                If a.OnPress IsNot Nothing AndAlso a.Role = AnswerRole.Cancel Then
                    issues.Add("Cancel answer cannot declare OnPress: " & a.Id)
                End If
                If a.Role <> AnswerRole.Other AndAlso Not String.IsNullOrEmpty(a.Glyph) Then
                    issues.Add("Reading-end answer must not declare a glyph: " & a.Id)
                End If
                If a.IsDefault Then
                    defaultCount += 1
                    If a.Role = AnswerRole.Destructive Then
                        issues.Add("Destructive answer cannot be default: " & a.Id)
                    End If
                    If Not a.Enabled Then
                        issues.Add("Disabled answer cannot be default: " & a.Id)
                    End If
                End If
            Next
            If defaultCount > 1 Then
                issues.Add("More than one default answer declared.")
            End If
            Return issues
        End Function

        ''' <summary>Default answers when DialogSpec.Answers is Nothing.</summary>
        Friend Shared Function Defaults(spec As DialogSpec, strings As IKitStrings) As DialogAnswer()
            Dim okText As String = If(strings?.Ok, "OK")
            Dim acceptText As String = If(String.IsNullOrEmpty(spec?.AcceptCaption), okText, spec.AcceptCaption)
            Dim cancelText As String = If(strings?.Cancel, "Cancel")
            Dim closeText As String = If(strings?.Close, "Close")
            Dim saveText As String = If(strings?.Save, "Save")

            If TypeOf spec Is QuestionDialog Then
                Return {New DialogAnswer("ok", acceptText, AnswerRole.Affirmative) With {.IsDefault = True}}
            End If
            If TypeOf spec Is ProgressDialog Then
                Dim p = DirectCast(spec, ProgressDialog)
                If p.CanCancel Then
                    Return {New DialogAnswer("cancel", cancelText, AnswerRole.Cancel)}
                End If
                Return Array.Empty(Of DialogAnswer)()
            End If
            If TypeOf spec Is ReportDialog Then
                Dim r = DirectCast(spec, ReportDialog)
                Dim list As New List(Of DialogAnswer)()
                If r.CopyText IsNot Nothing Then
                    list.Add(New DialogAnswer("copy", If(strings?.Copy, "Copy"), AnswerRole.Other) With {.Glyph = "action.copy"})
                End If
                list.Add(New DialogAnswer("close", closeText, AnswerRole.Cancel) With {.IsDefault = True})
                Return list.ToArray()
            End If
            If TypeOf spec Is SecretDialog Then
                Return {
                    New DialogAnswer("cancel", cancelText, AnswerRole.Cancel),
                    New DialogAnswer("ok", acceptText, AnswerRole.Affirmative) With {.IsDefault = True}
                }
            End If
            If TypeOf spec Is EditorDialog Then
                Dim ed = DirectCast(spec, EditorDialog)
                Return {
                    New DialogAnswer("cancel", cancelText, AnswerRole.Cancel),
                    New DialogAnswer("save", If(String.IsNullOrEmpty(ed.SaveCaption), saveText, ed.SaveCaption), AnswerRole.Affirmative) With {.IsDefault = True}
                }
            End If
            If TypeOf spec Is PickerDialog Then
                Dim p = DirectCast(spec, PickerDialog)
                If p.Kind = PickerKind.LivePreview Then
                    Return {New DialogAnswer("cancel", cancelText, AnswerRole.Cancel) With {.IsDefault = True}}
                End If
                Dim list As New List(Of DialogAnswer)()
                If p.ExtraAnswer IsNot Nothing Then list.Add(p.ExtraAnswer)
                list.Add(New DialogAnswer("cancel", cancelText, AnswerRole.Cancel))
                list.Add(New DialogAnswer("ok", acceptText, AnswerRole.Affirmative) With {.IsDefault = True})
                Return list.ToArray()
            End If
            If TypeOf spec Is HandOverDialog Then
                Return {New DialogAnswer("close", closeText, AnswerRole.Cancel) With {.IsDefault = True}}
            End If
            Return {New DialogAnswer("ok", acceptText, AnswerRole.Affirmative) With {.IsDefault = True}}
        End Function

        Private Shared Function RankOf(role As AnswerRole) As Integer
            Select Case role
                Case AnswerRole.Other : Return 0
                Case AnswerRole.Cancel : Return 1
                Case AnswerRole.Negative : Return 2
                Case AnswerRole.Apply : Return 3
                Case AnswerRole.Affirmative : Return 4
                Case AnswerRole.Destructive : Return 5
                Case Else : Return 0
            End Select
        End Function

    End Class

End Namespace
