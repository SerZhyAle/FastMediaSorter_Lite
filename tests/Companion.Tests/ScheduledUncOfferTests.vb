Option Strict On

Imports System.Linq
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>
''' Contract SCHEDULED-OPERATIONS rule 31 group (ticket FMSWIN-0956): the offer to save the network path of a mapped drive
''' letter while a service is registered for the store. The drive lookup, the registration and the answer are seams, so
''' no test touches the machine's drives or its services.
''' </summary>
Public Class ScheduledUncOfferTests

    Private Shared Function Resolve(path As String) As String
        Return If(path.StartsWith("Z:", StringComparison.Ordinal), "\\nas\media" & path.Substring(2), "")
    End Function

    Private Shared Function Draft() As ScheduledOperationDraft
        Return New ScheduledOperationDraft With {
            .Action = ScheduledAction.Copy,
            .Source = New ScheduledLocation With {.Path = "Z:\Photos"},
            .Destination = New ScheduledLocation With {.Path = "D:\Backup"}}
    End Function

    Private Shared Function Context(registered As Boolean, replace As Boolean, asked As List(Of QuestionDialog)) As ScheduledUiContext
        Return New ScheduledUiContext With {
            .ReadServiceRegistered = Function() registered,
            .ReadUniversalPath = AddressOf Resolve,
            .AnswerUncOffer = Function(question)
                                  asked.Add(question)
                                  Return replace
                              End Function}
    End Function

    <Fact>
    Public Sub OnlyMappedLettersAreCandidates()
        Dim found = ScheduledUncOffer.Candidates(New ScheduledLocation With {.Path = "Z:\Photos"},
                                                 New ScheduledLocation With {.Path = "D:\Backup"}, AddressOf Resolve)

        Assert.Equal("\\nas\media\Photos", Assert.Single(found).NetworkPath)
    End Sub

    <Fact>
    Public Sub TheQuestionKeepsTheLetterByDefault()
        Dim found = ScheduledUncOffer.Candidates(New ScheduledLocation With {.Path = "Z:\Photos"}, Nothing, AddressOf Resolve)

        Dim question = ScheduledUncOffer.Question(found)

        Assert.False(question.Answers.Single(Function(a) a.IsDefault).Id = ScheduledUncOffer.ReplaceAnswer)
    End Sub

    <Theory>
    <InlineData(True, True, "\\nas\media\Photos", 1)>
    <InlineData(True, False, "Z:\Photos", 1)>
    <InlineData(False, True, "Z:\Photos", 0)>
    Public Async Function ThePathChangesOnlyOnAYes(registered As Boolean, replace As Boolean, expected As String, questions As Integer) As Task
        Dim asked As New List(Of QuestionDialog)
        Dim operation = Draft()

        Await ScheduledOperationEditor.OfferUncPathsAsync(Context(registered, replace, asked), operation, Nothing)

        Assert.Equal(expected, operation.Source.Path)
        Assert.Equal(questions, asked.Count)
    End Function

End Class
