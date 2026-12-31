#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System
Imports System.Collections.Generic
Imports Sza.AppCommandsKit

Namespace AppCommands

''' <summary>The answers of <c>antivirus status</c>, <c>antivirus add --yes</c> and <c>antivirus remove</c>
''' (APP-COMMANDS section 22, FMSWIN-1469), shared with the Share Manager. The work runs in the process that received the
''' command and never raises an elevation prompt: a change from a caller that is not elevated is refused
''' <c>needs-person</c>.</summary>
Friend Module AntivirusCommands

    Friend Const StatusVerb As String = "antivirus status"
    Friend Const AddVerb As String = "antivirus add"
    Friend Const RemoveVerb As String = "antivirus remove"

    Friend Const StateExcluded As String = "excluded"
    Friend Const StatePartial As String = "partial"
    Friend Const StateNotExcluded As String = "not-excluded"
    Friend Const StateUnknown As String = "unknown"

    ''' <summary>The answer of one of the three verbs; <paramref name="yes"/> is read by <c>add</c> only.</summary>
    Friend Function RunKit(verb As String, yes As Boolean, requestId As String, installFolder As String,
                           isElevated As Boolean) As AppCommandResponse
        Select Case verb
            Case StatusVerb
                Return Answer(verb, requestId, AntivirusExclusion.Status(installFolder, isElevated))
            Case AddVerb
                If Not yes Then
                    Return AppCommandsProtocol.ReasonResponse(
                        requestId, AppCommandReason.BadArgument,
                        AppCommandsText.ForRefusal(
                            AppCommandRefusal.ForHost(AppCommandReason.BadArgument, AppCommandsProtocol.DetailMissingArgument, "--yes", Nothing, AppExitCode.Usage)))
                End If
                If Not isElevated Then Return NeedsPerson(requestId)
                Return Answer(verb, requestId, AntivirusExclusion.Add(installFolder, isElevated))
            Case RemoveVerb
                If Not isElevated Then Return NeedsPerson(requestId)
                Return Answer(verb, requestId, AntivirusExclusion.Remove(installFolder, isElevated))
            Case Else
                Throw New ArgumentException("Not an antivirus verb.", NameOf(verb))
        End Select
    End Function

    Private Function NeedsPerson(requestId As String) As AppCommandResponse
        Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.NeedsPerson,
                                                  AppCommandsText.ForReason(AppCommandReason.NeedsPerson))
    End Function

    Private Function Answer(verb As String, requestId As String, result As AntivirusExclusionResult) As AppCommandResponse
        Select Case result.Outcome
            Case AntivirusExclusionOutcome.Done
                Return AppCommandsProtocol.DoneResponse(requestId, DoneMessage(verb, result.State), Data(result))
            Case AntivirusExclusionOutcome.NotActive
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.TargetMissing,
                    Localization.T("Защитник Windows сейчас не является действующим антивирусом."))
            Case AntivirusExclusionOutcome.NotConfirmed
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error],
                    Localization.T("Защитник Windows не подтвердил изменение. Проверьте защиту от подделки и политику компьютера."),
                    Data(result))
            Case Else
                Return AppCommandsProtocol.ReasonResponse(requestId, AppCommandReason.[Error],
                                                          AppCommandsText.ForReason(AppCommandReason.[Error]))
        End Select
    End Function

    Private Function DoneMessage(verb As String, state As AntivirusExclusionState) As String
        If String.Equals(verb, RemoveVerb, StringComparison.Ordinal) Then
            Return Localization.T("Программа убрана из исключений антивируса.")
        End If
        Select Case state
            Case AntivirusExclusionState.Excluded
                Return Localization.T("Программа добавлена в исключения антивируса.")
            Case AntivirusExclusionState.Partial_
                Return Localization.T("В исключениях антивируса есть только часть файлов программы.")
            Case AntivirusExclusionState.NotExcluded
                Return Localization.T("Программы нет в исключениях антивируса.")
            Case Else
                Return Localization.T("Список исключений антивируса виден только администратору.")
        End Select
    End Function

    Friend Function StateToken(state As AntivirusExclusionState) As String
        Select Case state
            Case AntivirusExclusionState.Excluded : Return StateExcluded
            Case AntivirusExclusionState.Partial_ : Return StatePartial
            Case AntivirusExclusionState.NotExcluded : Return StateNotExcluded
            Case Else : Return StateUnknown
        End Select
    End Function

    Private Function Data(result As AntivirusExclusionResult) As AppJsonValue
        Dim o As AppJsonValue = AppCommandsProtocol.JsonObj()
        o.Add("state", AppJsonValue.Text(StateToken(result.State)))
        o.Add("paths", AppCommandsProtocol.JsonStrings(result.Targets.Paths))
        o.Add("processes", AppCommandsProtocol.JsonStrings(result.Targets.Processes))
        Return o
    End Function

End Module

End Namespace
#End If
