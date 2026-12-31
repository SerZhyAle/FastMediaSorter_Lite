Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports FastMediaSorterCompanion.AppCommands
Imports Sza.AppCommandsKit

''' <summary>What the manifest and dispatch tests of the Share Manager ask the kit, in the shape the program asks it.</summary>
Friend Module KitCommandTestSupport

    Friend NotInheritable Class DispatchOutcome
        Friend Property RefusalReason As String
        Friend Property Refusal As AppCommandRefusal
        Friend Property Parsed As AppParsedCommand
    End Class

    ''' <summary>The strict parse of the local command line: the refusal, or Nothing and the parsed command.</summary>
    Friend Function ParseWords(words As IList(Of String), manifest As AppCommandManifest, ByRef parsed As AppParsedCommand) As AppCommandRefusal
        parsed = Nothing
        Dim result As AppCommandParseResult = AppCommandParser.Parse(manifest, words.ToList(), AppCommandsProtocol.FmsParseOptions)
        If result.IsRefused Then Return result.Refusal
        If Not result.IsParsed Then
            Return AppCommandRefusal.ForHost(AppCommandReason.UnknownVerb, AppCommandsProtocol.DetailUnknownVerb,
                                             Nothing, Nothing, AppExitCode.Usage)
        End If
        parsed = result.Parsed
        Return Nothing
    End Function

    Friend Function NewRequest(command As String, Optional origin As String = "cli", Optional callerElevated As Boolean = False,
                               Optional schema As Integer = 1, Optional args As IEnumerable(Of String) = Nothing) As AppCommandRequest
        Dim request As New AppCommandRequest With {
            .SchemaVersion = schema, .Command = command, .Origin = origin, .RequestId = Guid.NewGuid().ToString("D"),
            .Extra = AppCommandsProtocol.CreateRequestExtra(0, callerElevated),
            .Args = If(args Is Nothing, New List(Of String)(), args.ToList())}
        Return request
    End Function

    ''' <summary>The decision the running manager makes (TrayContext.RunAppCommand).</summary>
    Friend Function Decide(request As AppCommandRequest, restrictedAllowed As Boolean, busy As Boolean,
                           receiverElevated As Boolean) As DispatchOutcome
        If request.SchemaVersion.GetValueOrDefault() > AppCommandLines.SchemaVersion Then
            Return New DispatchOutcome With {.RefusalReason = AppCommandReason.Schema}
        End If
        If String.IsNullOrWhiteSpace(request.Command) Then Return New DispatchOutcome With {.RefusalReason = AppCommandReason.UnknownVerb}
        Dim dispatcher As New AppCommandDispatcher(
            ShareManagerCommandTable.BuildForParse(),
            AppCommandsProtocol.CreateDispatchOptions(restrictedAllowed, busy, receiverElevated))
        Dim caller As New AppCallerInfo(processId:=AppCommandsProtocol.GetCallerPid(request),
                                        isElevated:=AppCommandsProtocol.GetCallerElevated(request))
        Dim decision As AppDispatchDecision = dispatcher.Evaluate(AppCommandRequestContext.FromRequest(request, caller))
        If decision.IsAllowed Then Return New DispatchOutcome With {.Parsed = decision.Parsed}
        Dim refusal As AppDispatchRefusal = decision.Refusal
        If refusal Is Nothing Then Return New DispatchOutcome With {.RefusalReason = AppCommandReason.Busy}
        Select Case refusal.Kind
            Case AppDispatchRefusalKind.UnknownVerb
                Return New DispatchOutcome With {.RefusalReason = AppCommandReason.UnknownVerb}
            Case AppDispatchRefusalKind.BadArguments
                Return New DispatchOutcome With {.RefusalReason = refusal.ParseRefusal.Reason, .Refusal = refusal.ParseRefusal}
            Case Else
                Return New DispatchOutcome With {.RefusalReason = refusal.Reason}
        End Select
    End Function

    Friend Function ExitOf(reason As String) As Integer
        Return AppCommandsProtocol.FmsReasonTable.Resolve(reason).ExitCode
    End Function

    Friend Function StatusOf(reason As String) As String
        Return AppCommandsProtocol.FmsReasonTable.Resolve(reason).Status
    End Function

    Friend Function OptionOf(spec As AppManifestCommand, name As String) As AppManifestArg
        Return spec.Args.FirstOrDefault(Function(a) Not a.Positional AndAlso String.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))
    End Function

    Friend Function AliasOf(spec As AppManifestCommand, spelling As String) As AppManifestAlias
        Return spec.Aliases.FirstOrDefault(Function(a) String.Equals(a.Spelling, spelling, StringComparison.Ordinal))
    End Function

    Friend Function HasAlias(spec As AppManifestCommand, spelling As String) As Boolean
        Return AliasOf(spec, spelling) IsNot Nothing
    End Function

    Friend Function HasLegacyAlias(spec As AppManifestCommand) As Boolean
        Return spec.Aliases.Any(Function(a) a.Legacy)
    End Function

    ''' <summary>One command as the manifest writes it, on one line.</summary>
    Friend Function ManifestLine(spec As AppManifestCommand) As String
        Dim manifest As New AppCommandManifest()
        manifest.Commands.Add(spec)
        Return AppCommandsProtocol.ToJsonLine(manifest.ToJsonValue(AppManifestWriteOptions.Default).Find("commands").Items(0))
    End Function

End Module
