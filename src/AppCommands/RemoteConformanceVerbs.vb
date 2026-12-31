#If REMOTE_CONFORMANCE_BUILD AndAlso Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports Sza.AppCommandsKit

' REMOTE-CONTROL 0.6 rule 17 and case R13 (ticket FMSWIN-0373 P7): the two test verbs of the conformance build.
'
'   conformance read      risk reads-user-data, remote.confirm grant, answers done with data {"sample":"conformance"} - a constant
'                         of the verb; it reads no file, name, clipboard or screen. The one returns[] key is sample, a string.
'   conformance confirm   risk safe, remote.confirm device, answers done with no data; it changes nothing.
'
' They exist so that rules 9 and 10 run through a real request in a program whose shipping command set has no verb of the class
' reads-user-data and none with confirm device. They prove the consent path and nothing about a verb they do not stand for.
'
' THIS WHOLE FILE IS COMPILED OUT OF EVERY SHIPPING BUILD. The compile constant on the first line is defined in no shipping .vbproj,
' build.ps1, workflow or installer script, and no setting, switch, file, command-line argument or environment variable turns the
' verbs on: a verb a person or a controller could enable is a reading verb made remotely available. A build for a conformance run
' passes the constant by hand on the command line, for example -p:DefineConstants="REMOTE_CONFORMANCE_BUILD" (neither the mainline
' viewer project nor the Share Manager project sets a DefineConstants of its own, so nothing is replaced).
' Held by the fact RemoteConformanceAbsenceTests (no project file or script defines the constant; neither document lists the verbs)
' and by scripts/Test-RemoteConformanceAbsent.ps1 (the release package holds neither verb).
'
' The command tables call AddTo under the same #If; the program's remote binding calls TryAnswer for a request that the judge
' admitted. Both are pure: no window, no registry, no file.

Namespace AppCommands

    Friend Module RemoteConformanceVerbs

        Friend Const ReadVerb As String = "conformance read"
        Friend Const ConfirmVerb As String = "conformance confirm"

        ''' <summary>The one value <c>conformance read</c> returns, under the key <c>sample</c>.</summary>
        Friend Const SampleValue As String = "conformance"

        Private Function Ex(code As Integer, meaning As String) As AppManifestExitCode
            Return New AppManifestExitCode With {.Code = code, .Meaning = meaning}
        End Function

        ''' <summary>Adds both verbs to a program's manifest. <paramref name="since"/> is the cliVersion that made them remote.</summary>
        Friend Sub AddTo(manifest As AppCommandManifest, since As String)
            Dim read As New AppManifestCommand With {
                .Name = ReadVerb, .Summary = "Answer with a constant sample; the test build's reading verb for the consent path.",
                .Synopsis = ReadVerb, .ColdStart = AppColdStart.Refuse, .TimeoutMs = 5000, .Risk = AppCommandRisk.ReadsUserData,
                .Idempotent = True, .Since = since, .Remote = AppManifestRemote.Grant(since)}
            read.Returns.Add(New AppManifestReturn With {.Name = "sample", .Kind = AppArgumentKind.String, .Description = "the constant " & SampleValue})
            read.ExitCodes.Add(Ex(0, "answered"))
            read.Examples.Add(New AppManifestExample With {.Shell = "cmd", .Line = "start /wait FastMediaSorter_LITE.exe " & ReadVerb, .Expect = "exit 0"})
            manifest.Commands.Add(read)

            Dim confirm As New AppManifestCommand With {
                .Name = ConfirmVerb, .Summary = "Change nothing and answer done; the test build's verb that always asks the person on the device.",
                .Synopsis = ConfirmVerb, .ColdStart = AppColdStart.Refuse, .TimeoutMs = 5000, .Risk = AppCommandRisk.Safe,
                .Idempotent = True, .Since = since, .Remote = AppManifestRemote.Device(since)}
            confirm.ExitCodes.Add(Ex(0, "answered"))
            confirm.Examples.Add(New AppManifestExample With {.Shell = "cmd", .Line = "start /wait FastMediaSorter_LITE.exe " & ConfirmVerb, .Expect = "exit 0"})
            manifest.Commands.Add(confirm)
        End Sub

        ''' <summary>The answer of <c>conformance read</c>: done, data <c>{"sample":"conformance"}</c>.</summary>
        Friend Function ReadAnswer() As RemoteControlAnswer
            Return RemoteControlAnswer.Done("{""sample"":""" & SampleValue & """}")
        End Function

        ''' <summary>The answer of <c>conformance confirm</c>: done, no data.</summary>
        Friend Function ConfirmAnswer() As RemoteControlAnswer
            Return RemoteControlAnswer.Done()
        End Function

        ''' <summary>The answer for one of the two verbs, or False for any other name (the binding then runs its own table).</summary>
        Friend Function TryAnswer(verb As String, ByRef answer As RemoteControlAnswer) As Boolean
            answer = Nothing
            If String.Equals(verb, ReadVerb, StringComparison.Ordinal) Then
                answer = ReadAnswer()
                Return True
            End If
            If String.Equals(verb, ConfirmVerb, StringComparison.Ordinal) Then
                answer = ConfirmAnswer()
                Return True
            End If
            Return False
        End Function

    End Module

End Namespace
#End If
