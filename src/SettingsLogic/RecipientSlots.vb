#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq

' FMSWIN-0393 specs/20 slice 20-A2: the logic of the recipients table that leaves Table_Form.vb (OfferResourceForSlot
' :547, the slot saves :537 and :593, the rows :340-361). Pure: no grid, no menu, no window. Table_Form.vb is compiled
' by net48 and is NOT edited (R20-22); the page `recipients` and the old window both call these members at 20-A6.

''' <summary>
''' One row of the recipients table: the delete row (slot 0) or one of the ten folders (slots 1..10; slot 10 is the
''' key "0" and is drawn last). A plain row class - no WinForms type (structure v-settings-a 3.2.1).
''' </summary>
Friend NotInheritable Class RecipientSlotRow

    Friend Sub New(slot As Integer, keyLabel As String, folder As String, verdict As SlotVerdict)
        Me.Slot = slot
        Me.KeyLabel = If(keyLabel, String.Empty)
        Me.Folder = If(folder, String.Empty)
        Me.Verdict = verdict
    End Sub

    ''' <summary>0 for the delete row, 1..10 for a folder (10 is the key "0").</summary>
    Friend ReadOnly Property Slot As Integer

    ''' <summary>The key the slot answers to right now (the live key map), or the delete key for slot 0.</summary>
    Friend ReadOnly Property KeyLabel As String

    ''' <summary>The stored path or locator; for slot 0 the words «Удаление файла».</summary>
    Friend ReadOnly Property Folder As String

    ''' <summary>The cached health answer for <see cref="Folder"/>, or Nothing while nothing is known (and for slot 0).
    ''' Read from the cache only, never probed on read.</summary>
    Friend ReadOnly Property Verdict As SlotVerdict

    ''' <summary>The stable key of the row across refreshes.</summary>
    Friend ReadOnly Property Key As String
        Get
            Return Slot.ToString(System.Globalization.CultureInfo.InvariantCulture)
        End Get
    End Property

End Class

''' <summary>The ten recipient slots: the rows, the one spelling of a stored path and the save.</summary>
Friend NotInheritable Class RecipientSlotStore

    Private Sub New()
    End Sub

    Friend Const FirstSlot As Integer = 1
    Friend Const LastSlot As Integer = 10

    ''' <summary>
    ''' The 11 rows in the order DEL, 1 .. 9, 0 (slot 10 last, labelled by <paramref name="keyLabel"/>(10)).
    ''' <paramref name="keyLabel"/> is <c>Main_Form.SlotKeyLabel</c>, <paramref name="deleteLabel"/> is
    ''' <c>Main_Form.DeleteKeyLabel</c> and <paramref name="verdictOf"/> is <c>Main_Form.CachedSlotVerdict</c>: the caller
    ''' passes them, because Main_Form is not part of this file's world.
    ''' </summary>
    Friend Shared Function Rows(keyLabel As Func(Of Integer, String),
                                deleteLabel As Func(Of String),
                                verdictOf As Func(Of String, SlotVerdict)) As RecipientSlotRow()
        Dim result As New List(Of RecipientSlotRow)(LastSlot + 1)
        result.Add(New RecipientSlotRow(0, If(deleteLabel Is Nothing, "DEL", deleteLabel.Invoke()), Localization.T("Удаление файла"), Nothing))
        For slot As Integer = FirstSlot To LastSlot
            Dim folder As String = If(Hardkeys_to_move_mediafile(slot), String.Empty)
            Dim label As String = If(keyLabel Is Nothing, If(slot = LastSlot, "0", slot.ToString(System.Globalization.CultureInfo.InvariantCulture)), keyLabel.Invoke(slot))
            Dim verdict As SlotVerdict = If(verdictOf Is Nothing, Nothing, verdictOf.Invoke(folder))
            result.Add(New RecipientSlotRow(slot, label, folder, verdict))
        Next
        Return result.ToArray()
    End Function

    ''' <summary>The one spelling of a slot path (<c>SlotHealthPolicy.NormalizeSlotPath</c>); an empty text stays "".</summary>
    Friend Shared Function Normalize(text As String) As String
        If String.IsNullOrEmpty(text) Then Return String.Empty
        Return SlotHealthPolicy.NormalizeSlotPath(text)
    End Function

    ''' <summary>
    ''' Writes <c>Hardkeys_to_move_mediafile(slot)</c> (in the one spelling, see <see cref="Normalize"/>, which is
    ''' idempotent) and then calls <paramref name="save"/> (<c>Main_Form.SaveSettingsNow</c>) - a deliberate
    ''' configuration goes straight to the registry. Slot 0 and anything outside 1..10 stores nothing.
    ''' </summary>
    Friend Shared Sub Store(slot As Integer, path As String, save As Action)
        If slot < FirstSlot OrElse slot > LastSlot Then Return
        Hardkeys_to_move_mediafile(slot) = Normalize(path)
        If save IsNot Nothing Then save.Invoke()
    End Sub

    ''' <summary>How many of the ten slots hold a folder (the <c>Summary</c> «Задано папок: {0} из 10»).</summary>
    Friend Shared Function FilledCount() As Integer
        Dim count As Integer = 0
        For slot As Integer = FirstSlot To LastSlot
            If Not String.IsNullOrWhiteSpace(Hardkeys_to_move_mediafile(slot)) Then count += 1
        Next
        Return count
    End Function

End Class

''' <summary>The menu of the command «Ресурсы»: the registered resources and the local server's shares as slot destinations.</summary>
Friend NotInheritable Class RecipientDestinationMenu

    Private Sub New()
    End Sub

    ''' <summary>
    ''' One item per resource of <paramref name="catalog"/> (<c>WorkerShares.Catalog()</c>), sorted by display name ignoring
    ''' case: caption «Ресурс: {0}», tooltip the display address, path the locator of the resource's root. A catalogue that
    ''' throws is logged (<paramref name="log"/>, default <c>AppFileLogger</c>) and gives an empty array, as
    ''' <c>Table_Form.OfferResourceForSlot</c> does.
    ''' </summary>
    Friend Shared Function Items(catalog As Func(Of IReadOnlyList(Of ResourceDescriptor)),
                                 Optional log As Action(Of String) = Nothing) As (Caption As String, Tooltip As String, Path As String)()
        Dim resources As IReadOnlyList(Of ResourceDescriptor)
        Try
            resources = If(catalog Is Nothing, Nothing, catalog.Invoke())
        Catch ex As Exception
            Dim line As String = "Settings: the resource list could not be read - " & ex.GetType().Name
            If log Is Nothing Then
                AppFileLogger.WriteLine(line)
            Else
                log.Invoke(line)
            End If
            Return Array.Empty(Of (Caption As String, Tooltip As String, Path As String))()
        End Try
        If resources Is Nothing OrElse resources.Count = 0 Then
            Return Array.Empty(Of (Caption As String, Tooltip As String, Path As String))()
        End If
        Return resources.Where(Function(r) r IsNot Nothing).
            OrderBy(Function(r) r.DisplayName, StringComparer.CurrentCultureIgnoreCase).
            Select(Function(r) (Caption:=Localization.TF("Ресурс: {0}", r.DisplayName),
                                Tooltip:=ResourceMessages.DisplayAddress(r),
                                Path:=ResourceLocator.Build(r, r.RootPath))).
            ToArray()
    End Function

End Class
#End If
