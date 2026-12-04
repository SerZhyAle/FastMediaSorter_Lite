#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Sza.UiKit.Model

''' <summary>text-encoding (structure/v-dialogs.md 6.1, 22-I): D6 candidate picker with LTR monospace preview,
''' unreadable-character verdict and optional Auto-detect answer.</summary>
Friend NotInheritable Class TextEncodingDialogs

    Private Sub New()
    End Sub

    Friend Shared Function CandidateList() As ListSpec
        Dim rows As IReadOnlyList(Of EncodingCandidate) = TextEncodingDetector.ManualCandidates
        Return New ListSpec(Of EncodingCandidate)(
            "text-encoding.candidates",
            Function(c) c.CodePage.ToString(CultureInfo.InvariantCulture),
            Function(ct As CancellationToken) Task.FromResult(rows)) With {
            .MultiSelect = False,
            .Filter = False,
            .Columns = New ListColumn(Of EncodingCandidate)() {
                New ListColumn(Of EncodingCandidate)(
                    "name",
                    Localization.T("Кодировка"),
                    Function(c) Localization.TF("{0}: {1}", GroupName(TextEncodingChoice.GroupOf(c.CodePage)), c.Name)) With {
                    .Required = True, .Weight = 1, .MinWidth = 220, .Sortable = False}}}
    End Function

    Friend Shared Function Picker(fileName As String, bytes As Byte(), length As Integer, isTruncated As Boolean,
                                  current As Integer, canDetect As Boolean) As PickerDialog
        Dim preview As Func(Of String, SettingGroup()) =
            Function(key As String)
                Dim codePage As Integer
                If Not Integer.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, codePage) Then
                    codePage = current
                End If
                Dim shown As TextEncodingPreview = TextEncodingChoice.Preview(bytes, length, isTruncated, codePage)
                Dim previewText As String = String.Join(Environment.NewLine, shown.Lines)
                Dim linesRow As New InfoSetting("preview", Localization.T("Начало файла в этой кодировке")) With {
                    .Value = Function() previewText,
                    .Monospace = True,
                    .LtrValue = True}
                Dim verdictRow As New InfoSetting("verdict", String.Empty) With {
                    .Value = Function() TextEncodingChoice.VerdictText(shown.UnreadableCount),
                    .Tone = Function() If(shown.UnreadableCount = 0, Tone.Ok, Tone.Warning)}
                Return {New SettingGroup("preview", String.Empty) With {
                    .Collapsible = False,
                    .Rows = New SettingBase() {linesRow, verdictRow}}}
            End Function

        Return New PickerDialog("text-encoding", Localization.T("Открыть в другой кодировке"), PickerKind.Candidates) With {
            .Width = DialogWidth.Wide,
            .Subject = Localization.TF("Кодировка для файла {0}", Localization.LtrValue(If(fileName, String.Empty))),
            .Candidates = CandidateList(),
            .Initial = current.ToString(CultureInfo.InvariantCulture),
            .Preview = preview,
            .AcceptCaption = Localization.T("Открыть"),
            .ExtraAnswer = If(canDetect,
                              New DialogAnswer("auto", Localization.T("Определять автоматически"), AnswerRole.Other) With {.Glyph = "action.reset"},
                              Nothing),
            .HelpSurface = "text-encoding"}
    End Function

    Friend Shared Function Pick(owner As IWin32Window, fileName As String, bytes As Byte(), length As Integer,
                                isTruncated As Boolean, current As Integer, canDetect As Boolean) As Integer?
        Dim outcome As DialogOutcome = KitDialogHost.Show(owner, Picker(fileName, bytes, length, isTruncated, current, canDetect))
        If String.Equals(outcome.AnswerId, "auto", StringComparison.Ordinal) Then Return 0
        Dim codePage As Integer
        If outcome.IsAffirmative AndAlso Integer.TryParse(outcome.Picked, NumberStyles.Integer, CultureInfo.InvariantCulture, codePage) Then
            Return codePage
        End If
        Return Nothing
    End Function

    Private Shared Function GroupName(group As TextEncodingGroup) As String
        Select Case group
            Case TextEncodingGroup.Unicode : Return Localization.T("Юникод")
            Case TextEncodingGroup.Cyrillic : Return Localization.T("Кириллица")
            Case TextEncodingGroup.Western : Return Localization.T("Западноевропейские")
            Case Else : Return Localization.T("Восточноазиатские")
        End Select
    End Function

End Class
#End If
