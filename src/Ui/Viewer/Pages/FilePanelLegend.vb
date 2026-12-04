#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Media
Imports Sza.UiKit.Model

''' <summary>What the legend knows about one slot key: 1..9, and 10 for the key 0.</summary>
Friend NotInheritable Class PanelSlot

    Friend Sub New(keyLabel As String, destination As String, caption As String, verdict As SlotVerdict)
        Me.KeyLabel = If(keyLabel, "")
        Me.Destination = If(destination, "")
        Me.Caption = If(caption, "")
        Me.Verdict = verdict
    End Sub

    Friend ReadOnly Property KeyLabel As String
    Friend ReadOnly Property Destination As String
    Friend ReadOnly Property Caption As String
    ''' <summary>Nothing while the slot has not been checked.</summary>
    Friend ReadOnly Property Verdict As SlotVerdict

End Class

''' <summary>Slice 23-L: the recipient legend - a chip for DEL and one per slot key, then the way to change them. An
''' empty slot is drawn empty, never hidden.</summary>
Friend NotInheritable Class FilePanelLegend

    Friend Const DeleteChipId As String = "slot.del"
    Friend Const HintChipId As String = "slot.hint"
    Friend Const EditChipId As String = "slot.edit"
    Friend Const SlotCount As Integer = 10
    Private Const IdPrefix As String = "slot."

    Private Sub New()
    End Sub

    Friend Shared Function Chips(ctx As ViewerPageContext) As KitChip()
        If ctx Is Nothing OrElse ctx.Panel Is Nothing Then Return Array.Empty(Of KitChip)()
        Dim panel As FilePanelController = ctx.Panel
        Dim slots As PanelSlot() = Enumerable.Range(1, SlotCount).Select(Function(slot) panel.SlotOf(slot)).ToArray()

        Dim strip As New List(Of KitChip) From {DeleteChip(panel)}
        If slots.All(Function(slot) slot.Destination.Length = 0) Then
            strip.Add(New KitChip(HintChipId, "", Localization.T("Получатели задаются в настройках")))
        Else
            For i As Integer = 0 To slots.Length - 1
                strip.Add(SlotChip(panel, i + 1, slots(i)))
            Next
        End If
        strip.Add(EditChip(panel))
        Return strip.ToArray()
    End Function

    Friend Shared Function ChipId(slot As Integer) As String
        Return IdPrefix & (slot Mod SlotCount).ToString(Globalization.CultureInfo.InvariantCulture)
    End Function

    ''' <summary>The slot (1..10) a chip stands for; 0 for DEL, the hint, the edit chip and anything else.</summary>
    Friend Shared Function SlotOfChip(chipId As String) As Integer
        If chipId Is Nothing OrElse chipId.Length <> IdPrefix.Length + 1 OrElse
           Not chipId.StartsWith(IdPrefix, StringComparison.Ordinal) Then Return 0
        Dim digit As Char = chipId(IdPrefix.Length)
        If digit < "0"c OrElse digit > "9"c Then Return 0
        Return If(digit = "0"c, SlotCount, AscW(digit) - AscW("0"c))
    End Function

    ''' <summary>The chip under a pointer, found from the element the event started on.</summary>
    Friend Shared Function ChipIdOf(source As DependencyObject) As String
        Dim node As DependencyObject = source
        While node IsNot Nothing
            If TypeOf node Is UIElement Then
                Dim id As String = AutomationProperties.GetAutomationId(node)
                If id IsNot Nothing AndAlso id.StartsWith(IdPrefix, StringComparison.Ordinal) Then Return id
            End If
            node = If(TypeOf node Is Visual, VisualTreeHelper.GetParent(node), LogicalTreeHelper.GetParent(node))
        End While
        Return Nothing
    End Function

    Private Shared Function DeleteChip(panel As FilePanelController) As KitChip
        Dim caption As String = Localization.T("Удалить")
        Return New KitChip(DeleteChipId, "DEL", caption) With {
            .ToolTip = caption,
            .Command = New KitCommand(DeleteChipId, caption, Function(context) panel.InvokeAsync("cmd.delete"))
        }
    End Function

    ''' <summary>A click is the slot's digit key, Shift with a click the shifted one: it copies.</summary>
    Private Shared Function SlotChip(panel As FilePanelController, slot As Integer, data As PanelSlot) As KitChip
        Dim id As String = ChipId(slot)
        Dim caption As String = CaptionOf(data)
        Dim marked As Boolean = data.Destination.Length > 0 AndAlso IsMarked(data.Verdict)
        Dim tip As String = data.Destination
        If marked AndAlso Not String.IsNullOrEmpty(data.Verdict.ReasonText) Then
            tip &= Environment.NewLine & data.Verdict.ReasonText
        End If
        Return New KitChip(id, data.KeyLabel, caption) With {
            .Tone = If(marked, Tone.Warning, Tone.Neutral),
            .ToolTip = tip,
            .Command = New KitCommand(id, If(caption.Length > 0, caption, data.KeyLabel),
                                      Function(context) panel.RunSlotAsync(panel.ActivePane, slot, panel.ShiftHeld.Invoke(), panel.Session))
        }
    End Function

    Private Shared Function EditChip(panel As FilePanelController) As KitChip
        Dim caption As String = Localization.T("Изменить получателей..")
        Return New KitChip(EditChipId, "", caption) With {
            .Command = New KitCommand(EditChipId, caption,
                                      Function(context)
                                          panel.EditRecipients()
                                          Return Task.CompletedTask
                                      End Function)
        }
    End Function

    ''' <summary>A folder shows its own name; a resource keeps the name the host gives it.</summary>
    Private Shared Function CaptionOf(data As PanelSlot) As String
        If data.Destination.Length = 0 Then Return ""
        If data.Caption.Length > 0 AndAlso Not String.Equals(data.Caption, data.Destination, StringComparison.Ordinal) Then Return data.Caption
        If ResourceLocator.IsLocator(data.Destination) Then Return data.Destination
        Dim trimmed As String = data.Destination.TrimEnd("\"c, "/"c)
        Dim leaf As String = Path.GetFileName(trimmed)
        Return If(String.IsNullOrEmpty(leaf), trimmed, leaf)
    End Function

    Private Shared Function IsMarked(verdict As SlotVerdict) As Boolean
        If verdict Is Nothing Then Return False
        Select Case verdict.State
            Case SlotState.NotConfigured, SlotState.Ready, SlotState.WillBeCreated
                Return False
            Case Else
                Return True
        End Select
    End Function

    ''' <summary>The slots a layout probe scene draws: every state at once, or none configured. Nothing for any other
    ''' scene, which reads the host.</summary>
    Friend Shared Function ProbeSlots(state As String) As PanelSlot()
        Dim empty As Boolean = String.Equals(state, "legend-empty", StringComparison.Ordinal)
        If Not empty AndAlso Not String.Equals(state, "legend-states", StringComparison.Ordinal) Then Return Nothing

        Dim samples As Tuple(Of String, SlotState)() = {
            Tuple.Create("D:\Sorted\Keep", SlotState.Ready),
            Tuple.Create("D:\Sorted\New", SlotState.WillBeCreated),
            Tuple.Create("E:\Archive\Old", SlotState.Missing),
            Tuple.Create("D:\Private\Locked", SlotState.Denied),
            Tuple.Create("\\nas\photo\2026", SlotState.Unreachable),
            Tuple.Create("D:\Sorted\Broken", SlotState.Invalid),
            Tuple.Create("", SlotState.NotConfigured),
            Tuple.Create("D:\Sorted\Print", SlotState.Ready),
            Tuple.Create("\\nas\backup\video", SlotState.Unreachable),
            Tuple.Create("D:\Sorted\Family holidays 2025 and 2026", SlotState.Ready)
        }
        Dim checked As New DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc)
        Dim slots(SlotCount - 1) As PanelSlot
        For i As Integer = 0 To SlotCount - 1
            Dim key As String = ((i + 1) Mod SlotCount).ToString(Globalization.CultureInfo.InvariantCulture)
            Dim destination As String = If(empty, "", samples(i).Item1)
            Dim verdict As SlotVerdict = SlotVerdict.ForState(If(empty, SlotState.NotConfigured, samples(i).Item2), checked)
            If Not empty AndAlso i = 8 Then verdict = verdict.WithReason(Localization.T("Папка назначения недоступна"))
            slots(i) = New PanelSlot(key, destination, destination, verdict)
        Next
        Return slots
    End Function

End Class
#End If
