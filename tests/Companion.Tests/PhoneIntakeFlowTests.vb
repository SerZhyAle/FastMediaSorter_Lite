Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Ticket FMSWIN-0400, part 11-E1: the phone-code intake without a window - what a paste, a file and a failed read say, and
''' what a hand-over answers. The relay and the clipboard are recorders: no fact starts a viewer, touches the clipboard, opens a
''' window or reads the registry. The read and failure-text facts are those of the old intake form, pointed at the flow.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class PhoneIntakeFlowTests

    Private Const Secret As String = "intake-secret-4410"

    ''' <summary>What the recorders were handed and how often.</summary>
    Private NotInheritable Class Recorder
        Friend ReadOnly CodesRelayed As New List(Of String)()
        Friend ReadOnly FilesRelayed As New List(Of String)()
        Friend ReadOnly OnClipboard As New List(Of String)()
        Friend Relay As PhoneCodeRelay.RelayOutcome = PhoneCodeRelay.RelayOutcome.Delivered
        Friend ClipboardAccepts As Boolean = True

        Friend Function Flow() As PhoneIntakeFlow
            Return New PhoneIntakeFlow(Function() "",
                Function(code As String)
                    CodesRelayed.Add(code)
                    Return Task.FromResult(Relay)
                End Function,
                Function(path As String)
                    FilesRelayed.Add(path)
                    Return Task.FromResult(Relay)
                End Function,
                Function(code As String)
                    OnClipboard.Add(code)
                    Return ClipboardAccepts
                End Function)
        End Function
    End Class

    ' Built once: the document carries createdAt to the second, so a second build can differ from the first.
    Private Shared ReadOnly BuiltCode As New Lazy(Of String)(AddressOf BuildValidCode)

    Private Shared Function ValidCode() As String
        Return BuiltCode.Value
    End Function

    Private Shared Function BuildValidCode() As String
        Dim status As New WorkerStatus With {
            .Running = True, .ListenPort = 2222, .Username = "fms", .Password = Secret,
            .Fingerprint = "SHA256:8f6TQvCbXjDMOyu4A9JzKcWlEHmR5pNsGgVaU2wYqhk",
            .Roots = New List(Of ShareFolder) From {New ShareFolder With {.name = "Photos", .hostPath = "C:\__fms_intake__\Photos"}},
            .Reachability = New WorkerReachability With {.LanAddress = "192.168.1.50"}}
        Return ShareConfigBuilder.Build(status, includeExternal:=False,
            perRootParams:=New Dictionary(Of String, ShareRootParams) From {{"C:\__fms_intake__\Photos", New ShareRootParams()}}).ConfigJson
    End Function

    Private Shared Function Flow() As PhoneIntakeFlow
        Return New Recorder().Flow()
    End Function

    ' ---- reading --------------------------------------------------------------------

    <Fact>
    Public Sub Nothing_typed_is_the_idle_prompt_and_not_an_error()
        For Each text As String In New String() {Nothing, "", "   ", vbCrLf}
            Dim read As IntakeRead = Flow().FromText(text)
            Assert.False(read.Succeeded)
            Assert.True(read.IsIdle)
            Assert.Equal(PhoneIntakeText.Idle(), read.Failure)
        Next
    End Sub

    <Fact>
    Public Sub A_valid_code_is_read_trimmed_and_held()
        Dim read As IntakeRead = Flow().FromText("  " & ValidCode() & vbCrLf)
        Assert.True(read.Succeeded)
        Assert.Equal(IntakeRead.ReadKind.Code, read.Kind)
        Assert.Equal(ValidCode(), read.Code)
        Assert.DoesNotContain(Secret, read.ToString())
    End Sub

    <Fact>
    Public Sub Text_that_is_no_code_says_so_and_holds_nothing()
        Dim read As IntakeRead = Flow().FromText("this is not a connection code")
        Assert.False(read.Succeeded)
        Assert.False(read.IsIdle)
        Assert.Equal(PhoneIntakeText.Unreadable(), read.Failure)
        Assert.Equal("", read.Code)
    End Sub

    <Fact>
    Public Sub The_failure_sentence_is_the_readers_own_detail_else_the_class_of_failure()
        Assert.Equal("the decoder said so", PhoneIntakeFlow.FailureText(New FmsConfigReadResult With {.Failure = FmsConfigFailure.Empty, .Detail = "the decoder said so"}))
        Assert.Equal(PhoneIntakeText.UpdateRequired(), PhoneIntakeFlow.FailureText(New FmsConfigReadResult With {.Failure = FmsConfigFailure.UpdateRequired}))
        Assert.Equal(PhoneIntakeText.Unreadable(), PhoneIntakeFlow.FailureText(New FmsConfigReadResult With {.Failure = FmsConfigFailure.InvalidJson}))
        Assert.Equal(PhoneIntakeText.Unreadable(), PhoneIntakeFlow.FailureText(Nothing))
    End Sub

    <Fact>
    Public Sub A_file_is_checked_by_the_one_reader_and_kept_as_a_path()
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-intake-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(dir)
        Try
            Dim good As String = Path.Combine(dir, "good.fmscfg")
            File.WriteAllText(good, ValidCode())
            Dim junk As String = Path.Combine(dir, "junk.txt")
            File.WriteAllText(junk, "nothing of the kind")
            Dim newer As String = Path.Combine(dir, "newer.fmscfg")
            File.WriteAllText(newer, ValidCode().Replace("""schemaVersion"":1", """schemaVersion"":9"))

            Dim read As IntakeRead = Flow().FromFile(good)
            Assert.True(read.Succeeded)
            Assert.Equal(IntakeRead.ReadKind.File, read.Kind)
            Assert.Equal(good, read.Path)
            Assert.Equal("", read.Code)

            Assert.Equal(PhoneIntakeText.Unreadable(), Flow().FromFile(junk).Failure)
            Assert.Equal(PhoneIntakeText.UpdateRequired(), Flow().FromFile(newer).Failure)
            Assert.False(Flow().FromFile(Path.Combine(dir, "missing.fmscfg")).Succeeded)
        Finally
            Directory.Delete(dir, recursive:=True)
        End Try
    End Sub

    <Fact>
    Public Sub A_drop_takes_the_first_supported_file()
        Assert.Equal("b.fmscfg", PhoneIntakeFlow.SupportedFile(New String() {"a.exe", "b.fmscfg", "c.png"}))
        Assert.Equal("shot.PNG", PhoneIntakeFlow.SupportedFile(New String() {"shot.PNG"}))
        Assert.Null(PhoneIntakeFlow.SupportedFile(New String() {"a.exe", "b.zip"}))
        Assert.Null(PhoneIntakeFlow.SupportedFile(Nothing))
    End Sub

    ' ---- the sentences ---------------------------------------------------------------

    <Fact>
    Public Sub The_sentences_name_the_viewer_from_ProductNames_and_never_spell_it()
        Dim withName As String() = {PhoneIntakeText.Busy(), PhoneIntakeText.Delivered(), PhoneIntakeText.NoViewer(),
                                    PhoneIntakeText.ViewerNotCapable(), PhoneIntakeText.UpdateRequired()}
        For Each text As String In withName
            Assert.Contains(ProductNames.Compact, text)
            Assert.DoesNotContain("{0}", text)
        Next
        For Each text As String In New String() {PhoneIntakeText.Idle(), PhoneIntakeText.ClipboardBusy(), PhoneIntakeText.Unreadable()}
            Assert.NotEqual("", text)
        Next
        ' the name is a value of the sentence: the source of the flow types it nowhere (comments aside)
        Dim code As String = String.Join(vbLf, ExchangeTestSupport.ReadSource("Core\PhoneIntakeFlow.vb").Split({vbCrLf, vbLf}, StringSplitOptions.None).
            Where(Function(l) Not l.TrimStart().StartsWith("'", StringComparison.Ordinal)))
        Assert.DoesNotContain("Fast Media Sorter", code)
    End Sub

    ' ---- the hand-over ---------------------------------------------------------------

    <Fact>
    Public Async Function A_delivered_code_closes_the_window_and_is_cleared() As Task
        Dim rec As New Recorder()
        Dim read As IntakeRead = rec.Flow().FromText(ValidCode())
        Dim outcome As IntakeOutcome = Await rec.Flow().SendAsync(read)
        Assert.Equal(IntakeOutcomeKind.Delivered, outcome.Kind)
        Assert.True(outcome.ClosesWindow)
        Assert.Equal(PhoneIntakeText.Delivered(), outcome.Text)
        Assert.Equal(New String() {ValidCode()}, rec.CodesRelayed.ToArray())
        Assert.Empty(rec.OnClipboard)
        Assert.Equal("", read.Code)
        Assert.DoesNotContain(Secret, outcome.Text)
    End Function

    <Fact>
    Public Async Function No_viewer_puts_the_code_on_the_clipboard_and_says_so() As Task
        Dim rec As New Recorder() With {.Relay = PhoneCodeRelay.RelayOutcome.NoViewer}
        Dim read As IntakeRead = rec.Flow().FromText(ValidCode())
        Dim outcome As IntakeOutcome = Await rec.Flow().SendAsync(read)
        Assert.Equal(IntakeOutcomeKind.CodeOnClipboard, outcome.Kind)
        Assert.False(outcome.ClosesWindow)
        Assert.Equal(PhoneIntakeText.NoViewer(), outcome.Text)
        Assert.Equal(New String() {ValidCode()}, rec.OnClipboard.ToArray())
        Assert.Equal("", read.Code)
        Assert.DoesNotContain(Secret, outcome.Text)
    End Function

    <Fact>
    Public Async Function A_viewer_that_cannot_take_it_gets_its_own_sentence() As Task
        Dim rec As New Recorder() With {.Relay = PhoneCodeRelay.RelayOutcome.ViewerNotCapable}
        Dim outcome As IntakeOutcome = Await rec.Flow().SendAsync(rec.Flow().FromText(ValidCode()))
        Assert.Equal(IntakeOutcomeKind.CodeOnClipboard, outcome.Kind)
        Assert.Equal(PhoneIntakeText.ViewerNotCapable(), outcome.Text)
        Assert.Single(rec.OnClipboard)
    End Function

    <Fact>
    Public Async Function A_busy_clipboard_is_said_and_the_code_is_still_cleared() As Task
        Dim rec As New Recorder() With {.Relay = PhoneCodeRelay.RelayOutcome.NoViewer, .ClipboardAccepts = False}
        Dim read As IntakeRead = rec.Flow().FromText(ValidCode())
        Dim outcome As IntakeOutcome = Await rec.Flow().SendAsync(read)
        Assert.Equal(IntakeOutcomeKind.ClipboardBusy, outcome.Kind)
        Assert.Equal(PhoneIntakeText.ClipboardBusy(), outcome.Text)
        Assert.Equal("", read.Code)
    End Function

    <Fact>
    Public Async Function A_file_is_relayed_as_its_path_and_a_code_is_not() As Task
        Dim dir As String = Path.Combine(Path.GetTempPath(), "fms-intake-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(dir)
        Try
            Dim document As String = Path.Combine(dir, "good.fmscfg")
            File.WriteAllText(document, ValidCode())
            Dim rec As New Recorder()
            Dim outcome As IntakeOutcome = Await rec.Flow().SendAsync(rec.Flow().FromFile(document))
            Assert.Equal(IntakeOutcomeKind.Delivered, outcome.Kind)
            Assert.Equal(New String() {document}, rec.FilesRelayed.ToArray())
            Assert.Empty(rec.CodesRelayed)

            ' no viewer: the fallback puts the document's own text on the clipboard
            Dim lost As New Recorder() With {.Relay = PhoneCodeRelay.RelayOutcome.NoViewer}
            Dim fallback As IntakeOutcome = Await lost.Flow().SendAsync(lost.Flow().FromFile(document))
            Assert.Equal(IntakeOutcomeKind.CodeOnClipboard, fallback.Kind)
            Assert.Equal(New String() {ValidCode()}, lost.OnClipboard.ToArray())
        Finally
            Directory.Delete(dir, recursive:=True)
        End Try
    End Function

    <Fact>
    Public Async Function A_failed_read_sends_nothing() As Task
        Dim rec As New Recorder()
        Dim outcome As IntakeOutcome = Await rec.Flow().SendAsync(rec.Flow().FromText("not a code"))
        Assert.Equal(IntakeOutcomeKind.NotSent, outcome.Kind)
        Assert.Equal(PhoneIntakeText.Unreadable(), outcome.Text)
        Dim none As IntakeOutcome = Await rec.Flow().SendAsync(Nothing)
        Assert.Equal(IntakeOutcomeKind.NotSent, none.Kind)
        Assert.Empty(rec.CodesRelayed)
        Assert.Empty(rec.FilesRelayed)
        Assert.Empty(rec.OnClipboard)
    End Function

End Class
