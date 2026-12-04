Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>D6 local account picker «Выберите учётную запись» (structure/sm-server.md 9.11). FMSWIN-0393 stage 15-G2.
''' Used by W3 exchange.devices.joinlocal and W1 exchange-account join-local.</summary>
Friend NotInheritable Class LocalAccountPickerDialog
    Private Sub New()
    End Sub

    Friend Const DialogId As String = "exchange.local.picker"

    Friend Shared Function Build(logins As IReadOnlyList(Of String), Optional preferred As String = Nothing) As PickerDialog
        Dim ordered As IReadOnlyList(Of String) = OrderWithPreferred(logins, preferred)
        Dim candidates As New ListSpec(Of String)(
            "exchange.local.picker.list",
            Function(x) x,
            Function(ct) Task.FromResult(ordered)) With {
            .MultiSelect = False,
            .Filter = False,
            .Sizing = ColumnSizing.Computed,
            .Empty = Function() New EmptyState(Localization.T("Учётных записей нет.")) With {
                .Detail = ExchangeJoinText.JoinLocalAccountsIntro()},
            .Columns = New ListColumn(Of String)() {
                New ListColumn(Of String)("login", ExchangeAdminText.ColumnLogin(), Function(x) x) With {
                    .MinWidth = 200,
                    .Weight = 1,
                    .Required = True,
                    .LtrValue = True}}}

        Return New PickerDialog(DialogId, ExchangeJoinText.JoinLocalAccountsTitle(), PickerKind.Candidates) With {
            .Initial = preferred,
            .Candidates = candidates,
            .Answers = New DialogAnswer() {
                New DialogAnswer("cancel", Localization.T("Отмена"), AnswerRole.Cancel),
                New DialogAnswer("join", Localization.T("Подключить"), AnswerRole.Affirmative) With {.IsDefault = True}},
            .HelpSurface = "exchange-server-settings",
            .HelpAnchor = "exchange-account-admin",
            .Width = DialogWidth.Narrow}
    End Function

    Private Shared Function OrderWithPreferred(logins As IReadOnlyList(Of String), preferred As String) As IReadOnlyList(Of String)
        If logins Is Nothing OrElse logins.Count = 0 Then Return Array.Empty(Of String)()
        If String.IsNullOrEmpty(preferred) Then Return logins
        Dim found As Boolean = logins.Any(Function(l) String.Equals(l, preferred, StringComparison.OrdinalIgnoreCase))
        If Not found Then Return logins
        Dim list As New List(Of String)(logins.Count)
        For Each l As String In logins
            If String.Equals(l, preferred, StringComparison.OrdinalIgnoreCase) Then list.Add(l)
        Next
        For Each l As String In logins
            If Not String.Equals(l, preferred, StringComparison.OrdinalIgnoreCase) Then list.Add(l)
        Next
        Return list
    End Function
End Class
