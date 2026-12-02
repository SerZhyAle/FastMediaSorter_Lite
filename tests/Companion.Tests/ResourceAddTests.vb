Option Strict On

Imports FastMediaSorterCompanion
Imports Xunit

<Collection("manager-welcome")>
Public Class ResourceAddTests

    <Fact>
    Public Sub Four_steps_are_rerunnable_and_never_offered_for_forwards_or_a_shut_exchange_gate()
        For Each entry As ResourceAddEntry In [Enum].GetValues(Of ResourceAddEntry)()
            Assert.Equal(If(entry = ResourceAddEntry.Forwarded, 0, 4), ResourceAddModel.Steps(entry, True).Length)
        Next
        Assert.Empty(ResourceAddModel.Steps(ResourceAddEntry.Exchange, False))
        Assert.Equal(ResourceAddStep.Pick, ResourceAddModel.Start(ResourceAddEntry.EmptyList))
        Assert.Equal(ResourceAddStep.Pick, ResourceAddModel.Start(ResourceAddEntry.Welcome))
        Assert.Equal(ResourceAddStep.Introduction, ResourceAddModel.Start(ResourceAddEntry.AddButton))
        Assert.True(ResourceAddModel.EmptyHint(0))
        Assert.False(ResourceAddModel.EmptyHint(1))
        Assert.False(ResourceAddModel.CanAdvance(ResourceAddStep.Pick, False, False, False))
    End Sub

    <Fact>
    Public Sub Finish_uses_real_block_words()
        For Each block In {ExchangePublishBlock.ServerDown, ExchangePublishBlock.PinLocked, ExchangePublishBlock.NoAddress, ExchangePublishBlock.NoShares}
            Dim result As New ResourceAddResult With {.Added = True, .Delivery = ResourceAddDelivery.NoPhone, .Publication = ExchangePublishText.StateBlocked(block)}
            Assert.Contains(ExchangePublishText.StateBlocked(block), ResourceAddText.Finish(result))
        Next
    End Sub

    <Fact>
    Public Sub The_single_commit_uses_existing_engines_and_never_logs_values_or_creates_a_welcome_marker()
        Dim commands = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("Core\FolderCommands.vb"))
        Dim add = ExchangeTestSupport.MethodBody(commands, "Friend Async Function AddAsync(")
        Assert.True(add.IndexOf("_store.TrySetParams(", StringComparison.Ordinal) > 0)
        Assert.True(add.IndexOf("_store.TrySetParams(", StringComparison.Ordinal) < add.IndexOf("beforeApply.Invoke()", StringComparison.Ordinal))
        Assert.True(add.IndexOf("beforeApply.Invoke()", StringComparison.Ordinal) < add.IndexOf("_apply(", StringComparison.Ordinal))
        For Each source In {"Core\ResourceAddActions.vb", "Core\ResourceAddText.vb", "Core\FolderCommands.vb"}
            Dim code = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource(source))
            Assert.DoesNotContain("AppFileLogger", code)
            Assert.DoesNotContain("SaveSetting", code)
            Assert.DoesNotContain("Welcome_", code)
            Assert.DoesNotContain("New Share_Enable_Form", code)
        Next
        Dim controller = ExchangeTestSupport.ReadSource("Core\ShareController.vb")
        Assert.True(controller.IndexOf("If Not startServing Then Return", StringComparison.Ordinal) < controller.IndexOf("Dim startResp", StringComparison.Ordinal))
    End Sub

End Class
