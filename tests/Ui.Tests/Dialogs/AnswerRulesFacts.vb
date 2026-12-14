Option Strict On

Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class AnswerRulesFacts

    <Fact>
    Public Sub Every_line_of_a_wrapped_answer_group_finishes_at_the_reading_end()
        Sta.Run(
            Sub()
                Dim panel As New EndWrapPanel()
                For Each side As Double In {100.0, 100.0, 60.0}
                    panel.Children.Add(New Border With {.Width = side, .Height = 20})
                Next
                panel.Measure(New Size(210, 200))
                panel.Arrange(New Rect(0, 0, 210, panel.DesiredSize.Height))

                Dim slots = panel.Children.Cast(Of FrameworkElement)().
                    Select(Function(child) LayoutInformation.GetLayoutSlot(child)).ToArray()
                Assert.Equal({10.0, 110.0, 150.0}, slots.Select(Function(slot) slot.X).ToArray())
                Assert.Equal({0.0, 0.0, 20.0}, slots.Select(Function(slot) slot.Y).ToArray())
            End Sub)
    End Sub

    <Fact>
    Public Sub Reading_order_vectors_match_G37()
        Dim pair = {
            New DialogAnswer("cancel", "Отмена", AnswerRole.Cancel),
            New DialogAnswer("ok", "ОК", AnswerRole.Affirmative)
        }
        Assert.Equal({0, 1}, AnswerRules.Order(pair))

        Dim triple = {
            New DialogAnswer("ok", "ОК", AnswerRole.Affirmative),
            New DialogAnswer("cancel", "Отмена", AnswerRole.Cancel),
            New DialogAnswer("apply", "Применить", AnswerRole.Apply)
        }
        Assert.Equal({1, 2, 0}, AnswerRules.Order(triple))

        Dim four = {
            New DialogAnswer("help", "Подробнее", AnswerRole.Other),
            New DialogAnswer("no", "Нет", AnswerRole.Negative),
            New DialogAnswer("cancel", "Отмена", AnswerRole.Cancel),
            New DialogAnswer("yes", "Да", AnswerRole.Affirmative)
        }
        Assert.Equal({0, 2, 1, 3}, AnswerRules.Order(four))
    End Sub

    <Fact>
    Public Sub Default_is_never_destructive_and_cancel_index_matches_rules()
        Dim destructiveDef = {
            New DialogAnswer("cancel", "Отмена", AnswerRole.Cancel),
            New DialogAnswer("del", "Удалить", AnswerRole.Destructive) With {.IsDefault = True}
        }
        Assert.Equal(0, AnswerRules.DefaultIndex(destructiveDef))
        Assert.NotEmpty(AnswerRules.Problems(destructiveDef))

        Dim singleAns = {New DialogAnswer("ok", "ОК", AnswerRole.Affirmative)}
        Assert.Equal(0, AnswerRules.CancelIndex(singleAns))

        Dim twoNoCancel = {
            New DialogAnswer("yes", "Да", AnswerRole.Affirmative),
            New DialogAnswer("no", "Нет", AnswerRole.Negative)
        }
        Assert.Equal(-1, AnswerRules.CancelIndex(twoNoCancel))

        Dim twoDefaults = {
            New DialogAnswer("a", "A", AnswerRole.Affirmative) With {.IsDefault = True},
            New DialogAnswer("b", "B", AnswerRole.Cancel) With {.IsDefault = True}
        }
        Assert.NotEmpty(AnswerRules.Problems(twoDefaults))
    End Sub

    <Fact>
    Public Sub Reading_end_answers_forbid_glyphs_while_Other_allows_them()
        Dim otherWithGlyph = {
            New DialogAnswer("open", "Открыть", AnswerRole.Other) With {.Glyph = "nav.open-external"},
            New DialogAnswer("cancel", "Отмена", AnswerRole.Cancel) With {.IsDefault = True}
        }
        Assert.Empty(AnswerRules.Problems(otherWithGlyph))

        For Each role As AnswerRole In {AnswerRole.Cancel, AnswerRole.Negative, AnswerRole.Apply, AnswerRole.Affirmative, AnswerRole.Destructive}
            Dim bad = {New DialogAnswer("id", "Caption", role) With {.Glyph = "action.confirm"}}
            Assert.NotEmpty(AnswerRules.Problems(bad))
        Next
    End Sub

End Class
