#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System
Imports System.IO
Imports Sza.AppCommandsKit

' OCR-INVOCATION 1.3 Part 2 section 4: pure decision and response builders for `page status` and
' `page open --in <folder>`. Linked into Lite.Tests (no WinForms/WebView2/Main_Form reference).
Namespace AppCommands

    Friend Module ViewerPageCommands

        Friend Const ReasonOff As String = "off"
        Friend Const ReasonRuntimeMissing As String = "runtime-missing"
        Friend Const ReasonUnsupported As String = "unsupported"

        Friend Function ReadHtmlViewerEnabled() As Boolean
            Try
                Dim raw As String = Interaction.GetSetting(App_name, Second_App_Name, "HtmlViewerEnabled", "0")
                If raw = "1" Then Return True
                If raw = "0" Then Return False
                Dim parsed As Boolean
                Return Boolean.TryParse(raw, parsed) AndAlso parsed
            Catch ex As Exception
                Return False
            End Try
        End Function

        Friend Function ReasonForRuntimeOutcome(outcome As HtmlOutcome) As String
            Select Case outcome
                Case HtmlOutcome.Ok
                    Return String.Empty
                Case HtmlOutcome.Disabled
                    Return ReasonOff
                Case HtmlOutcome.UnsupportedPlatform, HtmlOutcome.LoaderWrongArchitecture
                    Return ReasonUnsupported
                Case Else
                    Return ReasonRuntimeMissing
            End Select
        End Function

        Friend Function ClassifyAvailability(htmlViewerEnabled As Boolean, platformOutcome As HtmlOutcome,
                                             detectRuntime As Func(Of HtmlOutcome)) As (Available As Boolean, Reason As String)
            If platformOutcome <> HtmlOutcome.Ok Then Return (False, ReasonUnsupported)
            If Not htmlViewerEnabled Then Return (False, ReasonOff)
            Dim runtimeOutcome As HtmlOutcome = If(detectRuntime IsNot Nothing, detectRuntime(), HtmlOutcome.RuntimeMissing)
            If runtimeOutcome = HtmlOutcome.Ok Then Return (True, String.Empty)
            Return (False, ReasonForRuntimeOutcome(runtimeOutcome))
        End Function

        Friend Function PageStatusData(available As Boolean, reason As String, recordSchema As Integer) As AppJsonValue
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("available", AppJsonValue.Flag(available))
            If Not available AndAlso Not String.IsNullOrEmpty(reason) Then data.Add("reason", AppJsonValue.Text(reason))
            data.Add("recordSchema", AppJsonValue.Number(CLng(recordSchema)))
            Return data
        End Function

        Friend Function PageStatusMessage(available As Boolean, reason As String) As String
            If available Then Return Localization.T("Просмотр HTML-страниц готов.")
            Select Case reason
                Case ReasonOff
                    Return Localization.T("Просмотр HTML-страниц выключен. Включите его в настройках, раздел «Документы».")
                Case ReasonUnsupported
                    Return Localization.T("Просмотр HTML-страниц недоступен в этой версии Windows. Откройте файл в браузере или посмотрите исходный текст.")
                Case Else
                    Return Localization.T("Не найден компонент Microsoft Edge WebView2. Установите его с сайта Microsoft или откройте файл в браузере.")
            End Select
        End Function

        Friend Function BuildPageStatusResponse(requestId As String, htmlViewerEnabled As Boolean, platformOutcome As HtmlOutcome,
                                                detectRuntime As Func(Of HtmlOutcome)) As AppCommandResponse
            Dim availability = ClassifyAvailability(htmlViewerEnabled, platformOutcome, detectRuntime)
            Dim data As AppJsonValue = PageStatusData(availability.Available, availability.Reason, DocHtmlResultReader.KnownSchemaVersion)
            Return AppCommandsProtocol.DoneResponse(requestId, PageStatusMessage(availability.Available, availability.Reason), data)
        End Function

        Friend Function ResolveFolderArgument(workingDir As String, rawFolder As String, ByRef fullPath As String) As Boolean
            fullPath = Nothing
            If String.IsNullOrWhiteSpace(rawFolder) Then Return False
            Dim trimmed As String = rawFolder.Trim()
            For Each ch As Char In trimmed
                If Char.IsControl(ch) Then Return False
            Next
            If OpenTargets.Classify(trimmed) = OpenTargetClass.Internal Then Return False
            If OpenTargets.HasScheme(trimmed) Then Return False
            Try
                Dim combined As String = If(String.IsNullOrWhiteSpace(workingDir), trimmed, Path.Combine(workingDir, trimmed))
                fullPath = Path.GetFullPath(combined)
                Return Not String.IsNullOrEmpty(fullPath)
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse
                                       TypeOf ex Is PathTooLongException
                fullPath = Nothing
                Return False
            End Try
        End Function

        Friend Function RefusalForAvailability(requestId As String, htmlViewerEnabled As Boolean, platformOutcome As HtmlOutcome,
                                               detectRuntime As Func(Of HtmlOutcome)) As AppCommandResponse
            Dim availability = ClassifyAvailability(htmlViewerEnabled, platformOutcome, detectRuntime)
            If availability.Available Then Return Nothing
            Return New AppCommandResponse With {
                .SchemaVersion = AppCommandLines.SchemaVersion,
                .RequestId = requestId,
                .Status = AppCommandStatus.Refused,
                .ExitCode = AppExitCode.NotReady,
                .Reason = availability.Reason,
                .Message = PageStatusMessage(False, availability.Reason)
            }
        End Function

        Friend Function RefusalForOutcome(requestId As String, outcome As HtmlOutcome) As AppCommandResponse
            If outcome = HtmlOutcome.TimedOut Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.Timeout, Localization.T("Нет ответа за отведённое время."))
            End If
            Select Case outcome
                Case HtmlOutcome.Disabled, HtmlOutcome.UnsupportedPlatform, HtmlOutcome.LoaderWrongArchitecture,
                     HtmlOutcome.RuntimeMissing, HtmlOutcome.LoaderMissing, HtmlOutcome.RequiredApiUnavailable,
                     HtmlOutcome.RuntimeBlocked
                    Dim reason As String = ReasonForRuntimeOutcome(outcome)
                    Return New AppCommandResponse With {
                        .SchemaVersion = AppCommandLines.SchemaVersion,
                        .RequestId = requestId,
                        .Status = AppCommandStatus.Refused,
                        .ExitCode = AppExitCode.NotReady,
                        .Reason = reason,
                        .Message = PageStatusMessage(False, reason)
                    }
                Case Else
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing, Localization.T("Страницу не удалось показать."))
            End Select
        End Function

        Friend Function RefusalForResult(requestId As String, result As DocHtmlResult) As AppCommandResponse
            If result IsNot Nothing AndAlso result.State = DocHtmlResultState.Completed Then Return Nothing
            If result Is Nothing OrElse result.State = DocHtmlResultState.Missing Then
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                    Localization.T("В указанной папке нет готового результата doc-html-translate."))
            End If
            Select Case result.State
                Case DocHtmlResultState.Incomplete
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                        Localization.T("Результат doc-html-translate в этой папке не завершён."))
                Case DocHtmlResultState.NewerSchema
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                        Localization.T("Результат записан более новой версией doc-html-translate и не может быть открыт."))
                Case Else
                    Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                        Localization.T("Результат в этой папке не прошёл проверку и не открыт."))
            End Select
        End Function

        Friend Function PageOpenDoneResponse(requestId As String) As AppCommandResponse
            Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
            data.Add("shown", AppJsonValue.Flag(True))
            Return AppCommandsProtocol.DoneResponse(requestId, Localization.T("Открыто."), data)
        End Function

        Friend Function DisplayNameForResult(result As DocHtmlResult) As String
            If result Is Nothing Then Return DocHtmlResultReader.EntryFileName
            If Not String.IsNullOrWhiteSpace(result.SourcePath) Then
                Dim name As String = Path.GetFileName(result.SourcePath)
                If Not String.IsNullOrWhiteSpace(name) Then Return name
            End If
            If Not String.IsNullOrWhiteSpace(result.OutputDirectory) Then
                Dim dirName As String = Path.GetFileName(result.OutputDirectory.TrimEnd("\"c, "/"c))
                If Not String.IsNullOrWhiteSpace(dirName) Then Return dirName
            End If
            Return DocHtmlResultReader.EntryFileName
        End Function

    End Module

End Namespace
#End If
