#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Runtime.CompilerServices
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Sza.UiKit.Model

''' <summary>doc-convert (structure/v-dialogs.md 1.4a, Q-D1, 22-H2): one D5 with a radio choice of four modes;
''' returns the index of AskSpecs.DocumentConvert* so the caller's Select Case stays unchanged.</summary>
Friend NotInheritable Class DocumentConvertDialogs

    Private Sub New()
    End Sub

    Friend Shared Function Editor(fileName As String, converterVersion As String, rememberedMode As String,
                                  opensInViewer As Boolean, recognitionForced As Boolean, scopeNote As String,
                                  chosen As StrongBox(Of String)) As EditorDialog
        Dim initialMode As String = If(String.IsNullOrEmpty(rememberedMode), DocHtmlJobArguments.ModeBrowser, rememberedMode)
        Dim mode As New ChoiceSetting("mode", Localization.TF("Сделать из «{0}» HTML-страницу в doc-html-translate?", fileName)) With {
            .Style = ChoiceStyle.Radio,
            .Choices = Function() {
                New ChoiceItem(DocHtmlJobArguments.ModeBrowser, Localization.T("Открыть в браузере")),
                New ChoiceItem(DocHtmlJobArguments.ModeConvert, Localization.T("Только преобразовать")),
                New ChoiceItem(DocHtmlJobArguments.ModeLocal, Localization.T("Перевести через Ollama")),
                New ChoiceItem(DocHtmlJobArguments.ModePaid, Localization.T("Перевести через Google"))},
            .Read = Function() initialMode}
        Dim detail As New InfoSetting("detail", String.Empty) With {
            .Value = Function() AskSpecs.DocumentConvertDetail(converterVersion, opensInViewer, recognitionForced, scopeNote)}
        Dim save As Func(Of DraftValues, CancellationToken, Task(Of DraftResult)) =
            Function(draft As DraftValues, token As CancellationToken)
                chosen.Value = If(draft.Get(Of String)("mode"), initialMode)
                Return Task.FromResult(DraftResult.Applied)
            End Function
        Return New EditorDialog("doc-convert", Localization.T("Обработать в doc-html-translate"),
                                {New SettingGroup("convert", String.Empty) With {.Collapsible = False, .Rows = New SettingBase() {mode, detail}}},
                                save) With {
            .Width = DialogWidth.Medium,
            .SaveCaption = Localization.T("Выполнить"),
            .InitialFocus = "mode"}
    End Function

    Friend Shared Function Choose(owner As IWin32Window, fileName As String, converterVersion As String, rememberedMode As String,
                                  opensInViewer As Boolean, recognitionForced As Boolean, scopeNote As String) As Integer
        Dim chosen As New StrongBox(Of String)(Nothing)
        Dim spec As EditorDialog = Editor(fileName, converterVersion, rememberedMode, opensInViewer, recognitionForced, scopeNote, chosen)
        If Not KitDialogHost.Show(owner, spec).IsAffirmative Then Return AskSpecs.DocumentConvertCancel
        Select Case chosen.Value
            Case DocHtmlJobArguments.ModeConvert : Return AskSpecs.DocumentConvertOnly
            Case DocHtmlJobArguments.ModeLocal : Return AskSpecs.DocumentConvertLocal
            Case DocHtmlJobArguments.ModePaid : Return AskSpecs.DocumentConvertPaid
            Case Else : Return AskSpecs.DocumentConvertBrowser
        End Select
    End Function

End Class
#End If
