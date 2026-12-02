Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Reflection
Imports System.Windows.Forms
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Ticket 239 CR-13 (owner decision Q239-2, ANYWHERE-ACCESS amendment L): the guest invitation and the link with a password are
''' shown as NOT AVAILABLE - one line of reason, no date - and nothing is created behind them, until the file server can confine a
''' login to one folder. ONE compile-time constant (<see cref="OutwardAccessFeatures.Offered"/>) is read by every entry point; the
''' engine (ExchangePublisher's link and guest methods, ExchangeSealedAccess) and ITS tests are not touched.
''' The language of the process is global, so this class shares the UI-language collection with the other text tests.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class OutwardAccessGateTests

    ' ---------------------------------------------------------------- the constant and its test seam

    <Fact>
    Public Sub The_gate_is_closed_in_this_build()
        ' Pinned on purpose: it flips only together with this test, after the worker confines a login to one folder (WORKER-IPC proposal).
        Assert.False(OutwardAccessFeatures.Offered)
        Assert.False(OutwardAccessFeatures.IsOffered())
    End Sub

    <Fact>
    Public Sub IsOffered_follows_the_flow_scope_and_goes_back_when_it_is_disposed()
        Assert.False(OutwardAccessFeatures.IsOffered())
        Using OutwardAccessFeatures.ForFlow(True)
            Assert.True(OutwardAccessFeatures.IsOffered())
            Using OutwardAccessFeatures.ForFlow(False)
                Assert.False(OutwardAccessFeatures.IsOffered())
            End Using
            Assert.True(OutwardAccessFeatures.IsOffered(), "the inner scope must restore the outer one")
        End Using
        Assert.False(OutwardAccessFeatures.IsOffered())
    End Sub

    <Fact>
    Public Sub The_flow_scope_of_one_thread_is_not_seen_by_another()
        Dim seenElsewhere As Boolean? = Nothing
        Using OutwardAccessFeatures.ForFlow(True)
            Dim other As New System.Threading.Thread(Sub() seenElsewhere = OutwardAccessFeatures.IsOffered())
            ' a thread started from this flow inherits it (that is how the UI tests run); a thread that is not started from it does not
            System.Threading.ExecutionContext.SuppressFlow()
            Try
                other.Start()
            Finally
                System.Threading.ExecutionContext.RestoreFlow()
            End Try
            Assert.True(other.Join(5000))
        End Using
        Assert.True(seenElsewhere.HasValue AndAlso Not seenElsewhere.Value, "a thread outside the flow must see the build's own value")
    End Sub

    ' ---------------------------------------------------------------- every entry point reads the gate

    <Theory>
    <InlineData("Core\ExchangePublishText.vb")>
    <InlineData("Ui\Dialogs\LinkDialogs.vb")>
    <InlineData("Ui\Pages\PublishingPage.vb")>
    <InlineData("Ui\Dialogs\Server\InvitationDialogs.vb")>
    <InlineData("Ui\Dialogs\Server\ServerDialogs.vb")>
    Public Sub Each_entry_point_reads_the_one_gate(relative As String)
        Dim code As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource(relative))
        Assert.Contains("OutwardAccessFeatures.IsOffered()", code)
    End Sub

    <Fact>
    Public Async Function LinkDialogs_SaveAsync_refuses_with_the_gate_reason_while_closed() As System.Threading.Tasks.Task
        Dim model As New ExchangePublishingPageModel(Function() Nothing)
        Dim generated As New System.Runtime.CompilerServices.StrongBox(Of String)()
        Dim draft As New Fms.UiKit.Model.DraftValues()
        Dim result As Fms.UiKit.Model.DraftResult = Await LinkDialogs.SaveAsync(model, "Photos", draft, generated, System.Threading.CancellationToken.None)
        Assert.False(result.IsApplied)
        Assert.Equal(OutwardAccessFeatures.Reason(), Assert.Single(result.Issues).Message)
        Assert.Null(generated.Value)
    End Function

    <Fact>
    Public Sub No_other_source_file_creates_a_link_or_a_guest_invitation_without_asking_the_gate()
        ' The engine itself (ExchangePublisher) defines the methods and stays as it is; every OTHER file that calls one of them is an
        ' entry point and has to name the gate, so a new button cannot open the feature again by accident.
        Dim calls As String() = {".CreateLinkAsync(", ".RotateLinkAsync(", "CreateInvitationAsync(""guest"""}
        Dim offenders As New List(Of String)()
        For Each file As String In ExchangeTestSupport.CompanionSources()
            Dim name As String = IO.Path.GetFileName(file)
            If String.Equals(name, "ExchangePublisher.vb", StringComparison.OrdinalIgnoreCase) Then Continue For
            Dim code As String = ExchangeTestSupport.CodeOnly(IO.File.ReadAllText(file))
            If calls.Any(Function(c) code.Contains(c)) AndAlso Not code.Contains("OutwardAccessFeatures") Then offenders.Add(name)
        Next
        Assert.True(offenders.Count = 0, "creates outward access without the gate: " & String.Join(", ", offenders))
    End Sub

    ' ---------------------------------------------------------------- the words

    <Fact>
    Public Sub The_link_note_is_the_reason_while_the_gate_is_closed_and_the_old_promise_when_it_is_open()
        Assert.Equal(OutwardAccessFeatures.Reason(), ExchangePublishText.LinkNote())
        Using OutwardAccessFeatures.ForFlow(True)
            Dim open As String = ExchangePublishText.LinkNote()
            Assert.False(String.IsNullOrWhiteSpace(open))
            Assert.NotEqual(OutwardAccessFeatures.Reason(), open)
        End Using
    End Sub

    <Fact>
    Public Sub The_reason_is_one_line_without_a_date_and_is_translated_into_all_13_languages()
        Dim saved As String = Localization.CurrentCode
        Try
            Assert.Equal(13, Localization.Codes.Length)
            Dim russian As String = ReasonIn("ru")
            Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
            For Each code As String In Localization.Codes
                Dim text As String = ReasonIn(code)
                Assert.False(String.IsNullOrWhiteSpace(text), code & ": empty")
                Assert.DoesNotContain(vbLf, text)
                Assert.DoesNotContain(vbCr, text)
                Assert.DoesNotContain("...", text)
                Assert.False(text.Any(Function(c) Char.IsDigit(c)), code & ": a date or a number in the reason")
                If code <> "ru" Then Assert.NotEqual(russian, text)
                Assert.True(seen.Add(text), code & ": the same sentence as another language")
            Next
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

    Private Shared Function ReasonIn(code As String) As String
        Localization.CurrentCode = code
        Return OutwardAccessFeatures.Reason()
    End Function

    <Fact>
    Public Sub The_new_group_title_is_translated_into_every_language()
        Dim saved As String = Localization.CurrentCode
        Try
            For Each code As String In Localization.Codes
                Localization.CurrentCode = code
                Dim title As String = Localization.T("Гостевое приглашение")
                Assert.False(String.IsNullOrWhiteSpace(title), code)
                If code <> "ru" Then Assert.NotEqual("Гостевое приглашение", title)
            Next
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

    <Fact>
    Public Sub The_old_claim_that_the_guest_account_is_bound_to_this_folder_is_gone_from_the_program()
        For Each file As String In ExchangeTestSupport.CompanionSources()
            Dim text As String = IO.File.ReadAllText(file)
            Assert.DoesNotContain("доступна только эта папка", text)
            Assert.DoesNotContain("Гостевое приглашение для этой папки", text)
        Next
    End Sub

End Class
