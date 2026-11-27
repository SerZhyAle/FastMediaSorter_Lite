Option Strict On

Imports Fms.UiKit.Dialogs
Imports Fms.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class AnswerRulesFacts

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

End Class
