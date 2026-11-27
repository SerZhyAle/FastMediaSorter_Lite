Imports System.Threading
Imports System.Threading.Tasks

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
        Public Property Details As Func(Of IReadOnlyList(Of String))
        Public Property [Option] As DialogOption
        Public Property SkipWhen As Func(Of Boolean)
        Public Property SkippedAnswer As String
    End Class

    Public Interface IProgressSink
        Sub Stage(index As Integer)
        Sub Report(fraction As Double?, detail As String)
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
        Public Property Stages As String()
        Public Property CanCancel As Boolean = True
        Public Property CloseWhenDone As Boolean
    End Class

    Public NotInheritable Class ReportLine

        Public Sub New(label As String, value As String)
            Me.Label = label
            Me.Value = value
        End Sub

        Public ReadOnly Property Label As String
        Public ReadOnly Property Value As String
        Public Property Tone As Tone = Tone.Neutral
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
        Public Property Table As ListSpec
        Public Property CopyText As Func(Of String)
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
    End Enum

    ''' <summary>D6 - picker. Resizable. Default answers: "Cancel", "OK".</summary>
    Public NotInheritable Class PickerDialog
        Inherits DialogSpec

        Public Sub New(id As String, title As String, kind As PickerKind)
            MyBase.New(id, title)
            Me.Kind = kind
            Me.Width = DialogWidth.Medium
        End Sub

        Public ReadOnly Property Kind As PickerKind
        Public Property PathKind As PathKind = PathKind.Folder
        Public Property Initial As String
        Public Property KnownPlaces As Func(Of ChoiceItem())
        Public Property Candidates As ListSpec
        Public Property Preview As Func(Of String, SettingGroup())
        Public Property Validate As Func(Of String, String)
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
    End Class

End Namespace
