Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Media

Namespace Model

    ''' <summary>D1 - question or confirmation. Default answers: "OK".</summary>
    Public NotInheritable Class QuestionDialog
        Inherits DialogSpec

        Public Sub New(id As String, title As String, message As String)
            MyBase.New(id, title)
            Me.Message = message
        End Sub

        Public ReadOnly Property Message As String
        Public Property Detail As String
        Public Property Severity As Tone = Tone.Neutral
        ''' <summary>Display strings for the built-in bidi template. A custom list can use the question details style with DisplayMemberPath.</summary>
        Public Property Details As Func(Of IReadOnlyList(Of String))
        Public Property [Option] As DialogOption
        Public Property SkipWhen As Func(Of Boolean)
        Public Property SkippedAnswer As String
    End Class

    Public Interface IProgressSink
        Sub Stage(index As Integer)
        Sub Report(fraction As Double?, detail As String)
        ''' <summary>Marks the job as committed: disables Cancel and switches the bar to indeterminate (K-D5).</summary>
        Sub Committed()
    End Interface

    Public NotInheritable Class JobResult

        Public Shared ReadOnly Property Cancelled As JobResult = New JobResult(JobResultKind.Cancelled, Nothing, Nothing, False)

        Private Sub New(kind As JobResultKind, text As String, report As ReportDialog, canRetry As Boolean)
            Me.Kind = kind
            Me.Text = text
            Me.Report = report
            Me.CanRetry = canRetry
        End Sub

        Public Shared Function Done(summary As String, Optional report As ReportDialog = Nothing) As JobResult
            Return New JobResult(JobResultKind.Done, summary, report, False)
        End Function

        Public Shared Function Failed(reason As String, Optional canRetry As Boolean = True) As JobResult
            Return New JobResult(JobResultKind.Failed, reason, Nothing, canRetry)
        End Function

        Friend ReadOnly Property Kind As JobResultKind
        Friend ReadOnly Property Text As String
        Friend ReadOnly Property Report As ReportDialog
        Friend ReadOnly Property CanRetry As Boolean
    End Class

    Friend Enum JobResultKind
        Done = 0
        Failed = 1
        Cancelled = 2
    End Enum

    ''' <summary>D2 - progress of one job. Answers: "Cancel" while it runs; "Close", and "Retry" after a failure.</summary>
    Public NotInheritable Class ProgressDialog
        Inherits DialogSpec

        Public Sub New(id As String, title As String,
                       run As Func(Of IProgressSink, CancellationToken, Task(Of JobResult)))
            MyBase.New(id, title)
            Me.Run = run
        End Sub

        Public ReadOnly Property Run As Func(Of IProgressSink, CancellationToken, Task(Of JobResult))
        ''' <summary>Optional first body line describing the active job (K-D6).</summary>
        Public Property Subject As String
        Public Property Stages As String()
        Public Property CanCancel As Boolean = True
        Public Property CloseWhenDone As Boolean
        ''' <summary>The failure the layout probe and the capture tool draw the frame in, with no job started
        ''' (<see cref="JobResult.Failed"/> only). A shown dialog ignores it.</summary>
        Public Property ProbeFailure As JobResult
    End Class

    Public NotInheritable Class ReportLine

        Public Sub New(label As String, value As String)
            Me.Label = label
            Me.Value = value
        End Sub

        Public ReadOnly Property Label As String
        Public ReadOnly Property Value As String
        Public Property Tone As Tone = Tone.Neutral
        ''' <summary>The value is machine text (JSON, a path, a command) and reads left to right in a right-to-left
        ''' dialog too. Off by default.</summary>
        Public Property LeftToRight As Boolean
        ''' <summary>True places the label above a full-width value box instead of in the shared side label column.
        ''' Off by default.</summary>
        Public Property LabelAbove As Boolean
    End Class

    Public NotInheritable Class ReportSection

        Public Sub New(caption As String, lines As ReportLine())
            If caption Is Nothing Then Throw New ArgumentNullException(NameOf(caption))
            Me.Caption = caption
            Me.Lines = lines
        End Sub

        Public ReadOnly Property Caption As String
        Public ReadOnly Property Lines As ReportLine()
    End Class

    ''' <summary>Sink that streams sections into a ReportDialog as background loading completes (K-D8).</summary>
    Public Interface ISectionSink
        Sub Add(section As ReportSection)
        Sub Fail(message As String)
    End Interface

    ''' <summary>D3 - report. Resizable. Default answers: "Close"; "Copy" when CopyText is given.</summary>
    Public NotInheritable Class ReportDialog
        Inherits DialogSpec

        Public Sub New(id As String, title As String, summary As String)
            MyBase.New(id, title)
            Me.Summary = summary
        End Sub

        Public ReadOnly Property Summary As String
        Public Property Severity As Tone = Tone.Neutral
        Public Property Sections As ReportSection()
        ''' <summary>Async section producer for a report that fills in after opening (K-D8).</summary>
        Public Property Source As Func(Of ISectionSink, CancellationToken, Task)
        ''' <summary>Muted placeholder shown while <see cref="Source"/> is still running.</summary>
        Public Property LoadingText As String
        Public Property Table As ListSpec
        ''' <summary>Commands drawn at the reading start of the answer bar (K-D4).</summary>
        Public Property Commands As KitCommand()
        Public Property CopyText As Func(Of String)
        Public Property CopiedLine As String
        Public Property CopyFailedLine As String
    End Class

    ''' <summary>D4 - secret prompt. Default answers: "Cancel", "OK". The typed secret never leaves through the
    ''' outcome: Check receives it and keeps or uses it.</summary>
    Public NotInheritable Class SecretDialog
        Inherits DialogSpec

        Public Sub New(id As String, title As String, subject As String,
                       check As Func(Of String, CancellationToken, Task(Of String)))
            MyBase.New(id, title)
            Me.Subject = subject
            Me.Check = check
        End Sub

        Public ReadOnly Property Subject As String
        Public ReadOnly Property Check As Func(Of String, CancellationToken, Task(Of String))
        Public Property FieldCaption As String
        Public Property Hint As String
        Public Property Confirm As Boolean
        Public Property MinLength As Integer
        Public Property Remember As DialogOption
        ''' <summary>Shown at open in the refusal place (Danger tone), for a retry prompt (K-D10).</summary>
        Public Property InitialMessage As String
        ''' <summary>First accept with an empty field shows this and keeps the frame open; a second accept with
        ''' the field still empty accepts; typing clears it (K-D10).</summary>
        Public Property EmptyNotice As String
    End Class

    ''' <summary>D5 - item editor. Default answers: "Cancel", SaveCaption.</summary>
    Public NotInheritable Class EditorDialog
        Inherits DialogSpec

        Public Sub New(id As String, title As String, groups As SettingGroup(),
                       save As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)))
            MyBase.New(id, title)
            Me.Groups = groups
            Me.Save = save
        End Sub

        Public ReadOnly Property Groups As SettingGroup()
        Public ReadOnly Property Save As Func(Of DraftValues, CancellationToken, Task(Of DraftResult))
        Public Property SaveCaption As String
        ''' <summary>Re-read after every draft edit; wins over SaveCaption when set (K-D11).</summary>
        Public Property SaveCaptionFor As Func(Of DraftValues, String)
        Public Property Validate As Func(Of DraftValues, DraftResult)
        Public Property InitialFocus As String
        Public Property SelectAllOnFocus As Boolean
        Public Property Flow As GroupFlow = GroupFlow.Auto
        Public Property Draft As DraftValues
        Public Property Commands As EditorCommand()
        Public Property SaveIsDestructive As Func(Of DraftValues, Boolean)
        Public Property Resizable As Boolean
    End Class

    ''' <summary>What a command of an editor frame may do.</summary>
    Public Interface IEditorSession
        ReadOnly Property Values As DraftValues
        ReadOnly Property Cancel As CancellationToken
        Sub Reveal(groupId As String)
        Sub Refresh()
        Sub Notify(text As String, Optional tone As Tone = Tone.Neutral)
        ReadOnly Property OwnerHandle As IntPtr
    End Interface

    Public NotInheritable Class EditorCommand

        Public Sub New(id As String, caption As String, run As Func(Of IEditorSession, Task))
            If id Is Nothing Then Throw New ArgumentNullException(NameOf(id))
            If caption Is Nothing Then Throw New ArgumentNullException(NameOf(caption))
            Me.Id = id
            Me.Caption = caption
            Me.Run = run
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As String
        Public ReadOnly Property Run As Func(Of IEditorSession, Task)
        Public Property Glyph As String
        Public Property DisabledReason As Func(Of DraftValues, String)
    End Class

    Public Enum PickerKind
        Path = 0
        Candidates = 1
        LivePreview = 2
    End Enum

    ''' <summary>How a live-preview picker feeds frames, status text and a picked result back to the dialog.</summary>
    Public Interface ILivePreviewSink
        Sub SetFrame(frame As ImageSource)
        Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral)
        Sub Complete(picked As String)
    End Interface

    ''' <summary>D6 - picker. Resizable. Default answers: "Cancel", "OK" (or "Cancel" alone for LivePreview).</summary>
    Public NotInheritable Class PickerDialog
        Inherits DialogSpec

        Public Sub New(id As String, title As String, kind As PickerKind)
            MyBase.New(id, title)
            Me.Kind = kind
            Me.Width = DialogWidth.Medium
        End Sub

        Public ReadOnly Property Kind As PickerKind
        ''' <summary>Optional first body line describing what is being picked.</summary>
        Public Property Subject As String
        Public Property PathKind As PathKind = PathKind.Folder
        Public Property Initial As String
        Public Property KnownPlaces As Func(Of ChoiceItem())
        Public Property Candidates As ListSpec
        Public Property Preview As Func(Of String, SettingGroup())
        Public Property Validate As Func(Of String, String)
        ''' <summary>Optional closing answer drawn at reading start; DialogOutcome.AnswerId reports it (K-D13).</summary>
        Public Property ExtraAnswer As DialogAnswer

        ''' <summary>With Kind = LivePreview: initial status text drawn below the preview frame.</summary>
        Public Property StatusText As String

        ''' <summary>With Kind = LivePreview: accessible name of the preview surface; falls back to Title.</summary>
        Public Property PreviewName As String

        ''' <summary>With Kind = LivePreview: started when the dialog opens (never during probe or capture).
        ''' Returns a handle disposed when the dialog closes.</summary>
        Public Property StartPreview As Func(Of ILivePreviewSink, IDisposable)
    End Class

    Public NotInheritable Class WizardStep

        Public Sub New(id As String, caption As String, groups As SettingGroup())
            If id Is Nothing Then Throw New ArgumentNullException(NameOf(id))
            If caption Is Nothing Then Throw New ArgumentNullException(NameOf(caption))
            Me.Id = id
            Me.Caption = caption
            Me.Groups = groups
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As String
        Public ReadOnly Property Groups As SettingGroup()
        Public Property Purpose As String
        Public Property Skippable As Boolean
        Public Property Validate As Func(Of DraftValues, DraftResult)
        Public Property Leave As Func(Of DraftValues, CancellationToken, Task(Of DraftResult))
    End Class

    ''' <summary>D7 - wizard. Answers are fixed: back, next, skip, finish, cancel.</summary>
    Public NotInheritable Class WizardDialog
        Inherits DialogSpec

        Public Sub New(id As String, title As String, steps As WizardStep(),
                       finish As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)))
            MyBase.New(id, title)
            Me.Steps = steps
            Me.Finish = finish
            Me.Width = DialogWidth.Wide
        End Sub

        Public ReadOnly Property Steps As WizardStep()
        Public ReadOnly Property Finish As Func(Of DraftValues, CancellationToken, Task(Of DraftResult))
        Public Property FinishCaption As String
        Public Property Draft As DraftValues
    End Class

    ''' <summary>D8 - hand-over once: one secret or address the program has just made, shown for taking away.</summary>
    Public NotInheritable Class HandOverDialog
        Inherits DialogSpec

        Public Sub New(id As String, title As String, subject As String, value As Func(Of String))
            MyBase.New(id, title)
            Me.Subject = subject
            Me.Value = value
        End Sub

        Public ReadOnly Property Subject As String
        Public ReadOnly Property Value As Func(Of String)
        Public Property IsSecret As Boolean
        Public Property ShowQr As Boolean
        Public Property SaveFileName As String
        Public Property Warning As String                             ' "shown once" in the product's words
        Public Property ExpiresAt As Func(Of DateTime?)
        ''' <summary>Optional message shown instead of the countdown once <see cref="ExpiresAt"/> has passed.</summary>
        Public Property ExpiredText As String
        ''' <summary>Optional caption for the refresh button shown once expired when <see cref="RefreshOnExpired"/> is set.</summary>
        Public Property RefreshCaption As String
        ''' <summary>Optional async handler invoked by the expired refresh button. Updates the state read by
        ''' <see cref="Value"/>, <see cref="QrImage"/>, and <see cref="ExpiresAt"/>; returns Nothing/empty on success
        ''' or a refusal line on failure.</summary>
        Public Property RefreshOnExpired As Func(Of CancellationToken, Task(Of String))

        ''' <summary>With ShowQr: the product's own ready picture instead of a code encoded from Value. The frame
        ''' opens large, resizable and square; a left click or Space saves, copies and enlarges, a right or middle
        ''' click closes. Nothing returned: no picture.</summary>
        Public Property QrImage As Func(Of ImageSource)

        ''' <summary>False = the value is not drawn; it still feeds copy and save.</summary>
        Public Property ValueVisible As Boolean = True

        ''' <summary>The product's own save and copy. Set: the "copy" and "save" answers call it instead of the
        ''' kit's text clipboard and save dialog, and its report is shown as the dialog line.</summary>
        Public Property HandOff As Func(Of HandOffParts, HandOffReport)

        Public Property Description As String                         ' muted, under the picture
        Public Property SaveCaption As String                         ' the "save" answer's own words

        ' The dialog line after the kit's own copy; Nothing = the kit's "copied" and "command failed" words.
        Public Property CopiedLine As String
        Public Property CopyFailedLine As String
        ''' <summary>Async intake that closes the frame with DialogOutcome.Picked when a value arrives (K-D15).</summary>
        Public Property Receive As Func(Of CancellationToken, Task(Of String))
        ''' <summary>Waiting line shown while <see cref="Receive"/> listens.</summary>
        Public Property WaitingText As String
        ''' <summary>Optional clipboard intake command caption (e.g. "Paste from clipboard..") beside Receive.</summary>
        Public Property ReceiveCommandCaption As String
        ''' <summary>Optional clipboard intake handler that either accepts a value or reports a refusal line.</summary>
        Public Property ReceiveFromClipboard As Func(Of Task(Of HandOverReceiveResult))
        ''' <summary>Optional choice row drawn above Value; changing it re-reads Value (K-D16).</summary>
        Public Property Mode As ChoiceSetting
    End Class

    Public NotInheritable Class HandOverReceiveResult

        Private Sub New(text As String, errorText As String)
            Me.Text = text
            Me.ErrorText = errorText
        End Sub

        Public ReadOnly Property Text As String
        Public ReadOnly Property ErrorText As String

        Public Shared Function Accepted(text As String) As HandOverReceiveResult
            Return New HandOverReceiveResult(If(text, ""), Nothing)
        End Function

        Public Shared Function Refused(errorText As String) As HandOverReceiveResult
            Return New HandOverReceiveResult(Nothing, If(errorText, ""))
        End Function
    End Class

    <Flags>
    Public Enum HandOffParts
        Save = 1
        Copy = 2
    End Enum

    Public NotInheritable Class HandOffReport

        Public Sub New(text As String, tone As Tone)
            Me.Text = text
            Me.Tone = tone
        End Sub

        Public ReadOnly Property Text As String
        Public ReadOnly Property Tone As Tone
    End Class

End Namespace
