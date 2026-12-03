Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports System.Xml.Linq
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Ticket 243 T-12b and FMSWIN-0534: every Share Manager question and notice (<c>OK</c>, <c>RetryCancel</c>,
''' <c>OKCancel</c>, <c>YesNo</c>, <c>YesNoCancel</c>) routes through <c>ManagerBox.Show</c> and the kit D1 seam
''' (<c>KitChoose</c>, installed by <c>ManagerAskKitSeam.Install()</c> at startup), with no stock
''' <c>MessageBox.Show</c> and no WinForms <c>Ask_Dialog</c> fallback.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class ManagerBoxTests

    Private Shared ReadOnly QuestionSets As MessageBoxButtons() = {MessageBoxButtons.OKCancel, MessageBoxButtons.YesNo, MessageBoxButtons.YesNoCancel}

    Private Shared ReadOnly Defaults As MessageBoxDefaultButton() = {MessageBoxDefaultButton.Button1, MessageBoxDefaultButton.Button2, MessageBoxDefaultButton.Button3}

    Private Const LongBody As String = "This question has a deliberately long text, so that it wraps over several lines at every scale and in " &
        "every language, and the answer row under it has to stay clear of it and inside the window whatever the width of the captions is."

    ' --- the Windows reference, written down independently of the mapping ------------------------------------

    ''' <summary>The answers of a set in the order the SYSTEM box lays them out (what Button1/2/3 name).</summary>
    Private Shared Function WindowsOrder(buttons As MessageBoxButtons) As DialogResult()
        Select Case buttons
            Case MessageBoxButtons.OKCancel : Return New DialogResult() {DialogResult.OK, DialogResult.Cancel}
            Case MessageBoxButtons.YesNo : Return New DialogResult() {DialogResult.Yes, DialogResult.No}
            Case MessageBoxButtons.YesNoCancel : Return New DialogResult() {DialogResult.Yes, DialogResult.No, DialogResult.Cancel}
            Case Else : Throw New ArgumentOutOfRangeException(NameOf(buttons))
        End Select
    End Function

    ''' <summary>The slot the system box makes the default: the one named, or the first when the set has no such slot.</summary>
    Private Shared Function WindowsDefaultIndex(buttons As MessageBoxButtons, defaultButton As MessageBoxDefaultButton) As Integer
        Dim slot As Integer = CInt(defaultButton) \ 256
        If slot < 0 OrElse slot >= WindowsOrder(buttons).Length Then slot = 0
        Return slot
    End Function

    ''' <summary>What Escape and the close box answer: the last answer of the set (Cancel, or No of Yes/No).</summary>
    Private Shared Function EscapeAnswer(buttons As MessageBoxButtons) As DialogResult
        Dim order As DialogResult() = WindowsOrder(buttons)
        Return order(order.Length - 1)
    End Function

    ' --- the source scan ------------------------------------------------------------------------------------

    ''' <summary>The calls of the stock <c>MessageBox.Show</c> in a source whose text names one of the three question sets,
    ''' each as its text. Whole-line comments are ignored; the parentheses of the call are matched, so a call over several
    ''' lines is read whole.</summary>
    Friend Shared Function QuestionCalls(source As String) As List(Of String)
        Dim found As New List(Of String)()
        Dim code As String = ExchangeTestSupport.CodeOnly(source)
        Dim scanFrom As Integer = 0
        Const needle As String = "MessageBox.Show("
        While True
            Dim at As Integer = code.IndexOf(needle, scanFrom, StringComparison.Ordinal)
            If at < 0 Then Exit While
            Dim depth As Integer = 0
            Dim inString As Boolean = False
            Dim close As Integer = -1
            For i As Integer = at + needle.Length - 1 To code.Length - 1
                Dim ch As Char = code(i)
                If ch = """"c Then
                    inString = Not inString
                ElseIf Not inString Then
                    If ch = "("c Then
                        depth += 1
                    ElseIf ch = ")"c Then
                        depth -= 1
                        If depth = 0 Then
                            close = i
                            Exit For
                        End If
                    End If
                End If
            Next
            If close < 0 Then close = code.Length - 1
            Dim call_ As String = code.Substring(at, close - at + 1)
            If call_.Contains("MessageBoxButtons.OKCancel") OrElse call_.Contains("MessageBoxButtons.YesNo") Then found.Add(call_)
            scanFrom = close + 1
        End While
        Return found
    End Function

    ''' <summary>Every source the Share Manager compiles: its own tree and everything its project links in (a wildcard
    ''' expanded), so a question in a library both programs share is found too.</summary>
    Private Shared Function CompiledSources() As List(Of String)
        Dim files As New HashSet(Of String)(ExchangeTestSupport.CompanionSources(), StringComparer.OrdinalIgnoreCase)
        Dim projectDir As String = ExchangeTestSupport.CompanionDir()
        Dim project As XDocument = XDocument.Load(Path.Combine(projectDir, "FastMediaSorterCompanion.vbproj"))
        For Each item As XElement In project.Descendants("Compile")
            Dim include As String = CStr(item.Attribute("Include"))
            If String.IsNullOrEmpty(include) OrElse Not include.StartsWith("..", StringComparison.Ordinal) Then Continue For
            Dim full As String = Path.GetFullPath(Path.Combine(projectDir, include))
            If include.Contains("*") Then
                Dim folder As String = Path.GetDirectoryName(full)
                If Directory.Exists(folder) Then
                    For Each match As String In Directory.GetFiles(folder, Path.GetFileName(full))
                        files.Add(match)
                    Next
                End If
            ElseIf File.Exists(full) Then
                files.Add(full)
            End If
        Next
        Return files.ToList()
    End Function

    <Fact>
    Public Sub No_source_of_the_Share_Manager_asks_a_question_through_the_system_message_box()
        Dim sources As List(Of String) = CompiledSources()
        Assert.True(sources.Count > 200, "the scan read only " & sources.Count.ToString(CultureInfo.InvariantCulture) & " sources - the project's links were not followed")
        Dim offenders As New List(Of String)()
        For Each source As String In sources
            For Each found As String In QuestionCalls(File.ReadAllText(source))
                offenders.Add(Path.GetFileName(source) & ": " & found.Replace(vbCr, " ").Replace(vbLf, " ").Substring(0, Math.Min(110, found.Length)))
            Next
        Next
        Assert.True(offenders.Count = 0,
                    "A question (OKCancel / YesNo / YesNoCancel) goes to the system box - ask it through ManagerBox.Show (BUTTONS 2.0 section 1):" &
                    vbLf & String.Join(vbLf, offenders))
    End Sub

    <Fact>
    Public Sub The_scanner_finds_a_planted_question_and_leaves_a_notice_alone()
        Assert.Single(QuestionCalls("x = MessageBox.Show(Me, ""q"", ""c"", MessageBoxButtons.YesNo)"))
        Assert.Single(QuestionCalls("If MessageBox.Show(Me, Localization.T(""a (b)""), Me.Text," & vbCrLf & "    MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) <> DialogResult.OK Then Return"))
        Assert.Single(QuestionCalls("MessageBox.Show(text, caption, MessageBoxButtons.YesNoCancel)"))
        Assert.Empty(QuestionCalls("MessageBox.Show(Me, ""q"", ""c"", MessageBoxButtons.OK, MessageBoxIcon.Information)"))
        Assert.Empty(QuestionCalls("MessageBox.Show(Me, ""q"", ""c"", MessageBoxButtons.RetryCancel)"))
        Assert.Empty(QuestionCalls("' MessageBox.Show(Me, ""q"", ""c"", MessageBoxButtons.YesNo)"))
        Assert.Empty(QuestionCalls("ManagerBox.Show(Me, ""q"", ""c"", MessageBoxButtons.YesNo)"))
        ' two calls in one source: only the question is reported
        Dim both As String = "MessageBox.Show(a, b, c, MessageBoxButtons.OK)" & vbLf & "MessageBox.Show(a, b, c, MessageBoxButtons.YesNo)"
        Assert.Single(QuestionCalls(both))
    End Sub

    <Fact>
    Public Sub No_notice_of_the_Share_Manager_goes_to_the_system_box_by_itself()
        ' L0326, APP-BEHAVIOUR rules 1 and 8: an OK-only notice of the Share Manager's own tree goes through ManagerBox too -
        ' the stock call has no reading direction and, without an owner, opens behind the user's windows.
        Dim sources As List(Of String) = ExchangeTestSupport.CompanionSources().ToList()
        Assert.True(sources.Count > 100, "the scan read only " & sources.Count.ToString(CultureInfo.InvariantCulture) & " sources")
        Dim offenders As New List(Of String)()
        For Each source As String In sources
            If ExchangeTestSupport.CodeOnly(File.ReadAllText(source)).Contains("MessageBox.Show(", StringComparison.Ordinal) Then
                offenders.Add(Path.GetFileName(source))
            End If
        Next
        Assert.True(offenders.Count = 0,
                    "A notice goes to the stock MessageBox.Show - use ManagerBox.Show (kit D1 via ManagerBox):" &
                    vbLf & String.Join(vbLf, offenders))
    End Sub

    <Fact>
    Public Sub ManagerBox_routes_all_supported_sets_without_MessageBox_or_Ask_Dialog_and_Program_installs_seam_first()
        For Each routed As MessageBoxButtons In New MessageBoxButtons() {
            MessageBoxButtons.OK, MessageBoxButtons.RetryCancel,
            MessageBoxButtons.OKCancel, MessageBoxButtons.YesNo, MessageBoxButtons.YesNoCancel}
            Assert.True(ManagerBox.IsRouted(routed))
        Next
        Assert.False(ManagerBox.IsRouted(MessageBoxButtons.AbortRetryIgnore))

        Dim boxSrc As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("Core\ManagerBox.vb"))
        Assert.DoesNotContain("MessageBox.Show", boxSrc, StringComparison.Ordinal)
        Assert.DoesNotContain("Ask_Dialog", boxSrc, StringComparison.Ordinal)

        Dim programSrc As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("Program.vb"))
        Dim installAt As Integer = programSrc.IndexOf("ManagerAskKitSeam.Install()", StringComparison.Ordinal)
        Dim firstShowAt As Integer = programSrc.IndexOf("ManagerBox.Show(", StringComparison.Ordinal)
        Assert.True(installAt > 0 AndAlso firstShowAt > installAt, "ManagerAskKitSeam.Install() must precede any ManagerBox.Show()")

        Dim pos As Integer = 0
        While True
            Dim hit As Integer = programSrc.IndexOf("ManagerBox.Show(", pos, StringComparison.Ordinal)
            If hit < 0 Then Exit While
            Dim windowStart As Integer = Math.Max(0, hit - 220)
            Dim preceding As String = programSrc.Substring(windowStart, hit - windowStart)
            Assert.Contains("EnsureUiInitialized()", preceding, StringComparison.Ordinal)
            pos = hit + 1
        End While
    End Sub

    ' --- the mapping, as this program compiles it -------------------------------------------------------------

    <Fact>
    Public Sub Each_question_set_maps_to_a_well_formed_question_with_the_call_sites_default_and_the_cancel_answer()
        For Each buttons As MessageBoxButtons In QuestionSets
            Assert.True(ViewerBoxMapping.IsQuestion(buttons))
            Assert.Equal(WindowsOrder(buttons), ViewerBoxMapping.AnswersOf(buttons))
            For Each defaultButton As MessageBoxDefaultButton In Defaults
                Dim spec As AskSpec = ViewerBoxMapping.SpecFor("Proceed?", "Caption", buttons, MessageBoxIcon.Warning, defaultButton)
                Assert.Empty(AskRules.Problems(spec))
                Assert.True(AskRules.DefaultIsSafe(spec))
                Assert.Equal(WindowsDefaultIndex(buttons, defaultButton), spec.DefaultIndex)
                Assert.Equal(WindowsOrder(buttons).Length - 1, spec.CancelIndex)
                Assert.Equal(EscapeAnswer(buttons), ViewerBoxMapping.AnswerOf(buttons, spec.CancelIndex))
                ' an index the window never answers is the cancel answer, the one that does nothing
                Assert.Equal(EscapeAnswer(buttons), ViewerBoxMapping.AnswerOf(buttons, -1))
            Next
        Next
        For Each notQuestion As MessageBoxButtons In New MessageBoxButtons() {MessageBoxButtons.OK, MessageBoxButtons.RetryCancel, MessageBoxButtons.AbortRetryIgnore}
            Assert.False(ViewerBoxMapping.IsQuestion(notQuestion))
            Assert.Null(ViewerBoxMapping.SpecFor("t", "c", notQuestion, MessageBoxIcon.None, MessageBoxDefaultButton.Button1))
        Next
    End Sub

    <Fact>
    Public Sub The_four_answers_have_a_caption_in_all_thirteen_languages_in_the_Share_Managers_tables()
        Dim saved As String = Localization.CurrentCode
        Try
            Assert.Equal(13, Localization.Codes.Length)
            For Each code As String In Localization.Codes
                Localization.CurrentCode = code
                For Each answer As DialogResult In New DialogResult() {DialogResult.Yes, DialogResult.No, DialogResult.OK, DialogResult.Cancel}
                    Assert.False(String.IsNullOrWhiteSpace(ViewerBoxMapping.CaptionOf(answer)), code & ": no caption for " & answer.ToString())
                Next
            Next
            Localization.CurrentCode = "en"
            Assert.Equal("Yes", ViewerBoxMapping.CaptionOf(DialogResult.Yes))
            Assert.Equal("No", ViewerBoxMapping.CaptionOf(DialogResult.No))
            Assert.Equal("OK", ViewerBoxMapping.CaptionOf(DialogResult.OK))
            Assert.Equal("Cancel", ViewerBoxMapping.CaptionOf(DialogResult.Cancel))
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

    ' --- ManagerBox kit seam tests ---------------------------------------------------------------------------

    Private Shared Function WithKitChooseSeam(handler As Func(Of IWin32Window, AskSpec, Integer), run As Action) As Boolean
        Dim savedChoose = ManagerBox.KitChoose
        Try
            ManagerBox.KitChoose = handler
            run()
            Return True
        Finally
            ManagerBox.KitChoose = savedChoose
        End Try
    End Function

    ''' <summary>A small owner window for the checks that need one.</summary>
    Private Shared Function NewOwner() As Form
        Dim owner As New Form With {.StartPosition = FormStartPosition.Manual, .Location = New Point(40, 40), .Size = New Size(320, 200), .ShowInTaskbar = False}
        owner.Show()
        Application.DoEvents()
        Return owner
    End Function

    <Fact>
    Public Sub Each_routed_set_returns_the_expected_DialogResult_and_out_of_range_answers_the_cancel_answer()
        ExchangeTestSupport.OnUi(
            Sub()
                Dim sets As New Dictionary(Of MessageBoxButtons, DialogResult()) From {
                    {MessageBoxButtons.OK, New DialogResult() {DialogResult.OK}},
                    {MessageBoxButtons.RetryCancel, New DialogResult() {DialogResult.Retry, DialogResult.Cancel}},
                    {MessageBoxButtons.OKCancel, New DialogResult() {DialogResult.OK, DialogResult.Cancel}},
                    {MessageBoxButtons.YesNo, New DialogResult() {DialogResult.Yes, DialogResult.No}},
                    {MessageBoxButtons.YesNoCancel, New DialogResult() {DialogResult.Yes, DialogResult.No, DialogResult.Cancel}}
                }
                Using owner As Form = NewOwner()
                    For Each pair In sets
                        Dim buttons As MessageBoxButtons = pair.Key
                        Dim expected As DialogResult() = pair.Value
                        For i As Integer = 0 To expected.Length - 1
                            Dim index As Integer = i
                            Dim seenSpec As AskSpec = Nothing
                            WithKitChooseSeam(
                                Function(o, s)
                                    seenSpec = s
                                    Return index
                                End Function,
                                Sub()
                                    Dim actual = ManagerBox.Show(owner, "Proceed?", "Caption", buttons, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1)
                                    Assert.NotNull(seenSpec)
                                    Assert.Empty(AskRules.Problems(seenSpec))
                                    Assert.Equal(expected(index), actual)
                                End Sub)
                        Next
                        WithKitChooseSeam(
                            Function(o, s) -1,
                            Sub()
                                Dim escaped = ManagerBox.Show(owner, "Proceed?", "Caption", buttons, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1)
                                Assert.Equal(expected(expected.Length - 1), escaped)
                            End Sub)
                    Next
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub Unsupported_buttons_and_uninstalled_seam_throw_explicit_exceptions()
        Assert.Throws(Of NotSupportedException)(
            Function() ManagerBox.Show("Proceed?", "Caption", MessageBoxButtons.AbortRetryIgnore, MessageBoxIcon.Warning))

        Dim savedChoose = ManagerBox.KitChoose
        Dim savedPrompt = ManagerBox.KitPrompt
        Try
            ManagerBox.KitChoose = Nothing
            ManagerBox.KitPrompt = Nothing
            Assert.Throws(Of InvalidOperationException)(
                Function() ManagerBox.Show("Notice", "Caption", MessageBoxButtons.OK, MessageBoxIcon.Information))
            Assert.Throws(Of InvalidOperationException)(
                Function() ManagerBox.Prompt(Nothing, New PromptSpec("Title", "Body", "", "OK", Nothing)))
        Finally
            ManagerBox.KitChoose = savedChoose
            ManagerBox.KitPrompt = savedPrompt
        End Try
    End Sub

    <Fact>
    Public Sub Disposed_owner_becomes_Nothing_and_off_UI_thread_call_marshals_to_owners_thread()
        ExchangeTestSupport.OnUi(
            Sub()
                Dim gone As New Form()
                gone.Dispose()
                Dim seenOwner As IWin32Window = gone
                WithKitChooseSeam(
                    Function(o, s)
                        seenOwner = o
                        Return 0
                    End Function,
                    Sub()
                        Dim answer = ManagerBox.Show(gone, "Proceed?", "Caption", MessageBoxButtons.YesNo, MessageBoxIcon.Question)
                        Assert.Equal(DialogResult.Yes, answer)
                        Assert.Null(seenOwner)
                    End Sub)

                Using owner As Form = NewOwner()
                    Dim uiThreadId As Integer = Thread.CurrentThread.ManagedThreadId
                    Dim invokedThreadId As Integer = -1
                    WithKitChooseSeam(
                        Function(o, s)
                            invokedThreadId = Thread.CurrentThread.ManagedThreadId
                            Return 1
                        End Function,
                        Sub()
                            Dim worker As Task(Of DialogResult) = Task.Run(
                                Function() ManagerBox.Show(owner, "Proceed?", "Caption", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1))
                            Dim deadline As DateTime = DateTime.UtcNow.AddSeconds(10)
                            While Not worker.IsCompleted AndAlso DateTime.UtcNow < deadline
                                Application.DoEvents()
                                Thread.Sleep(5)
                            End While
                            Assert.True(worker.IsCompleted, "the question asked from another thread never returned")
                            Assert.Equal(DialogResult.No, worker.GetAwaiter().GetResult())
                            Assert.Equal(uiThreadId, invokedThreadId)
                        End Sub)
                End Using
            End Sub)
    End Sub

End Class
