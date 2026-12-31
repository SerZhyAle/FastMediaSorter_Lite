Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Text
Imports Sza.AppCommandsKit
Imports Xunit
Imports fmsl.AppCommands

''' <summary>
''' FMSWIN-1359: the outward surface of the command profile, frozen byte for byte before the shared command library
''' replaces the code behind it. Scripts, agents, the other program of this product and older running copies read
''' these lines, so an expected text here never changes to suit a library: the library or its configuration does.
''' The manifest is a small one of this file, not the shipped tables, so a new verb never touches these facts.
''' </summary>
Public Class AppCommandsWireSnapshotTests

    Private Const Id As String = "11111111-2222-3333-4444-555555555555"

    ''' <summary>JSON is written here with single quotes.</summary>
    Private Shared Function J(text As String) As String
        Return text.Replace("'"c, """"c)
    End Function

    Private Shared Function Manifest() As AppCommandManifest
        Dim m As New AppCommandManifest With {.Product = "Sample", .Exe = "sample.exe", .CliVersion = "1.0"}
        Dim show As New AppManifestCommand With {.Name = "show", .Summary = "Show", .Synopsis = "show", .ColdStart = AppColdStart.Start, .Since = "1.0",
                                                 .DefaultFor = "sample.exe"}
        show.Aliases.Add(New AppManifestAlias With {.Spelling = "", .Legacy = True, .Answers = False, .AsObject = True})
        show.Aliases.Add(New AppManifestAlias("display"))
        m.Commands.Add(show)
        Dim open As New AppManifestCommand With {.Name = "item open", .Summary = "Open", .Synopsis = "item open <target>", .ColdStart = AppColdStart.Refuse,
                                                 .Since = "1.0", .Risk = AppCommandRisk.WritesUserData, .Remote = AppManifestRemote.Grant("1.0")}
        open.Args.Add(New AppManifestArg With {.Name = "target", .Kind = AppArgumentKind.Path, .Positional = True, .Sensitive = True, .Description = "Target"})
        open.Args.Add(New AppManifestArg With {.Name = "target-file", .Kind = AppArgumentKind.Path, .Description = "File"})
        open.Args.Add(New AppManifestArg With {.Name = "count", .Kind = AppArgumentKind.Int, .DefaultValue = AppJsonValue.Number(1L), .Description = "Count"})
        open.Args.Add(New AppManifestArg With {.Name = "mode", .Kind = AppArgumentKind.Enum, .Values = New List(Of String) From {"fast", "slow"}, .Description = "Mode"})
        open.Args.Add(New AppManifestArg With {.Name = "device", .Kind = AppArgumentKind.Guid, .Description = "Device"})
        open.Args.Add(New AppManifestArg With {.Name = "text", .Kind = AppArgumentKind.String, .RemoteData = True, .Description = "Text"})
        open.Args.Add(New AppManifestArg With {.Name = "json", .Kind = AppArgumentKind.Bool, .Description = "Json"})
        open.OneOf.Add({"target", "target-file"})
        open.Returns.Add(New AppManifestReturn With {.Name = "kind", .Kind = AppArgumentKind.String, .Description = "Kind"})
        open.ExitCodes.Add(New AppManifestExitCode With {.Code = 0, .Meaning = "Done"})
        open.Examples.Add(New AppManifestExample With {.Shell = "cmd", .Line = "sample item open C:\a", .Expect = "exit 0"})
        m.Commands.Add(open)
        Dim build As New AppManifestCommand With {.Name = "build", .Summary = "Build", .Synopsis = "build --out <path>", .ColdStart = AppColdStart.Oneshot,
                                                  .Since = "1.0", .Forward = AppCommandForward.Never, .Audience = AppCommandAudience.Developer, .TimeoutMs = 5000}
        build.Args.Add(New AppManifestArg With {.Name = "out", .Kind = AppArgumentKind.Path, .Required = True, .Description = "Out"})
        m.Commands.Add(build)
        Return m
    End Function

    ''' <summary>One line for either outcome: "verb | options | values | raw" or "reason/detail/token".</summary>
    Private Shared Function Read(ParamArray args As String()) As String
        Dim result As AppCommandParseResult = AppCommandParser.Parse(Manifest(), args, AppCommandsProtocol.FmsParseOptions)
        If result.IsRefused Then
            Assert.Null(result.Parsed)
            Dim refusal As AppCommandRefusal = result.Refusal
            Return refusal.Reason & "/" & AppCommandsProtocol.MapParseDetail(refusal) & "/" & If(AppCommandsProtocol.NormalizeOffendingWord(refusal), "(none)")
        End If
        Assert.True(result.IsParsed)
        Dim parsed As AppParsedCommand = result.Parsed
        Dim options As IEnumerable(Of String) = parsed.Options.OrderBy(Function(p) p.Key, StringComparer.Ordinal).
            Select(Function(p) p.Key & "=" & String.Join("+", p.Value.ToArray()))
        Return parsed.Command.Name & " | " & String.Join(",", options.ToArray()) & " | " & String.Join(",", parsed.Values.ToArray()) &
               " | " & String.Join(" ", parsed.ArgumentsAfterVerb.ToArray())
    End Function

    <Fact>
    Public Sub Accepted_command_lines_read_the_same()
        Assert.Equal("show |  |  | ", Read("show"))
        Assert.Equal("show |  |  | ", Read("SHOW"))
        Assert.Equal("item open |  | C:\a | C:\a", Read("Item", "OPEN", "C:\a"))
        Assert.Equal("item open | count=2 | C:\a | --count 2 C:\a", Read("item", "open", "--count", "2", "C:\a"))
        Assert.Equal("item open | count=-2 | C:\a | --COUNT=-2 C:\a", Read("item", "open", "--COUNT=-2", "C:\a"))
        ' A bare switch is true and never takes the next word: the word stays a value of the verb.
        Assert.Equal("item open | json=true | false | --json false", Read("item", "open", "--json", "false"))
        Assert.Equal("item open | json=false | C:\a | --json=false C:\a", Read("item", "open", "--json=false", "C:\a"))
        ' An option given twice keeps both values in order; it is not refused.
        Assert.Equal("item open | text=a+b | C:\a | --text a --text=b C:\a", Read("item", "open", "--text", "a", "--text=b", "C:\a"))
        Assert.Equal("item open | text= | C:\a | --text= C:\a", Read("item", "open", "--text=", "C:\a"))
        Assert.Equal("item open | text=a=b | C:\a | --text=a=b C:\a", Read("item", "open", "--text=a=b", "C:\a"))
        Assert.Equal("item open | text=-x | C:\a | --text -x C:\a", Read("item", "open", "--text", "-x", "C:\a"))
        Assert.Equal("item open |  | --odd | -- --odd", Read("item", "open", "--", "--odd"))
        Assert.Equal("item open | target-file=C:\t |  | --target-file C:\t", Read("item", "open", "--target-file", "C:\t"))
        Assert.Equal("item open | device={" & Id & "} | - | --device {" & Id & "} -", Read("item", "open", "--device", "{" & Id & "}", "-"))
    End Sub

    <Fact>
    Public Sub Refused_command_lines_name_the_same_reason_detail_and_word()
        Assert.Equal("unknown-verb/unknown-verb/(none)", Read())
        Assert.Equal("unknown-verb/unknown-verb/nothing", Read("Nothing"))
        Assert.Equal("unknown-verb/unknown-verb/(none)", Read("C:\a.jpg"))
        Assert.Equal("unknown-verb/unknown-verb/item", Read("item", "close"))
        Assert.Equal("unknown-verb/unknown-verb/display", Read("display"))
        Assert.Equal("bad-argument/unknown-option/--other", Read("item", "open", "--Other"))
        Assert.Equal("bad-argument/unknown-option/(none)", Read("item", "open", "--C:\secret"))
        Assert.Equal("bad-argument/unknown-option/(none)", Read("item", "open", "-x"))
        Assert.Equal("bad-argument/unknown-option/(none)", Read("item", "open", "/x"))
        Assert.Equal("bad-argument/unknown-option/--target", Read("item", "open", "--target", "C:\a"))
        Assert.Equal("bad-argument/missing-value/--text", Read("item", "open", "--text"))
        Assert.Equal("bad-argument/missing-value/--text", Read("item", "open", "--text", "--json"))
        Assert.Equal("bad-argument/bad-value/--count", Read("item", "open", "--count", "two", "C:\a"))
        Assert.Equal("bad-argument/bad-value/--count", Read("item", "open", "--count", " 2", "C:\a"))
        Assert.Equal("bad-argument/bad-value/--mode", Read("item", "open", "--mode", "Fast", "C:\a"))
        Assert.Equal("bad-argument/bad-value/--device", Read("item", "open", "--device", "x", "C:\a"))
        Assert.Equal("bad-argument/bad-value/--json", Read("item", "open", "--json=True", "C:\a"))
        Assert.Equal("bad-argument/bad-value/target", Read("item", "open", ""))
        Assert.Equal("bad-argument/extra-value/(none)", Read("item", "open", "C:\a", "C:\b"))
        Assert.Equal("bad-argument/extra-value/(none)", Read("show", "x"))
        Assert.Equal("bad-argument/missing-argument/--out", Read("build"))
        Assert.Equal("bad-argument/missing-argument/target", Read("item", "open"))
        Assert.Equal("bad-argument/extra-value/(none)", Read("item", "open", "C:\a", "--target-file", "C:\t"))
        ' Size is judged before the verb, in UTF-8 bytes, one byte of separator for each argument.
        Dim twoBytes As String = ChrW(&H436)
        Assert.Equal("too-large/argument-too-large/(none)", Read("nothing", New String("a"c, 32 * 1024 + 1)))
        Assert.Equal("too-large/argument-too-large/(none)", Read("nothing", String.Concat(Enumerable.Repeat(twoBytes, 16 * 1024 + 1))))
        Assert.Equal("too-large/request-too-large/(none)", Read("nothing", New String("a"c, 32 * 1024), New String("b"c, 32 * 1024)))
    End Sub

    <Fact>
    Public Sub The_request_line_keeps_its_members_order_and_escaping()
        Dim r As New AppCommandRequest With {
            .Command = "item open",
            .WorkingDir = "C:\work",
            .RequestId = Id,
            .Args = New String() {"--text", "a""b"},
            .Extra = AppCommandsProtocol.CreateRequestExtra(0, False)
        }
        Assert.Equal(J("{'schemaVersion':1,'command':'item open','args':['--text','a\'b'],'workingDir':'C:\\work','origin':'cli'," &
                       "'requestId':'" & Id & "','wait':'done','callerPid':0,'callerElevated':false}"), AppCommandsProtocol.WriteRequestLine(r))
        r.Args = Array.Empty(Of String)()
        r.Legacy = True
        r.ResultPath = "r"
        r.EventsPath = "e"
        r.ReplyPath = "p"
        r.Extra = AppCommandsProtocol.CreateRequestExtra(7, True, 5000000000L)
        Assert.Equal(J("{'schemaVersion':1,'command':'item open','args':[],'workingDir':'C:\\work','origin':'cli','legacy':true," &
                       "'requestId':'" & Id & "','wait':'done','resultPath':'r','eventsPath':'e','replyPath':'p','callerPid':7," &
                       "'callerElevated':true,'issuedAtMs':5000000000}"), AppCommandsProtocol.WriteRequestLine(r))
    End Sub

    <Fact>
    Public Sub The_response_line_keeps_its_members_order_and_escaping()
        Dim data As AppJsonValue = AppCommandsProtocol.JsonObj()
        data.Add("name", AppJsonValue.Text(ChrW(&H436) & "<&>'" & ChrW(&H2028) & ChrW(1) & vbTab & "/"))
        data.Add("count", AppJsonValue.Number(3L))
        data.Add("long", AppJsonValue.Number(5000000000L))
        data.Add("ratio", AppJsonValue.Number(0.5R))
        data.Add("none", AppJsonValue.Null)
        Dim list As AppJsonValue = AppCommandsProtocol.JsonArr()
        list.Add(AppJsonValue.Flag(True))
        list.Add(AppCommandsProtocol.JsonObj())
        data.Add("list", list)
        Dim done As AppCommandResponse = AppCommandsProtocol.DoneResponse(Id, "ok", data, command:="show")
        Dim dq As String = """"
        Dim head As String = J("{'schemaVersion':1,'requestId':'" & Id & "','command':'show','status':'done','verdict':'Done','exitCode':0,'message':'ok','data':")
        Assert.Equal(head & "{" & dq & "name" & dq & ":" & dq & ChrW(&H436) & "<&>'\u2028\u0001\t/" & dq &
                     J(",'count':3,'long':5000000000,'ratio':0.5,'none':null,'list':[true,{}]}}"), AppCommandsProtocol.WriteResponseLine(done))
        ' No command, no message: both members are left out, never null. An accepted answer carries no reason.
        Dim accepted As New AppCommandResponse With {.RequestId = Id, .Status = AppCommandStatus.Accepted, .Reason = "busy"}
        Assert.Equal(J("{'schemaVersion':1,'requestId':'" & Id & "','status':'accepted','verdict':'Done','exitCode':0}"), AppCommandsProtocol.WriteResponseLine(accepted))
    End Sub

    <Fact>
    Public Sub Every_reason_answers_with_the_same_status_verdict_and_exit()
        Dim expected As String() = {
            "unknown-verb refused/Not proven/10", "bad-argument refused/Not proven/10", "too-large refused/Not proven/10",
            "schema refused/Not proven/2", "switch-off refused/Not proven/12", "elevation refused/Not proven/12",
            "busy busy/Not proven/11", "not-running refused/Not proven/11", "target-missing failed/Not proven/11",
            "timeout failed/Not proven/2", "cancelled failed/Stopped/16", "error failed/Failed/1", "no-space failed/Not proven/13",
            "io-error failed/Not proven/14", "network failed/Not proven/15", "response-too-large failed/Failed/1",
            "exists failed/Not proven/11", "untrusted-cert refused/Not proven/10",
            "needs-person refused/Not proven/12"}
        Assert.Equal(expected, CommandReasons.All.Select(AddressOf Answer).ToArray())
        ' A token outside the closed list: a remote one with its own row, and one nobody knows.
        Assert.Equal("power-cancelled refused/Stopped/16", Answer(CommandReasons.PowerCancelled))
        Assert.Equal("something-new failed/Failed/1", Answer("something-new"))
    End Sub

    Private Shared Function Answer(reason As String) As String
        Dim back As AppCommandResponse = Nothing
        Assert.True(AppCommandsProtocol.TryReadResponse(AppCommandsProtocol.WriteResponseLine(AppCommandsProtocol.ReasonResponse(Id, reason, "m")), back))
        Assert.Equal(reason, back.Reason)
        Return reason & " " & back.Status & "/" & back.Verdict & "/" & back.ExitCode.ToString(Globalization.CultureInfo.InvariantCulture)
    End Function

    <Fact>
    Public Sub The_reader_takes_and_refuses_the_same_lines()
        Dim r As AppCommandRequest = Nothing
        Dim head As String = "{'schemaVersion':1,'command':'show','requestId':'" & Id & "'"
        ' Unknown members are ignored, an absent wait is done, a claimed origin is dropped, one line end is allowed.
        Assert.True(AppCommandsProtocol.TryReadRequest(J(head & ",'origin':'sibling','later':{'a':[1]}}") & vbCrLf, r))
        Assert.Equal("cli", r.Origin)
        Assert.Equal("done", r.Wait)
        Assert.Empty(r.Args)
        Assert.False(r.Legacy)
        For Each bad As String In {"", "null", "[]", "{", head & "}}", head & ",'args':'x'}", head & ",'args':[1]}", head & ",}",
                                   "{'schemaVersion':0,'command':'show','requestId':'x'}", "{'schemaVersion':1,'requestId':'x'}",
                                   "{'schemaVersion':1,'command':'show'}"}
            Assert.False(AppCommandsProtocol.TryReadRequest(J(bad), r), bad)
            Assert.Null(r)
        Next
        Dim value As AppJsonValue = Nothing
        Assert.True(AppJson.TryParse(New String("["c, 33) & New String("]"c, 33), value))
        Assert.False(AppJson.TryParse(New String("["c, 34) & New String("]"c, 34), value))
    End Sub

    Private Shared Function Decide(request As AppCommandRequest, manifest As AppCommandManifest,
                                   restrictedAllowed As Boolean, busy As Boolean, receiverElevated As Boolean) As AppDispatchDecision
        Dim dispatcher As New AppCommandDispatcher(manifest, AppCommandsProtocol.CreateDispatchOptions(restrictedAllowed, busy, receiverElevated))
        Dim caller As New AppCallerInfo(processId:=AppCommandsProtocol.GetCallerPid(request),
                                        isElevated:=AppCommandsProtocol.GetCallerElevated(request))
        Return dispatcher.Evaluate(AppCommandRequestContext.FromRequest(request, caller))
    End Function

    <Fact>
    Public Sub The_first_instance_refuses_in_the_same_order()
        Dim m As AppCommandManifest = Manifest()
        Dim r As New AppCommandRequest With {.SchemaVersion = 2, .Command = "nothing", .RequestId = Id}
        Assert.Equal("schema", Decide(r, m, False, True, True).Refusal.Reason)
        r.SchemaVersion = 1
        Assert.Equal("unknown-verb", Decide(r, m, False, True, True).Refusal.Reason)
        r.Command = "item open"
        Assert.Equal("bad-argument", Decide(r, m, False, True, True).Refusal.Reason)
        r.Args = New String() {"C:\a"}
        Assert.Equal("elevation", Decide(r, m, False, True, True).Refusal.Reason)
        r.Extra = AppCommandsProtocol.CreateRequestExtra(0, True)
        Assert.Equal("switch-off", Decide(r, m, False, True, True).Refusal.Reason)
        Assert.Equal("busy", Decide(r, m, True, True, True).Refusal.Reason)
        Dim taken As AppDispatchDecision = Decide(r, m, True, False, True)
        Assert.Null(taken.Refusal)
        Assert.Equal("item open", taken.Command.Name)
    End Sub

    <Fact>
    Public Sub The_manifest_text_is_the_same_byte_for_byte()
        Dim expected As String = J(String.Join(vbLf, {
            "{", "  'schemaVersion': 1,", "  'product': 'Sample',", "  'exe': 'sample.exe',", "  'cliVersion': '1.0',", "  'commands': [",
            "    {", "      'name': 'show',", "      'aliases': [",
            "        {", "          'spelling': '',", "          'legacy': true,", "          'answers': false", "        },",
            "        'display'", "      ],", "      'defaultFor': 'sample.exe',", "      'summary': 'Show',", "      'synopsis': 'show',",
            "      'args': [],", "      'returns': [],", "      'risk': 'safe',", "      'coldStart': 'start',", "      'wait': 'done',",
            "      'timeoutMs': 10000,", "      'interactive': false,", "      'idempotent': false,", "      'exitCodes': [],",
            "      'examples': [],", "      'since': '1.0'", "    },"})) & vbLf
        Dim text As String = Manifest().ToJson(AppManifestWriteOptions.Default)
        Assert.StartsWith(expected, text, StringComparison.Ordinal)
        Assert.EndsWith("  ]" & vbLf & "}" & vbLf, text, StringComparison.Ordinal)
        Assert.DoesNotContain(vbCr, text)
        Assert.Contains(J(String.Join(vbLf, {
            "        {", "          'name': 'target',", "          'kind': 'path',", "          'required': false,",
            "          'sensitive': true,", "          'description': 'Target'", "        },"})), text)
        Assert.Contains(J(String.Join(vbLf, {
            "          'name': 'count',", "          'kind': 'int',", "          'required': false,", "          'default': 1,",
            "          'description': 'Count'"})), text)
        Assert.Contains(J(String.Join(vbLf, {
            "      'oneOf': [", "        [", "          'target',", "          'target-file'", "        ]", "      ],", "      'returns': ["})), text)
        Assert.Contains(J(String.Join(vbLf, {
            "      'since': '1.0',", "      'remote': {", "        'confirm': 'grant',", "        'since': '1.0'", "      }"})), text)
        Assert.Contains(J(String.Join(vbLf, {
            "      'aliases': [],", "      'forward': 'never',", "      'audience': 'developer',", "      'summary': 'Build',"})), text)
    End Sub

    <Fact>
    Public Sub The_readable_list_is_the_same()
        Dim user As String = "Sample - sample.exe, command set 1.0" & vbLf & "  show" & vbLf & "      Show" & vbLf &
                             "  item open <target>" & vbLf & "      Open" & vbLf
        Assert.Equal(user, AppCommandsProtocol.ToReadableList(Manifest()))
        Assert.Equal(user & "  build --out <path>" & vbLf & "      Build" & vbLf, AppCommandsProtocol.ToReadableList(Manifest(), True))
    End Sub

    <Fact>
    Public Sub The_log_line_is_the_same()
        Dim r As New AppCommandRequest With {
            .Command = "item open",
            .RequestId = Id,
            .Legacy = True,
            .Args = New String() {"--text=secret", "--json", "--C:\x", "C:\a"},
            .Extra = AppCommandsProtocol.CreateRequestExtra(7, False)
        }
        Assert.Equal("App command: item open | origin=cli legacy | caller=7 | outcome=busy/busy | options=--text,--json,--? | values=2 redacted",
                     AppCommandsProtocol.DescribeForLog(r, AppCommandsProtocol.ReasonResponse(Id, "busy", "m")))
    End Sub
End Class
