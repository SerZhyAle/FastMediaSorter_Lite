#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Text
Imports System.Text.Json

Public NotInheritable Class DocHtmlCapabilities
    Public Property ExePath As String = ""
    Public Property VersionText As String = ""
    Public Property HasDoctor As Boolean
    Public Property HasInputCheck As Boolean
    Public Property HasOutputStatus As Boolean
    Public Property HasConvert As Boolean
    Public Property HasOcrLangs As Boolean
    Public Property HasUiOpen As Boolean
End Class

Public NotInheritable Class DocHtmlToolInfo
    Public Property Found As Boolean
    Public Property Version As String = ""
End Class

Public NotInheritable Class DocHtmlFormatReadiness
    Public Property Ext As String = ""
    Public Property Tool As String = ""
    Public Property Ready As Boolean
    Public Property OptionalTool As String = ""
End Class

Public NotInheritable Class DocHtmlDoctorReport
    Public Property Version As String = ""
    Public Property Packaged As Boolean
    Public Property Tools As New Dictionary(Of String, DocHtmlToolInfo)(StringComparer.OrdinalIgnoreCase)
    Public Property Formats As New Dictionary(Of String, DocHtmlFormatReadiness)(StringComparer.OrdinalIgnoreCase)
    Public Property OcrLangs As New List(Of String)()
    Public Property GoogleKeyPresent As Boolean
End Class

Public NotInheritable Class DocHtmlInputIssue
    Public Property Code As String = ""
    Public Property Level As String = ""
    Public Property Detail As String = ""
End Class

Public NotInheritable Class DocHtmlInputCheckResult
    Public Property State As String = ""
    Public Property Issues As New List(Of DocHtmlInputIssue)()

    Public ReadOnly Property IsBlocking As Boolean
        Get
            Return String.Equals(State, "action", StringComparison.OrdinalIgnoreCase)
        End Get
    End Property
End Class

Public NotInheritable Class DocHtmlOutputStatus
    Public Property Exists As Boolean
    Public Property Complete As Boolean
    Public Property Stale As Boolean
    Public Property Reason As String = ""
    Public Property OutputDir As String = ""
    Public Property EntryFile As String = ""
    Public Property PageFile As String = ""
    Public Property Translation As String = ""
    Public Property ToolVersion As String = ""

    Public ReadOnly Property IsReusable As Boolean
        Get
            Return Exists AndAlso Complete AndAlso Not Stale AndAlso Not String.IsNullOrEmpty(OutputDir)
        End Get
    End Property
End Class

Public NotInheritable Class DocHtmlConvertResult
    Public Property Outcome As String = ""
    Public Property OutputDir As String = ""
    Public Property EntryFile As String = ""
    Public Property PageFile As String = ""
    Public Property Translation As String = ""
    Public Property ExitCode As Integer
End Class

''' <summary>
''' Queries and parses doc-html-translate APP-COMMANDS verbs (<c>commands --json</c>, <c>doctor --json</c>,
''' <c>input check --json</c>, <c>output status --json</c>, and <c>convert --result</c>) with safe fallbacks for
''' older converter builds (FMSWIN-0765).
''' </summary>
Public NotInheritable Class DocHtmlConverterClient
    Public Const QueryTimeoutMs As Integer = 10000
    Public Const MaxOutputChars As Integer = 1024 * 1024
    Public Const MaxResultFileBytes As Integer = 64 * 1024

    Private Shared ReadOnly CacheLock As New Object()
    Private Shared ReadOnly CapabilitiesCache As New Dictionary(Of String, DocHtmlCapabilities)(StringComparer.Ordinal)
    Private Shared ReadOnly DoctorCache As New Dictionary(Of String, DocHtmlDoctorReport)(StringComparer.Ordinal)

    Private Sub New()
    End Sub

    Public Shared Sub ClearCache()
        SyncLock CacheLock
            CapabilitiesCache.Clear()
            DoctorCache.Clear()
        End SyncLock
    End Sub

    Public Shared Function ParseCommandsManifest(json As String, Optional exePath As String = "", Optional versionText As String = "") As DocHtmlCapabilities
        Dim caps As New DocHtmlCapabilities With {.ExePath = If(exePath, ""), .VersionText = If(versionText, "")}
        If String.IsNullOrWhiteSpace(json) OrElse json.Length > MaxOutputChars Then Return caps
        Try
            Using doc = JsonDocument.Parse(json)
                Dim root = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return caps
                Dim commands As JsonElement
                If Not root.TryGetProperty("commands", commands) OrElse commands.ValueKind <> JsonValueKind.Array Then Return caps
                For Each item In commands.EnumerateArray()
                    If item.ValueKind <> JsonValueKind.Object Then Continue For
                    Dim name As String = StringMember(item, "name")
                    Select Case name
                        Case "doctor" : caps.HasDoctor = True
                        Case "input check" : caps.HasInputCheck = True
                        Case "output status" : caps.HasOutputStatus = True
                        Case "convert" : caps.HasConvert = True
                        Case "ocr langs" : caps.HasOcrLangs = True
                        Case "open" : caps.HasUiOpen = True
                    End Select
                Next
            End Using
        Catch ex As JsonException
        End Try
        Return caps
    End Function

    Public Shared Function ParseDoctor(json As String) As DocHtmlDoctorReport
        If String.IsNullOrWhiteSpace(json) OrElse json.Length > MaxOutputChars Then Return Nothing
        Try
            Using doc = JsonDocument.Parse(json)
                Dim root = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return Nothing
                Dim report As New DocHtmlDoctorReport With {
                    .Version = StringMember(root, "version"),
                    .Packaged = BoolMember(root, "packaged"),
                    .GoogleKeyPresent = BoolMember(root, "googleKeyPresent")
                }
                Dim tools As JsonElement
                If root.TryGetProperty("tools", tools) AndAlso tools.ValueKind = JsonValueKind.Object Then
                    For Each prop In tools.EnumerateObject()
                        If prop.Value.ValueKind <> JsonValueKind.Object Then Continue For
                        report.Tools(prop.Name) = New DocHtmlToolInfo With {
                            .Found = BoolMember(prop.Value, "found"),
                            .Version = StringMember(prop.Value, "version")
                        }
                    Next
                End If
                Dim formats As JsonElement
                If root.TryGetProperty("formats", formats) AndAlso formats.ValueKind = JsonValueKind.Array Then
                    For Each item In formats.EnumerateArray()
                        If item.ValueKind <> JsonValueKind.Object Then Continue For
                        Dim ext As String = StringMember(item, "ext")
                        If ext.Length = 0 Then Continue For
                        report.Formats(ext) = New DocHtmlFormatReadiness With {
                            .Ext = ext,
                            .Tool = StringMember(item, "tool"),
                            .Ready = BoolMember(item, "ready"),
                            .OptionalTool = StringMember(item, "optionalTool")
                        }
                    Next
                End If
                Dim langs As JsonElement
                If root.TryGetProperty("ocrLangs", langs) AndAlso langs.ValueKind = JsonValueKind.Array Then
                    For Each item In langs.EnumerateArray()
                        If item.ValueKind = JsonValueKind.String Then
                            Dim code = item.GetString()
                            If Not String.IsNullOrWhiteSpace(code) Then report.OcrLangs.Add(code)
                        End If
                    Next
                End If
                Return report
            End Using
        Catch ex As JsonException
            Return Nothing
        End Try
    End Function

    Public Shared Function ParseInputCheck(json As String) As DocHtmlInputCheckResult
        If String.IsNullOrWhiteSpace(json) OrElse json.Length > MaxOutputChars Then Return Nothing
        Try
            Using doc = JsonDocument.Parse(json)
                Dim root = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return Nothing
                Dim state As String = StringMember(root, "state")
                If state.Length = 0 Then Return Nothing
                Dim check As New DocHtmlInputCheckResult With {.State = state}
                Dim issues As JsonElement
                If root.TryGetProperty("issues", issues) AndAlso issues.ValueKind = JsonValueKind.Array Then
                    For Each item In issues.EnumerateArray()
                        If item.ValueKind <> JsonValueKind.Object Then Continue For
                        Dim code As String = StringMember(item, "code")
                        If code.Length = 0 Then Continue For
                        check.Issues.Add(New DocHtmlInputIssue With {
                            .Code = code,
                            .Level = StringMember(item, "level"),
                            .Detail = StringMember(item, "detail")
                        })
                    Next
                End If
                Return check
            End Using
        Catch ex As JsonException
            Return Nothing
        End Try
    End Function

    Public Shared Function ParseOutputStatus(json As String) As DocHtmlOutputStatus
        If String.IsNullOrWhiteSpace(json) OrElse json.Length > MaxOutputChars Then Return Nothing
        Try
            Using doc = JsonDocument.Parse(json)
                Dim root = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return Nothing
                Dim hasExists As JsonElement
                If Not root.TryGetProperty("exists", hasExists) Then Return Nothing
                Return New DocHtmlOutputStatus With {
                    .Exists = BoolMember(root, "exists"),
                    .Complete = BoolMember(root, "complete"),
                    .Stale = BoolMember(root, "stale"),
                    .Reason = StringMember(root, "reason"),
                    .OutputDir = StringMember(root, "outputDir"),
                    .EntryFile = StringMember(root, "entryFile"),
                    .PageFile = StringMember(root, "pageFile"),
                    .Translation = StringMember(root, "translation"),
                    .ToolVersion = StringMember(root, "toolVersion")
                }
            End Using
        Catch ex As JsonException
            Return Nothing
        End Try
    End Function

    Public Shared Function ParseConvertResult(json As String) As DocHtmlConvertResult
        If String.IsNullOrWhiteSpace(json) OrElse json.Length > MaxResultFileBytes Then Return Nothing
        Try
            Using doc = JsonDocument.Parse(json)
                Dim root = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return Nothing
                Dim outcome As String = StringMember(root, "outcome")
                If outcome.Length = 0 Then Return Nothing
                Return New DocHtmlConvertResult With {
                    .Outcome = outcome,
                    .OutputDir = StringMember(root, "outputDir"),
                    .EntryFile = StringMember(root, "entryFile"),
                    .PageFile = StringMember(root, "pageFile"),
                    .Translation = StringMember(root, "translation"),
                    .ExitCode = IntMember(root, "exitCode")
                }
            End Using
        Catch ex As JsonException
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' Combines <c>convert --result</c> with the viewer's own verification of the output directory.
    ''' Cancellation, timeout, and unsafe/foreign/newer-schema checks always win over the result JSON.
    ''' </summary>
    Public Shared Function MapConvertResultOutcome(convertResult As DocHtmlConvertResult, verifiedResult As DocHtmlResult,
                                                 exitCode As Integer, cancelled As Boolean, timedOut As Boolean) As DocHtmlJobOutcome
        If timedOut Then Return DocHtmlJobOutcome.TimedOut
        If cancelled Then Return DocHtmlJobOutcome.Cancelled
        If verifiedResult Is Nothing Then Return DocHtmlJobOutcome.Failed
        If verifiedResult.State = DocHtmlResultState.NewerSchema Then Return DocHtmlJobOutcome.NewerSchema
        If verifiedResult.State = DocHtmlResultState.Unsafe Then Return DocHtmlJobOutcome.Unsafe
        If verifiedResult.State = DocHtmlResultState.Foreign AndAlso (exitCode = 0 OrElse exitCode = 4) Then
            Return DocHtmlJobOutcome.RecordNotRecognized
        End If
        If convertResult IsNot Nothing AndAlso verifiedResult.State = DocHtmlResultState.Completed AndAlso (exitCode = 0 OrElse exitCode = 4) Then
            Select Case convertResult.Outcome
                Case "converted", "reused"
                    Return DocHtmlJobOutcome.Converted
                Case "translated"
                    Return If(exitCode = 0, DocHtmlJobOutcome.FullyTranslated, DocHtmlJobOutcome.PartiallyTranslated)
                Case "partial"
                    Return DocHtmlJobOutcome.PartiallyTranslated
                Case "skipped"
                    Return If(exitCode = 4, DocHtmlJobOutcome.TranslationUnavailable, DocHtmlJobOutcome.TranslationSkipped)
            End Select
        End If
        Return DocHtmlResultReader.Outcome(verifiedResult, exitCode, cancelled, timedOut)
    End Function

    Public Shared Function BuildInputCheckArguments(inputPath As String, Optional mode As String = "",
                                                   Optional options As DocHtmlJobOptions = Nothing) As IReadOnlyList(Of String)
        If Not DocHtmlJobArguments.IsAbsolutePath(inputPath) Then Return Nothing
        Dim args As New List(Of String) From {"input", "check", "--in", inputPath}
        Dim o = If(options, New DocHtmlJobOptions())
        If String.Equals(mode, DocHtmlJobArguments.ModePaid, StringComparison.Ordinal) Then
            args.Add("--google")
        ElseIf String.Equals(mode, DocHtmlJobArguments.ModeLocal, StringComparison.Ordinal) Then
            args.Add("--ollama")
            If Not AddOptionValue(args, "--ollama-model", o.LocalModel, AddressOf DocHtmlJobArguments.IsModelName) Then Return Nothing
        End If
        If o.OcrForce Then args.Add("--ocr")
        If Not AddOptionValue(args, "--ocr-lang", o.OcrLanguages, AddressOf DocHtmlJobArguments.IsLanguageList) Then Return Nothing
        If Not AddOptionValue(args, "--src", o.SourceLanguage, AddressOf DocHtmlJobArguments.IsLanguageList) Then Return Nothing
        args.Add("--json")
        Return args
    End Function

    Public Shared Function BuildOutputStatusArguments(inputPath As String, folderPath As String, mode As String,
                                                      Optional options As DocHtmlJobOptions = Nothing) As IReadOnlyList(Of String)
        If Not DocHtmlJobArguments.IsAbsolutePath(inputPath) Then Return Nothing
        If Not DocHtmlJobArguments.IsKnownMode(mode) Then Return Nothing
        If Not String.IsNullOrEmpty(folderPath) AndAlso Not DocHtmlJobArguments.IsAbsolutePath(folderPath) Then Return Nothing
        Dim o = If(options, New DocHtmlJobOptions())
        Dim args As New List(Of String) From {"output", "status", "--in", inputPath}
        If Not String.IsNullOrEmpty(folderPath) Then
            args.Add("--folder")
            args.Add(folderPath)
        End If
        If String.Equals(mode, DocHtmlJobArguments.ModeConvert, StringComparison.Ordinal) Then
            args.Add("--notranslate")
        ElseIf String.Equals(mode, DocHtmlJobArguments.ModeLocal, StringComparison.Ordinal) Then
            args.Add("--ollama")
            If Not AddOptionValue(args, "--ollama-model", o.LocalModel, AddressOf DocHtmlJobArguments.IsModelName) Then Return Nothing
            If Not AddOptionValue(args, "--src", o.SourceLanguage, AddressOf DocHtmlJobArguments.IsLanguageList) Then Return Nothing
            If Not AddOptionValue(args, "--dst", o.TargetLanguage, AddressOf DocHtmlJobArguments.IsLanguageList) Then Return Nothing
        ElseIf String.Equals(mode, DocHtmlJobArguments.ModePaid, StringComparison.Ordinal) Then
            args.Add("--google")
            If Not AddOptionValue(args, "--src", o.SourceLanguage, AddressOf DocHtmlJobArguments.IsLanguageList) Then Return Nothing
            If Not AddOptionValue(args, "--dst", o.TargetLanguage, AddressOf DocHtmlJobArguments.IsLanguageList) Then Return Nothing
        End If
        If o.OcrForce Then args.Add("--ocr")
        If Not AddOptionValue(args, "--ocr-lang", o.OcrLanguages, AddressOf DocHtmlJobArguments.IsLanguageList) Then Return Nothing
        args.Add("--json")
        Return args
    End Function

    ''' <summary>
    ''' Formats blocking <c>input check</c> issues in plain words for the user (naming Calibre, 7-Zip, or FileDO when missing).
    ''' </summary>
    Public Shared Function DescribeBlockingIssues(check As DocHtmlInputCheckResult, fileName As String) As String
        If check Is Nothing OrElse Not check.IsBlocking Then Return ""
        Dim shown As String = If(String.IsNullOrWhiteSpace(fileName), "", fileName)
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        Dim parts As New List(Of String)()
        For Each issue In check.Issues
            If issue Is Nothing Then Continue For
            If Not String.Equals(issue.Level, "action", StringComparison.OrdinalIgnoreCase) AndAlso check.Issues.Count > 1 Then Continue For
            Dim msg As String
            Select Case issue.Code
                Case "calibre"
                    msg = Localization.TF("Для обработки «{0}» нужен установленный Calibre.", shown)
                Case "sevenzip"
                    msg = Localization.TF("Для обработки «{0}» нужен установленный 7-Zip.", shown)
                Case "input"
                    msg = Localization.TF("Файл «{0}» пустой или недоступен для чтения.", shown)
                Case "filedo"
                    msg = Localization.TF("Для обработки «{0}» нужен установленный FileDO.", shown)
                Case "fdsecScreen"
                    msg = Localization.TF("Файл «{0}» не является корректным защищённым контейнером.", shown)
                Case Else
                    msg = Localization.TF("doc-html-translate не может обработать «{0}» с текущими компонентами.", shown)
            End Select
            If seen.Add(msg) Then parts.Add(msg)
        Next
        If parts.Count = 0 Then
            Return Localization.TF("doc-html-translate не может обработать «{0}» с текущими компонентами.", shown)
        End If
        Return String.Join(" ", parts)
    End Function

    Public Shared Function GetCapabilities(exe As String, versionText As String) As DocHtmlCapabilities
        If String.IsNullOrWhiteSpace(exe) Then Return New DocHtmlCapabilities()
        Dim key As String = CacheKey(exe, versionText)
        SyncLock CacheLock
            Dim cached As DocHtmlCapabilities = Nothing
            If CapabilitiesCache.TryGetValue(key, cached) Then Return cached
        End SyncLock

        Dim code As Integer = -1
        Dim stdoutText As String = ""
        Dim caps As DocHtmlCapabilities
        If RunJsonQuery(exe, New String() {"commands", "--json"}, QueryTimeoutMs, code, stdoutText) AndAlso code = 0 Then
            caps = ParseCommandsManifest(stdoutText, exe, versionText)
        Else
            caps = New DocHtmlCapabilities With {.ExePath = exe, .VersionText = If(versionText, "")}
        End If
        SyncLock CacheLock
            CapabilitiesCache(key) = caps
        End SyncLock
        Return caps
    End Function

    Public Shared Function GetDoctor(exe As String, versionText As String, caps As DocHtmlCapabilities) As DocHtmlDoctorReport
        If caps Is Nothing OrElse Not caps.HasDoctor OrElse String.IsNullOrWhiteSpace(exe) Then Return Nothing
        Dim key As String = CacheKey(exe, versionText)
        SyncLock CacheLock
            Dim cached As DocHtmlDoctorReport = Nothing
            If DoctorCache.TryGetValue(key, cached) Then Return cached
        End SyncLock

        Dim code As Integer = -1
        Dim stdoutText As String = ""
        Dim report As DocHtmlDoctorReport = Nothing
        If RunJsonQuery(exe, New String() {"doctor", "--json"}, QueryTimeoutMs, code, stdoutText) AndAlso code = 0 Then
            report = ParseDoctor(stdoutText)
        End If
        SyncLock CacheLock
            DoctorCache(key) = report
        End SyncLock
        Return report
    End Function

    Public Shared Function RunInputCheck(exe As String, inputPath As String, caps As DocHtmlCapabilities,
                                         Optional mode As String = "", Optional options As DocHtmlJobOptions = Nothing) As DocHtmlInputCheckResult
        If caps Is Nothing OrElse Not caps.HasInputCheck OrElse String.IsNullOrWhiteSpace(exe) Then Return Nothing
        Dim args = BuildInputCheckArguments(inputPath, mode, options)
        If args Is Nothing Then Return Nothing
        Dim code As Integer = -1
        Dim stdoutText As String = ""
        If Not RunJsonQuery(exe, args, QueryTimeoutMs, code, stdoutText) OrElse code <> 0 Then Return Nothing
        Return ParseInputCheck(stdoutText)
    End Function

    Public Shared Function RunOutputStatus(exe As String, inputPath As String, folderPath As String, mode As String,
                                           options As DocHtmlJobOptions, caps As DocHtmlCapabilities) As DocHtmlOutputStatus
        If caps Is Nothing OrElse Not caps.HasOutputStatus OrElse String.IsNullOrWhiteSpace(exe) Then Return Nothing
        Dim args = BuildOutputStatusArguments(inputPath, folderPath, mode, options)
        If args Is Nothing Then Return Nothing
        Dim code As Integer = -1
        Dim stdoutText As String = ""
        If Not RunJsonQuery(exe, args, QueryTimeoutMs, code, stdoutText) OrElse code <> 0 Then Return Nothing
        Return ParseOutputStatus(stdoutText)
    End Function

    Private Shared Function CacheKey(exe As String, versionText As String) As String
        Return If(exe, "").Trim().ToLowerInvariant() & "|" & If(versionText, "").Trim()
    End Function

    Private Shared Function AddOptionValue(args As List(Of String), flag As String, value As String, accept As Func(Of String, Boolean)) As Boolean
        If String.IsNullOrEmpty(value) Then Return True
        If Not accept(value) Then Return False
        args.Add(flag)
        args.Add(value)
        Return True
    End Function

    Private Shared Function RunJsonQuery(exe As String, args As IReadOnlyList(Of String), timeoutMs As Integer,
                                         ByRef exitCode As Integer, ByRef stdoutText As String) As Boolean
        exitCode = -1
        stdoutText = ""
        Dim psi As New ProcessStartInfo(exe) With {
            .UseShellExecute = False,
            .CreateNoWindow = True,
            .RedirectStandardOutput = True,
            .RedirectStandardError = True,
            .StandardOutputEncoding = Encoding.UTF8,
            .WorkingDirectory = Path.GetTempPath()
        }
        For Each item In args
            psi.ArgumentList.Add(item)
        Next
        Try
            Using proc As Process = Process.Start(psi)
                If proc Is Nothing Then Return False
                proc.StandardError.ReadToEndAsync()
                Dim reading = ReadBoundedOutputAsync(proc.StandardOutput, MaxOutputChars)
                If Not proc.WaitForExit(timeoutMs) Then
                    Try
                        proc.Kill(entireProcessTree:=True)
                    Catch ex As InvalidOperationException
                    Catch ex As ComponentModel.Win32Exception
                    End Try
                    Return False
                End If
                If reading.Wait(1000) Then
                    stdoutText = reading.Result
                End If
                exitCode = proc.ExitCode
                Return True
            End Using
        Catch ex As Exception When TypeOf ex Is ComponentModel.Win32Exception OrElse
                                   TypeOf ex Is InvalidOperationException OrElse
                                   TypeOf ex Is IOException
            AppFileLogger.LogException("doc-html-translate command query", ex)
            Return False
        End Try
    End Function

    Private Shared Async Function ReadBoundedOutputAsync(reader As StreamReader, limit As Integer) As System.Threading.Tasks.Task(Of String)
        Dim sb As New StringBuilder()
        Dim buffer(4095) As Char
        Do
            Dim readCount As Integer = Await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(False)
            If readCount <= 0 Then Exit Do
            Dim remaining As Integer = limit - sb.Length
            If remaining > 0 Then
                sb.Append(buffer, 0, Math.Min(readCount, remaining))
            End If
        Loop
        Return sb.ToString()
    End Function

    Private Shared Function StringMember(element As JsonElement, name As String) As String
        Dim value As JsonElement
        If element.TryGetProperty(name, value) AndAlso value.ValueKind = JsonValueKind.String Then Return If(value.GetString(), "")
        Return ""
    End Function

    Private Shared Function BoolMember(element As JsonElement, name As String) As Boolean
        Dim value As JsonElement
        Return element.TryGetProperty(name, value) AndAlso value.ValueKind = JsonValueKind.True
    End Function

    Private Shared Function IntMember(element As JsonElement, name As String) As Integer
        Dim value As JsonElement
        Dim parsed As Integer
        If element.TryGetProperty(name, value) AndAlso value.ValueKind = JsonValueKind.Number AndAlso value.TryGetInt32(parsed) Then Return parsed
        Return 0
    End Function
End Class
#End If
