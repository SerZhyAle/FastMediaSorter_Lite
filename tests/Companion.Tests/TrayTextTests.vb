Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Pure facts for slice 10-A3 (<see cref="TrayText"/>, <see cref="SharingFormat"/>): the tray tooltip fits the
''' 63 characters of a notification-area tooltip in each of the 13 languages and drops whole segments from the
''' end, never letters of a segment; only the head and the source name of a broadcast are ever shortened
''' (structure/sm-shell.md 7.4). Until slice 10-F adds the new segment keys, the shipped texts are composed.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class TrayTextTests
    Implements IDisposable

    Private Const LastConnectionIso As String = "2026-11-25T13:32:00Z"
    Private Const LongSource As String = "Экран 1 - очень длинное имя источника для проверки обрезки подписи в трее"
    Private Shared ReadOnly FixedNow As New DateTime(2026, 11, 26, 14, 2, 0)

    Private ReadOnly _savedCode As String

    Public Sub New()
        _savedCode = Localization.CurrentCode
        Localization.CurrentCode = "ru"
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        Localization.CurrentCode = _savedCode
    End Sub

    Private Shared Function Snapshot(sharing As Boolean, onAir As Boolean, Optional source As String = "",
                                     Optional connections As Long = 12) As ManagerSnapshot
        Dim inputs As New ManagerSnapshotInputs With {
            .SftpInstalled = True,
            .WorkerAvailable = True,
            .ServerFeaturesOn = True,
            .WorkerAnswered = True,
            .SftpRunning = sharing,
            .LiveOffered = True,
            .LiveRunning = onAir,
            .LiveSource = source,
            .Counters = New SharingCounters With {
                .Reachable = True,
                .Running = sharing,
                .HasStats = True,
                .TotalConnections = connections,
                .LastConnectionAt = LastConnectionIso}}
        Return ManagerSnapshotBuilder.Build(inputs, FixedNow)
    End Function

    ''' <summary>The longest run of whole segments, from the first, that fits the limit (the rule of 7.4).</summary>
    Private Shared Function LongestWholePrefix(segments As IList(Of String)) As String
        Dim best As String = segments(0)
        For taken As Integer = 2 To segments.Count
            Dim candidate As String = String.Concat(segments.Take(taken))
            If candidate.Length > TrayText.MaxLength Then Exit For
            best = candidate
        Next
        Return best
    End Function

    <Fact>
    Public Sub Idle_reads_the_Share_Manager_name_in_every_language()
        Assert.True(ProductNames.ShareManager.Length <= TrayText.MaxLength)
        For Each code As String In Localization.Codes
            Localization.CurrentCode = code
            Assert.Equal(ProductNames.ShareManager, TrayText.Tooltip(Snapshot(sharing:=False, onAir:=False)))
            Assert.Equal(ProductNames.ShareManager, TrayText.Tooltip(Nothing))
        Next
    End Sub

    <Fact>
    Public Sub Sharing_reads_the_head_the_connections_and_the_last_connection()
        Dim expected As String = "Общий доступ включён · подключений: 12 · посл.: " & SharingFormat.ShortTime(LastConnectionIso)
        Assert.Equal(expected, TrayText.Tooltip(Snapshot(sharing:=True, onAir:=False)))
    End Sub

    <Fact>
    Public Sub A_long_count_drops_the_last_connection_segment_whole()
        ' 76 characters in all: the last segment goes, no letter of the others does.
        Assert.Equal("Общий доступ включён · подключений: 9223372036854775807",
                     TrayText.Tooltip(Snapshot(sharing:=True, onAir:=False, connections:=Long.MaxValue)))
    End Sub

    <Fact>
    Public Sub Every_state_fits_63_characters_in_every_language_and_drops_whole_segments()
        For Each code As String In Localization.Codes
            Localization.CurrentCode = code
            For Each connections As Long In {12L, Long.MaxValue}
                Dim segments As String() = {
                    Localization.T("Общий доступ включён"),
                    Localization.TF(" · подключений: {0}", connections),
                    Localization.TF(" · посл.: {0}", SharingFormat.ShortTime(LastConnectionIso))}
                Dim text As String = TrayText.Tooltip(Snapshot(sharing:=True, onAir:=False, connections:=connections))
                Assert.True(text.Length <= TrayText.MaxLength, code & ": " & text)
                If segments(0).Length <= TrayText.MaxLength Then
                    Assert.Equal(LongestWholePrefix(segments), text)
                Else
                    Assert.EndsWith("..", text)
                End If
            Next

            Dim idle As String = TrayText.Tooltip(Snapshot(sharing:=False, onAir:=False))
            Assert.True(idle.Length <= TrayText.MaxLength, code & ": " & idle)
            Dim onAirText As String = TrayText.Tooltip(Snapshot(sharing:=True, onAir:=True, source:=LongSource))
            Assert.True(onAirText.Length <= TrayText.MaxLength, code & ": " & onAirText)
        Next
    End Sub

    <Fact>
    Public Sub OnAir_reads_the_shipped_item_text_and_trims_only_the_source_name()
        Assert.Equal("Идёт живая трансляция - Экран 1.",
                     TrayText.Tooltip(Snapshot(sharing:=True, onAir:=True, source:="Экран 1")))

        For Each code As String In Localization.Codes
            Localization.CurrentCode = code
            Dim pattern As String = Localization.T("Идёт живая трансляция - {0}.")
            Dim text As String = TrayText.Tooltip(Snapshot(sharing:=True, onAir:=True, source:=LongSource))
            Assert.True(text.Length <= TrayText.MaxLength, code & ": " & text)
            Dim slot As Integer = pattern.IndexOf("{0}", StringComparison.Ordinal)
            Assert.True(slot >= 0, code & ": the item text has no place for the source")
            Dim head As String = pattern.Substring(0, slot)
            Dim tail As String = pattern.Substring(slot + 3)
            Assert.StartsWith(head, text)
            Assert.EndsWith(tail, text)
            Dim name As String = text.Substring(head.Length, text.Length - head.Length - tail.Length)
            Assert.EndsWith("..", name)
            Assert.StartsWith(name.Substring(0, name.Length - 2), LongSource)
        Next
    End Sub

    <Fact>
    Public Sub Operation_words_alone_are_the_tooltip_while_a_clipboard_operation_runs()
        Dim sharingSnap As ManagerSnapshot = Snapshot(sharing:=True, onAir:=False)
        Assert.Equal("Отправка: 3 из 10", TrayText.Tooltip(sharingSnap, "Отправка: 3 из 10"))

        Dim cut As String = TrayText.Tooltip(sharingSnap, New String("ж"c, 100))
        Assert.Equal(TrayText.MaxLength, cut.Length)
        Assert.EndsWith("..", cut)

        ' No words: the composed text of the state returns.
        Assert.Equal(TrayText.Tooltip(sharingSnap), TrayText.Tooltip(sharingSnap, "   "))
    End Sub

    <Fact>
    Public Sub Compose_drops_whole_segments_from_the_end_and_only_shortens_the_head()
        Dim a40 As New String("a"c, 40)
        Dim b20 As New String("b"c, 20)
        Dim c10 As New String("c"c, 10)
        Assert.Equal(a40 & b20, TrayText.Compose({a40, b20, c10}))
        Assert.Equal(a40 & c10, TrayText.Compose({a40, c10}))
        Assert.Equal(New String("a"c, 61) & "..", TrayText.Compose({New String("a"c, 70), "b"}))
        Assert.Equal("", TrayText.Compose(Array.Empty(Of String)()))
        Assert.Equal("", TrayText.Compose(Nothing))
        Assert.Equal("x", TrayText.Compose({"", Nothing, "x"}))
    End Sub

    <Fact>
    Public Sub SharingFormat_reads_a_worker_timestamp_as_local_time_and_blank_otherwise()
        Dim local As DateTimeOffset = DateTimeOffset.Parse(LastConnectionIso, CultureInfo.InvariantCulture,
                                                           DateTimeStyles.AssumeUniversal).ToLocalTime()
        Assert.Equal(local.ToString("dd.MM.yyyy HH:mm"), SharingFormat.LocalTime(LastConnectionIso))
        Assert.Equal(local.ToString("dd.MM HH:mm"), SharingFormat.ShortTime(LastConnectionIso))
        For Each bad As String In {Nothing, "", "not a time"}
            Assert.Equal("", SharingFormat.LocalTime(bad))
            Assert.Equal("", SharingFormat.ShortTime(bad))
        Next
        ' The old form's two functions forward to the module until slice 10-J.
        Assert.Equal(SharingFormat.LocalTime(LastConnectionIso), Share_Status_Form.FormatTime(LastConnectionIso))
        Assert.Equal(SharingFormat.ShortTime(LastConnectionIso), Share_Status_Form.ShortTime(LastConnectionIso))
    End Sub

End Class
