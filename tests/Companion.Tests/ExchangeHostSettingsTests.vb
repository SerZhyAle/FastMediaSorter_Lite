Option Strict On

Imports System.Collections.Generic
Imports System.Text
Imports System.Text.Json
Imports System.Drawing
Imports System.Reflection
Imports System.Windows.Forms
Imports FastMediaSorterCompanion
Imports Xunit

<Collection(UiLanguageCollection.Name)>
Public Class ExchangeHostSettingsTests
    <Fact>
    Public Sub Inspect_preserves_old_defaults_and_reads_configured_host_settings()
        Dim legacy As ExchangeProcess.InspectReport = ExchangeProcess.ParseInspect("{}", 0)
        Assert.False(legacy.KeepAwake)
        Assert.Equal(31, legacy.LogRetentionDays)
        Dim current As ExchangeProcess.InspectReport = ExchangeProcess.ParseInspect("{""keepAwake"":true,""logRetentionDays"":7}", 0)
        Assert.True(current.KeepAwake)
        Assert.Equal(7, current.LogRetentionDays)
        Dim status As ExchangeAdminStatus = ExchangeAdminParser.Status("{""keepAwakeActive"":true,""keepAwake"":false,""logRetentionDays"":7}")
        Assert.True(status.KeepAwakeActive)
        Assert.True(status.KeepAwakeReported)
        Assert.False(ExchangeAdminParser.Status("{}").KeepAwakeReported)
        Assert.False(status.KeepAwake)
        Assert.Equal(7, status.LogRetentionDays)
    End Sub

    <Fact>
    Public Sub Explicit_off_is_sent_and_missing_host_settings_are_not_in_other_requests()
        Dim request As New ExchangeAdminRequest("host.settings") With {.KeepAwake = False, .LogRetentionDays = 7}
        Using doc As JsonDocument = JsonDocument.Parse(Encoding.UTF8.GetString(request.ToJsonBytes()))
            Assert.False(doc.RootElement.GetProperty("keepAwake").GetBoolean())
            Assert.Equal(7, doc.RootElement.GetProperty("logRetentionDays").GetInt32())
        End Using
        Assert.DoesNotContain("keepAwake", Encoding.UTF8.GetString(New ExchangeAdminRequest("status").ToJsonBytes()))
    End Sub

    <Fact>
    Public Sub Retention_statement_and_host_controls_are_translated_in_all_languages()
        Dim previous As String = Localization.CurrentCode
        Dim keys As String() = {"Не давать ПК уснуть, пока сервер работает", "Хранить журналы, дней", "Применить настройки сервера",
            "Продлить сертификат с тем же ключом", "Запрос удержания от сна действует", "Запрос удержания от сна не действует"}
        Try
            For Each code As String In Localization.Codes
                Localization.CurrentCode = code
                Assert.Contains("7", String.Join(" ", ExchangeStatement.Paragraphs(7)))
                Assert.DoesNotContain("31", String.Join(" ", ExchangeStatement.Paragraphs(7)))
                For Each key As String In keys
                    Dim text As String = Localization.T(key)
                    Assert.NotEmpty(text)
                    If code <> "ru" Then Assert.NotEqual(key, text)
                Next
            Next
        Finally
            Localization.CurrentCode = previous
        End Try
    End Sub
End Class
