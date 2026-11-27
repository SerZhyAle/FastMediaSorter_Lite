#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports Xunit

''' <summary>
''' The recipients table without a grid (FMSWIN-0393 specs/20 slice 20-A2): the 11 rows, the one stored spelling of a slot path,
''' the save, the count of filled slots and the destination menu of the command «Ресурсы». <c>Hardkeys_to_move_mediafile</c> is a
''' process-wide array, so the facts share one collection and restore it.
''' </summary>
<Collection("RecipientSlotsState")>
Public Class RecipientSlotsTests
    Implements IDisposable

    Private ReadOnly _saved As String()

    Public Sub New()
        _saved = CType(Hardkeys_to_move_mediafile.Clone(), String())
        Array.Clear(Hardkeys_to_move_mediafile, 0, Hardkeys_to_move_mediafile.Length)
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Array.Copy(_saved, Hardkeys_to_move_mediafile, _saved.Length)
    End Sub

    Private Shared Function Labels(slot As Integer) As String
        Return If(slot = 10, "0", slot.ToString())
    End Function

    Private Shared Function ThrowingCatalog() As IReadOnlyList(Of ResourceDescriptor)
        Throw New InvalidOperationException("boom")
    End Function

    Private Shared Function Resource(name As String, root As String) As ResourceDescriptor
        Return New ResourceDescriptor With {.Id = name, .DisplayName = name, .Kind = ResourceKind.Sftp, .Host = "host", .Port = 22, .UserName = "u", .RootPath = root}
    End Function

    <Fact>
    Public Sub Rows_are_eleven_in_the_order_DEL_1_to_9_then_0()
        Dim rows As RecipientSlotRow() = RecipientSlotStore.Rows(AddressOf Labels, Function() "DEL", Function(path) Nothing)
        Assert.Equal(11, rows.Length)
        Assert.Equal(New Integer() {0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10}, rows.Select(Function(r) r.Slot).ToArray())
        Assert.Equal(New String() {"DEL", "1", "2", "3", "4", "5", "6", "7", "8", "9", "0"}, rows.Select(Function(r) r.KeyLabel).ToArray())
        Assert.Equal(Localization.T("Удаление файла"), rows(0).Folder)
        Assert.Null(rows(0).Verdict)
    End Sub

    <Fact>
    Public Sub A_slot_rebound_to_Q_shows_Q()
        Dim rows As RecipientSlotRow() = RecipientSlotStore.Rows(Function(slot) If(slot = 3, "Q", "-"), Function() "DEL", Nothing)
        Assert.Equal("Q", rows(3).KeyLabel)
        Assert.Equal("-", rows(4).KeyLabel)
    End Sub

    <Fact>
    Public Sub Rows_carry_the_stored_folder_and_its_cached_verdict_only()
        Hardkeys_to_move_mediafile(2) = "D:\Sorted"
        Dim asked As New List(Of String)
        Dim verdict As SlotVerdict = SlotVerdict.ForState(SlotState.Ready, DateTime.UtcNow)
        Dim rows As RecipientSlotRow() = RecipientSlotStore.Rows(AddressOf Labels, Function() "DEL",
            Function(path)
                asked.Add(path)
                Return If(path = "D:\Sorted", verdict, Nothing)
            End Function)
        Assert.Equal("D:\Sorted", rows(2).Folder)
        Assert.Same(verdict, rows(2).Verdict)
        Assert.Null(rows(1).Verdict)
        Assert.Equal("", rows(1).Folder)
        Assert.Equal(10, asked.Count)
        Assert.Equal("2", rows(2).Key)
    End Sub

    <Fact>
    Public Sub Normalize_of_empty_stays_empty()
        Assert.Equal("", RecipientSlotStore.Normalize(""))
        Assert.Equal("", RecipientSlotStore.Normalize(Nothing))
        Assert.Equal(SlotHealthPolicy.NormalizeSlotPath("  D:\Sorted  "), RecipientSlotStore.Normalize("  D:\Sorted  "))
    End Sub

    <Fact>
    Public Sub FilledCount_after_two_stores_is_two()
        Dim saves As Integer = 0
        Assert.Equal(0, RecipientSlotStore.FilledCount())
        RecipientSlotStore.Store(1, "D:\One", Sub() saves += 1)
        RecipientSlotStore.Store(10, "D:\Zero", Sub() saves += 1)
        Assert.Equal(2, RecipientSlotStore.FilledCount())
        Assert.Equal(2, saves)
        Assert.Equal(RecipientSlotStore.Normalize("D:\One"), Hardkeys_to_move_mediafile(1))
        Assert.Equal(RecipientSlotStore.Normalize("D:\Zero"), Hardkeys_to_move_mediafile(10))
        RecipientSlotStore.Store(1, "", Nothing)
        Assert.Equal(1, RecipientSlotStore.FilledCount())
    End Sub

    <Fact>
    Public Sub Store_writes_before_it_saves_and_ignores_slots_outside_one_to_ten()
        Dim seen As String = Nothing
        RecipientSlotStore.Store(4, "D:\Four", Sub() seen = Hardkeys_to_move_mediafile(4))
        Assert.Equal(RecipientSlotStore.Normalize("D:\Four"), seen)
        Dim saved As Boolean = False
        RecipientSlotStore.Store(0, "D:\Nope", Sub() saved = True)
        RecipientSlotStore.Store(11, "D:\Nope", Sub() saved = True)
        Assert.False(saved)
        Assert.Null(Hardkeys_to_move_mediafile(0))
        Assert.Equal(1, RecipientSlotStore.FilledCount())
    End Sub

    <Fact>
    Public Sub Items_are_sorted_ignoring_case_with_caption_tooltip_and_locator()
        Dim catalog As Func(Of IReadOnlyList(Of ResourceDescriptor)) =
            Function() New List(Of ResourceDescriptor) From {Resource("beta", "/b"), Resource("Alpha", "/a"), Resource("gamma", "/c")}
        Dim items = RecipientDestinationMenu.Items(catalog)
        Assert.Equal(3, items.Length)
        Assert.Equal(New String() {Localization.TF("Ресурс: {0}", "Alpha"), Localization.TF("Ресурс: {0}", "beta"), Localization.TF("Ресурс: {0}", "gamma")},
                     items.Select(Function(i) i.Caption).ToArray())
        Assert.Equal(Localization.TF("Ресурс: {0}", "Alpha"), items(0).Caption)
        Assert.Equal(ResourceMessages.DisplayAddress(Resource("Alpha", "/a")), items(0).Tooltip)
        Assert.Equal(ResourceLocator.Build(Resource("Alpha", "/a"), "/a"), items(0).Path)
        Assert.StartsWith("sftp://", items(0).Path)
    End Sub

    <Fact>
    Public Sub Items_of_a_throwing_catalogue_are_empty_and_log_one_line()
        Dim lines As New List(Of String)
        Dim items = RecipientDestinationMenu.Items(AddressOf ThrowingCatalog, Sub(l) lines.Add(l))
        Assert.Empty(items)
        Assert.Single(lines)
        Assert.Contains("InvalidOperationException", lines(0))
        Assert.DoesNotContain("boom", lines(0))
    End Sub

    <Fact>
    Public Sub Items_of_an_empty_or_missing_catalogue_are_empty()
        Assert.Empty(RecipientDestinationMenu.Items(Function() New List(Of ResourceDescriptor)()))
        Assert.Empty(RecipientDestinationMenu.Items(Nothing))
    End Sub

End Class
#End If
