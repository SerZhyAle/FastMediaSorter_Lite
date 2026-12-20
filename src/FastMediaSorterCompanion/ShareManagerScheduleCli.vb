Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion.AppCommands

''' <summary>
''' Command-line handlers for the Share Manager's schedule management verbs (ticket L0345, APP-COMMANDS 0.3):
''' <c>schedule add</c>, <c>schedule remove</c>, <c>schedule run</c> and <c>schedule history</c>.
''' Keeps validation identical to the editor (<see cref="ScheduledValidation"/> and <see cref="FileDoBackupProbe"/>)
''' and never writes the store directly when a manager is expected to own it.
''' </summary>
Friend Module ShareManagerScheduleCli

    Friend Function CheckInstalled(requestId As String, verb As String) As CommandResponse
        Select Case verb
            Case "schedule open", "schedule add", "schedule remove", "schedule run", "schedule list", "schedule history"
                If Not ScheduledHost.IsOffered() Then
                    Return CommandResponse.ForReason(requestId, CommandReasons.NotRunning,
                        If(ScheduledHost.IsStoreRefused(),
                           Localization.T("Копия из Store не может хранить список операций внутри AppData. Укажите другую папку."),
                           Localization.T("Компонент недоступен. Проверьте установку приложения.")))
                End If
        End Select
        Return Nothing
    End Function

    ''' <summary>Checks component installation for parsed verbs, including <c>show --page</c> (spec 10-G2).</summary>
    Friend Function CheckInstalled(requestId As String, parsed As ParsedCommand) As CommandResponse
        If parsed Is Nothing OrElse parsed.Spec Is Nothing Then Return Nothing
        Dim verb As String = parsed.Spec.Name
        Dim baseCheck As CommandResponse = CheckInstalled(requestId, verb)
        If baseCheck IsNot Nothing Then Return baseCheck
        Select Case verb
            Case "show"
                Dim page As String = parsed.Value("page")
                If Not String.IsNullOrEmpty(page) Then
                    Return CheckInstalledForPage(requestId, page, InstalledLandingFacts())
                End If
            Case "share add", "resource add"
                If Not (InstallComponentSelection.Current.Sharing AndAlso WorkerProcess.IsAvailable()) Then
                    Return CommandResponse.ForReason(requestId, CommandReasons.TargetMissing,
                        Localization.T("Компонент недоступен. Проверьте установку приложения."))
                End If
        End Select
        Return Nothing
    End Function

    ''' <summary>Pure installation check for <c>show --page &lt;pageId&gt;</c> (exit 11, reason <c>target-missing</c>).</summary>
    Friend Function CheckInstalledForPage(requestId As String, pageId As String, facts As LandingFacts) As CommandResponse
        If String.IsNullOrEmpty(pageId) Then Return Nothing
        Dim installed As Boolean
        Select Case pageId
            Case "jump-scheduled"
                installed = facts IsNot Nothing AndAlso facts.Installed IsNot Nothing AndAlso facts.Installed.Contains(ShareLanding.PartScheduling)
            Case "jump-exchange"
                installed = facts IsNot Nothing AndAlso (facts.LocalServer OrElse facts.RemoteGate)
            Case "jump-main"
                installed = True
            Case Else
                installed = ShareLanding.IsInstalled(pageId, facts)
        End Select
        If Not installed Then
            Return CommandResponse.ForReason(requestId, CommandReasons.TargetMissing,
                Localization.T("Компонент недоступен. Проверьте установку приложения."))
        End If
        Return Nothing
    End Function

    Private Function InstalledLandingFacts() As LandingFacts
        Dim parts As New ManagerInstalledParts(Function() "", AddressOf ManagerInstalledParts.FileDoInstalled)
        Return New LandingFacts With {
            .Installed = parts.InstalledIds(),
            .LocalServer = parts.Has("exchange-server"),
            .RemoteGate = parts.Has("remote-admin")
        }
    End Function

    ''' <summary>Checks command-line options that are purely syntactic before starting or contacting the manager
    ''' (APP-COMMANDS rule 3: bad options fail fast with exit 10 without launching anything).</summary>
    Friend Function ValidateClientArguments(parsed As ParsedCommand, workingDir As String, ByRef badToken As String) As Boolean
        badToken = Nothing
        If parsed Is Nothing OrElse parsed.Spec Is Nothing Then Return True
        Select Case parsed.Spec.Name
            Case "schedule add"
                If LaunchArguments.ResolveFolder(parsed.Value("source"), workingDir).Length = 0 Then
                    badToken = "--source"
                    Return False
                End If
                If LaunchArguments.ResolveFolder(parsed.Value("destination"), workingDir).Length = 0 Then
                    badToken = "--destination"
                    Return False
                End If
                Dim minutes As Integer
                If Not ResolveDailyMinutes(parsed.Value("daily"), minutes) Then
                    badToken = "--daily"
                    Return False
                End If
                If parsed.Has("keep") AndAlso parsed.Has("keep-days") Then
                    badToken = "--keep-days"
                    Return False
                End If
                If parsed.Has("keep") Then
                    Dim keepCount As Integer
                    If Not Integer.TryParse(parsed.Value("keep"), NumberStyles.Integer, CultureInfo.InvariantCulture, keepCount) OrElse
                       keepCount < ScheduledOperation.MinBackupKeepCount OrElse keepCount > ScheduledOperation.MaxBackupKeepCount Then
                        badToken = "--keep"
                        Return False
                    End If
                End If
                If parsed.Has("keep-days") Then
                    Dim keepDays As Integer
                    If Not Integer.TryParse(parsed.Value("keep-days"), NumberStyles.Integer, CultureInfo.InvariantCulture, keepDays) OrElse
                       keepDays < ScheduledOperation.MinBackupKeepDays OrElse keepDays > ScheduledOperation.MaxBackupKeepDays Then
                        badToken = "--keep-days"
                        Return False
                    End If
                End If
                If parsed.Flag("keep-monthly") AndAlso Not parsed.Has("keep-days") Then
                    badToken = "--keep-monthly"
                    Return False
                End If
                If parsed.Has("exclude-dir") AndAlso
                   ScheduledValidation.FindInvalidBackupExclude(JoinOptionValues(parsed, "exclude-dir")).Length > 0 Then
                    badToken = "--exclude-dir"
                    Return False
                End If
                If parsed.Has("exclude-file") AndAlso
                   ScheduledValidation.FindInvalidBackupExclude(JoinOptionValues(parsed, "exclude-file")).Length > 0 Then
                    badToken = "--exclude-file"
                    Return False
                End If
            Case "schedule run"
                If Not parsed.Flag("all") AndAlso (parsed.Positionals.Count = 0 OrElse String.IsNullOrWhiteSpace(parsed.Positionals(0))) Then
                    badToken = "target"
                    Return False
                End If
            Case "schedule history"
                If parsed.Has("last") Then
                    Dim lastCount As Integer
                    If Not Integer.TryParse(parsed.Value("last"), NumberStyles.Integer, CultureInfo.InvariantCulture, lastCount) OrElse
                       lastCount < 1 OrElse lastCount > ScheduledJournal.HistoryKeepLines Then
                        badToken = "--last"
                        Return False
                    End If
                End If
        End Select
        Return True
    End Function

    ''' <summary>Parses a 24-hour <c>HH:mm</c> (or <c>H:mm</c>) time into minutes after midnight (0..1439).</summary>
    Friend Function ResolveDailyMinutes(text As String, ByRef minutes As Integer) As Boolean
        ' FMSWIN-0943: one rule with the library's remote editor.
        Return ScheduledRemoteText.ResolveDailyMinutes(text, minutes)
    End Function

    ' FMSWIN-0964: the verbs themselves live in Sza.ScheduledKit (ScheduledCommandLogic), one implementation for every host.
    ' What stays here is the command line: parsing its options and writing the answer as a response.

    Friend Function ToJson(members As IReadOnlyList(Of KeyValuePair(Of String, Object))) As JsonObject
        If members Is Nothing Then Return Nothing
        Dim data As New JsonObject()
        For Each member As KeyValuePair(Of String, Object) In members
            data.Add(member.Key, member.Value)
        Next
        Return data
    End Function

    Private Function ToResponse(requestId As String, answer As ScheduledCommandAnswer, data As JsonObject) As CommandResponse
        Dim message As String = If(answer.BadToken.Length > 0, ShareManagerCommandText.BadValue(answer.BadToken), answer.Message)
        If answer.Succeeded Then Return CommandResponse.Done(requestId, message, data)
        Dim response As CommandResponse = CommandResponse.ForReason(requestId, answer.Reason, message)
        response.Data = data
        Return response
    End Function

    Private Function ParseCount(parsed As ParsedCommand, name As String) As Integer?
        If Not parsed.Has(name) Then Return Nothing
        Dim value As Integer
        ' An unreadable number is out of every range, so the library refuses it in its own order of checks.
        If Not Integer.TryParse(parsed.Value(name), NumberStyles.Integer, CultureInfo.InvariantCulture, value) Then Return Integer.MinValue
        Return value
    End Function

    Private Function JoinOptionValues(parsed As ParsedCommand, name As String) As String
        Dim values As List(Of String) = Nothing
        If Not parsed.Options.TryGetValue(name, values) OrElse values Is Nothing Then Return Nothing
        Return String.Join(";", values)
    End Function

    Friend Function ScheduleAdd(engine As ScheduledEngine, parsed As ParsedCommand, workingDir As String,
                                requestId As String) As CommandResponse
        Dim request As New ScheduledBackupRequest With {
            .Action = If(parsed.Value("action"), ""),
            .Source = LaunchArguments.ResolveFolder(parsed.Value("source"), workingDir),
            .Destination = LaunchArguments.ResolveFolder(parsed.Value("destination"), workingDir),
            .Daily = parsed.Value("daily"),
            .Name = If(parsed.Has("name"), If(parsed.Value("name"), ""), Nothing),
            .Keep = ParseCount(parsed, "keep"),
            .KeepDays = ParseCount(parsed, "keep-days"),
            .KeepMonthly = parsed.Flag("keep-monthly"),
            .SkipLinks = If(parsed.Has("skip-links"), New Boolean?(parsed.Flag("skip-links")), Nothing),
            .ExcludeDirs = JoinOptionValues(parsed, "exclude-dir"),
            .ExcludeFiles = JoinOptionValues(parsed, "exclude-file")}
        Dim answer As ScheduledAddAnswer = ScheduledCommandLogic.AddBackup(engine, request)
        Return ToResponse(requestId, answer, ToJson(answer.Members()))
    End Function

    Friend Function ScheduleRemove(engine As ScheduledEngine, parsed As ParsedCommand, requestId As String) As CommandResponse
        Dim target As String = If(parsed.Positionals.Count > 0, parsed.Positionals(0), "")
        Dim answer As ScheduledRemoveAnswer = ScheduledCommandLogic.Remove(engine, target)
        Return ToResponse(requestId, answer, ToJson(answer.Members()))
    End Function

    Friend Async Function ScheduleRunAsync(engine As ScheduledEngine, parsed As ParsedCommand, requestId As String) As Task(Of CommandResponse)
        Dim target As String = If(parsed.Positionals.Count > 0, parsed.Positionals(0), "")
        Dim answer As ScheduledRunAnswer = Await ScheduledCommandLogic.RunAsync(engine, parsed.Flag("all"), parsed.Flag("wait"), target)
        Dim data As JsonObject = ToJson(answer.Members())
        If answer.Queued Then
            Return New CommandResponse With {.RequestId = requestId, .Status = CommandStatus.Accepted,
                                             .ExitCode = CommandExit.Done, .Message = answer.Message, .Data = data}
        End If
        Return ToResponse(requestId, answer, data)
    End Function

    Friend Function ScheduleHistoryResponse(journal As ScheduledJournal, store As ScheduledStore, parsed As ParsedCommand,
                                            zone As TimeZoneInfo, requestId As String) As CommandResponse
        Dim lastCount As Integer = ParseCount(parsed, "last").GetValueOrDefault(ScheduledCommandLogic.DefaultHistoryLast)
        Dim answer As ScheduledHistoryAnswer = ScheduledCommandLogic.History(journal, store, parsed.Value("operation"), lastCount, zone)
        If String.Equals(answer.Reason, CommandReasons.OperationFailed, StringComparison.Ordinal) Then
            Return New CommandResponse With {.RequestId = requestId, .Status = CommandStatus.Failed,
                                             .ExitCode = CommandExit.Failed, .Message = ShareManagerCommandText.Failed()}
        End If
        Dim data As JsonObject = Nothing
        If answer.Succeeded Then
            Dim list As New List(Of Object)()
            For Each row As ScheduledHistoryRow In answer.Entries
                list.Add(ToJson(row.Members()))
            Next
            data = New JsonObject()
            data.Add("entries", list)
        End If
        Return ToResponse(requestId, answer, data)
    End Function


    Friend Function ScheduleHistoryResponse(requestId As String, parsed As ParsedCommand) As CommandResponse
        ' Rule 12: with scheduling off the store folder is never read or created.
        Dim off As CommandResponse = CheckInstalled(requestId, "schedule history")
        If off IsNot Nothing OrElse Not ScheduledHost.IsOffered() Then Return off
        Dim folder As String = ScheduledStore.DefaultFolder()
        Return ScheduleHistoryResponse(New ScheduledJournal(folder), New ScheduledStore(folder), parsed, TimeZoneInfo.Local, requestId)
    End Function

End Module
