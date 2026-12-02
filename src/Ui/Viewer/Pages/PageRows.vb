#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports Fms.UiKit.Model

''' <summary>Rows backed by one property of ModernViewerPreferences: read now, write applies at once
''' (R21-1). The apply step is ctx.Applied (spec 01), the same Main_Form.ApplyModernPreferencesFromSettings
''' path the old Table_Form reaches through ApplyExpandedPreferences (inferred from
''' src/Table_Form.ExpandedSettings.vb:1632-1634). Shared by the pages of specifications 20 and 21
''' (21-C1 listing with the two corrections of 20 section 6 R-2: DefaultValue is a Func(Of T); the question is
''' converted by the kit's ask conversion, KitAsk.ToQuestion).</summary>
Friend NotInheritable Class PageRows
    Private Sub New()
    End Sub

    Friend Shared Sub Store(ctx As ViewerPageContext, change As Action(Of ModernViewerPreferences))
        change(ctx.Preferences.Invoke())
        ctx.Applied.Invoke()
    End Sub

    Friend Shared Function Bool(ctx As ViewerPageContext, id As String, caption As String, description As String,
                                read As Func(Of ModernViewerPreferences, Boolean),
                                write As Action(Of ModernViewerPreferences, Boolean)) As BoolSetting
        Return New BoolSetting(id, caption) With {
            .Description = description,
            .Read = Function() read(ctx.Preferences.Invoke()),
            .Write = Sub(v) Store(ctx, Sub(p) write(p, v))}
    End Function

    Friend Shared Function Number(ctx As ViewerPageContext, id As String, caption As String, description As String,
                                  minimum As Integer, maximum As Integer, defaultValue As Integer, unit As String,
                                  read As Func(Of ModernViewerPreferences, Integer),
                                  write As Action(Of ModernViewerPreferences, Integer)) As NumberSetting
        Return New NumberSetting(id, caption) With {
            .Description = description, .Minimum = minimum, .Maximum = maximum, .Increment = 1,
            .Unit = unit, .DefaultValue = Function() defaultValue,
            .Read = Function() read(ctx.Preferences.Invoke()),
            .Write = Sub(v) Store(ctx, Sub(p) write(p, v))}
    End Function

    Friend Shared Function Choice(ctx As ViewerPageContext, id As String, caption As String, description As String,
                                  items As Func(Of ChoiceItem()),
                                  read As Func(Of ModernViewerPreferences, String),
                                  write As Action(Of ModernViewerPreferences, String)) As ChoiceSetting
        Return New ChoiceSetting(id, caption) With {
            .Description = description, .Choices = items,
            .Read = Function() read(ctx.Preferences.Invoke()),
            .Write = Sub(v) Store(ctx, Sub(p) write(p, v))}
    End Function

    Friend Shared Function Items(ParamArray pairs As String()) As ChoiceItem()
        ' pairs: id, localized text, id, localized text, .. - the call site wraps each text in Localization.T, so the
        ' source scan S3 sees no bare literal and the key extraction finds the texts (FMSWIN-0441).
        Dim list As New List(Of ChoiceItem)
        For i = 0 To pairs.Length - 2 Step 2
            list.Add(New ChoiceItem(pairs(i), pairs(i + 1)))
        Next
        Return list.ToArray()
    End Function

    ''' <summary>A command whose answer goes to the page's status line (CommandResult of 21-A2).</summary>
    Friend Shared Function Run(id As String, caption As String, work As Func(Of Task(Of CommandResult)),
                               Optional question As Func(Of AskSpec) = Nothing,
                               Optional destructive As Boolean = False,
                               Optional apply As ViewerPageContext = Nothing,
                               Optional refresh As Boolean = False) As KitCommand
        Dim command As New KitCommand(id, caption,
            Async Function(c)
                Dim answer = Await work()
                If apply IsNot Nothing Then apply.Applied.Invoke()
                If c IsNot Nothing AndAlso c.Session IsNot Nothing Then
                    If answer IsNot Nothing AndAlso Not String.IsNullOrEmpty(answer.Text) Then
                        c.Session.Notify(answer.Text, ToneOf(answer.Tone))
                    End If
                    If refresh Then Await c.Session.RefreshAsync()
                End If
            End Function) With {
            .Rank = If(destructive, CommandRank.Destructive, CommandRank.Normal)}
        If question IsNot Nothing Then
            command.Confirm = Function(c) ToQuestion(question())
        End If
        Return command
    End Function

    Friend Shared Function ToneOf(name As String) As Tone
        Select Case name
            Case "ok" : Return Tone.Ok
            Case "warning" : Return Tone.Warning
            Case "danger" : Return Tone.Danger
            Case Else : Return Tone.Neutral
        End Select
    End Function

    ' ---- 20-C1 additions ------------------------------------------------------------------------------------

    Friend Shared Function Slider(ctx As ViewerPageContext, id As String, caption As String, description As String,
                                  minimum As Integer, maximum As Integer, tickEvery As Integer, defaultValue As Integer,
                                  valueText As Func(Of Integer, String),
                                  read As Func(Of ModernViewerPreferences, Integer),
                                  write As Action(Of ModernViewerPreferences, Integer),
                                  Optional live As Boolean = False) As SliderSetting
        Return New SliderSetting(id, caption) With {
            .Description = description, .Minimum = minimum, .Maximum = maximum, .TickEvery = tickEvery,
            .ValueText = valueText, .DefaultValue = Function() defaultValue, .Live = live,
            .Read = Function() read(ctx.Preferences.Invoke()),
            .Write = Sub(v) Store(ctx, Sub(p) write(p, v))}
    End Function

    ''' <summary>Choice items whose texts are already localized (InterfaceChoices).</summary>
    Friend Shared Function ItemsOf(items As IEnumerable(Of (Id As String, Text As String))) As ChoiceItem()
        Return items.Select(Function(i) New ChoiceItem(i.Id, i.Text)).ToArray()
    End Function

    ''' <summary>A D1 with one affirmative answer (the default unless destructive) and «Отмена».</summary>
    Friend Shared Function Question(id As String, title As String, message As String, yes As String,
                                    Optional destructive As Boolean = False) As QuestionDialog
        Return New QuestionDialog(id, title, message) With {
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel) With {.IsDefault = destructive},
                New DialogAnswer("yes", yes, If(destructive, AnswerRole.Destructive, AnswerRole.Affirmative)) With {
                    .IsDefault = Not destructive}}}
    End Function

    ''' <summary>Delegates to the kit ask conversion (KIT 5.6, <see cref="KitAsk.ToQuestion"/>).</summary>
    Friend Shared Function ToQuestion(spec As AskSpec) As QuestionDialog
        Return KitAsk.ToQuestion(spec)
    End Function
End Class
#End If
