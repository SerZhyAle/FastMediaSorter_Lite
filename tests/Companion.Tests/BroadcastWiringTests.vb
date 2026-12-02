Option Strict On

Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Spec 159 section 3.2, as a source scan: every way into the broadcasts page asks the one predicate, and the two
''' surfaces that advertise it (the tray item, the main window's button) start absent. The window code is not
''' unit-testable without a desktop, so this holds the wiring the way the other source-scan guards in this project do:
''' a new entry that skips <see cref="BroadcastPage.ShouldOffer(WorkerStatus)"/> fails here, naming the file.
''' </summary>
Public Class BroadcastWiringTests

    Private Shared Function PageConstructions() As List(Of String)
        Return ExchangeTestSupport.CompanionSources().
            Where(Function(f) ExchangeTestSupport.CodeOnly(File.ReadAllText(f)).Contains("New Share_Broadcasts_Form")).
            Select(Function(f) Path.GetFileName(f)).
            OrderBy(Function(n) n, StringComparer.Ordinal).ToList()
    End Function

    <Fact>
    Public Sub Only_the_two_known_entries_open_the_page()
        Assert.Empty(PageConstructions())
        Dim tray As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("TrayContext.vb"))
        Assert.Contains("ShowShareMainKit(""broadcasts"")", tray)
    End Sub

    <Fact>
    Public Sub Every_entry_asks_the_predicate_before_it_opens_the_page()
        For Each name As String In PageConstructions()
            Dim code As String = ExchangeTestSupport.CodeOnly(File.ReadAllText(
                ExchangeTestSupport.CompanionSources().First(Function(f) Path.GetFileName(f) = name)))
            Dim ask As Integer = code.IndexOf("BroadcastPage.ShouldOffer", StringComparison.Ordinal)
            Dim open As Integer = code.IndexOf("New Share_Broadcasts_Form", StringComparison.Ordinal)
            Assert.True(ask >= 0 AndAlso ask < open,
                        name & " opens the broadcasts page without first asking BroadcastPage.ShouldOffer (spec 159 section 3.2)")
        Next

        Dim trayCode As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("TrayContext.vb"))
        Dim showSub As Integer = trayCode.IndexOf("Sub ShowBroadcastsWindow(", StringComparison.Ordinal)
        Assert.True(showSub >= 0, "ShowBroadcastsWindow not found in TrayContext.vb")
        Dim askInSub As Integer = trayCode.IndexOf("BroadcastPage.ShouldOffer", showSub, StringComparison.Ordinal)
        Dim kitOpen As Integer = trayCode.IndexOf("ShowShareMainKit(""broadcasts"")", showSub, StringComparison.Ordinal)
        Assert.True(askInSub >= 0 AndAlso askInSub < kitOpen,
                    "TrayContext.ShowBroadcastsWindow must ask BroadcastPage.ShouldOffer before opening ShowShareMainKit(""broadcasts"")")
    End Sub

    ''' <summary>The tray item is created hidden, so no menu build can show it before the worker has vouched for it.</summary>
    <Fact>
    Public Sub The_tray_item_starts_absent_and_is_decided_on_opening()
        Dim code As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("TrayContext.vb"))
        Assert.Matches(New Regex("miBroadcasts As New ToolStripMenuItem\([^\r\n]*\)\s*With\s*\{[^}]*\.Visible\s*=\s*False[^}]*\}"), code)
        Assert.Contains("AddHandler menu.Opening, AddressOf OnTrayMenuOpening", code)
        Assert.Contains("Row(menu, ""trayBroadcasts"").Visible = snapshot.BroadcastsOffered", code)
        Dim snapshotInputs As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("Core\ManagerSnapshotInputs.vb"))
        Assert.Contains("BroadcastPage.ShouldOffer", snapshotInputs)
    End Sub

End Class
