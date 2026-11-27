Option Strict On

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>One thing a guest account can be given or lose (ticket FMSWIN-0402, part 13-B2): an own resource or an own broadcast. The
''' <see cref="ToString"/> is the caption, so a list control that draws the item by its text shows the caption.</summary>
Friend NotInheritable Class ChoiceTarget

    Friend Sub New(id As String, caption As String, isBroadcast As Boolean)
        Me.Id = If(id, "")
        Me.Caption = If(caption, "")
        Me.IsBroadcast = isBroadcast
    End Sub

    ''' <summary>The resource id or the broadcast id.</summary>
    Friend ReadOnly Property Id As String

    ''' <summary>resource.Name / broadcast.Title.</summary>
    Friend ReadOnly Property Caption As String

    Friend ReadOnly Property IsBroadcast As Boolean

    Public Overrides Function ToString() As String
        Return Caption
    End Function

End Class

''' <summary>What the guest window offers and sends (DEVICE-EXCHANGE item DJ), moved out of <c>Exchange_Guest_Grant_Form</c>. A plain class:
''' no System.Windows.Forms and no System.Windows type. The agent owns all sealing; this class only picks the targets and turns the agent's
''' answer into the text the window shows.</summary>
Friend NotInheritable Class GuestGrantModel

    Private Sub New()
    End Sub

    ''' <summary>Only the local producing device offers its targets: its own resources (only while <paramref name="gateOpen"/>, the outward
    ''' access gate read by the caller) first, then its own broadcasts. A resource or a broadcast of another device is never listed.</summary>
    Friend Shared Function Targets(snapshot As ExchangeDirectorySnapshot, ownId As String, gateOpen As Boolean) As IReadOnlyList(Of ChoiceTarget)
        Dim list As New List(Of ChoiceTarget)()
        If snapshot Is Nothing Then Return list
        For Each resource As ExchangeResourceRecord In snapshot.Resources
            If gateOpen AndAlso resource.DeviceId = ownId Then list.Add(New ChoiceTarget(resource.ResourceId, resource.Name, False))
        Next
        For Each broadcast As ExchangeBroadcastRecord In snapshot.Broadcasts
            If broadcast.DeviceId = ownId Then list.Add(New ChoiceTarget(broadcast.BroadcastId, broadcast.Title, True))
        Next
        Return list
    End Function

    ''' <summary>Gives <paramref name="guest"/> the target, or takes it away (<paramref name="remove"/>), through the agent. Returns
    ''' «Запрос отправлен» when the agent accepted it, else the text of its pipe error. A cancelled call throws
    ''' <see cref="OperationCanceledException"/> as the agent does; the window ends its own wait.</summary>
    Friend Shared Async Function SendAsync(agent As ExchangeDeviceAgent, guest As String, target As ChoiceTarget, remove As Boolean,
                                           ct As CancellationToken) As Task(Of String)
        If agent Is Nothing OrElse target Is Nothing Then Return ConnectionDiagnosisLocalization.GetMessageText(ExchangeAgentPipe.ErrorMessage(ExchangeAgentPipe.ErrorNotConnected).Code)
        Dim code As String = Await agent.GrantGuestAsync(guest, target.Id, target.IsBroadcast, remove, ct).ConfigureAwait(True)
        Return If(code.Length = 0, Localization.T("Запрос отправлен"), ConnectionDiagnosisLocalization.GetMessageText(ExchangeAgentPipe.ErrorMessage(code).Code))
    End Function

End Class
