Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>Facts of ServerAdminContext (FMSWIN-0393 15-B). Reads <c>CompanionGlobals.App_name</c> through
''' <see cref="ServerAdminContext.Shared"/>, so it stays serialized in <see cref="ScheduledCollection"/> away from
''' <c>ScratchHive</c> / <c>SettingsAppNameOverride</c> mutations (FMSWIN-1021).</summary>
<Collection(ScheduledCollection.Name)>
Public NotInheritable Class ServerAdminContextTests

    <Fact>
    Public Sub Row_maps_every_RowGate_to_kit_Availability()
        Dim brokenSnap As New ExchangeSnapshot With {.Report = New ExchangeProcess.InspectReport With {.Answered = False}}
        Dim brokenCtx As New ServerAdminContext(New ExchangeSettings(), brokenSnap, persistSettings:=False)
        Dim runAvail As Availability = brokenCtx.Row("exchange.run")
        Assert.Equal(PartState.Restricted, runAvail.State)
        Assert.NotEmpty(runAvail.Reason)

        Dim notCfgSnap As New ExchangeSnapshot With {
            .Report = New ExchangeProcess.InspectReport With {.Answered = True, .Accounts = 0, .CertPresent = False}
        }
        Dim notCfgCtx As New ServerAdminContext(New ExchangeSettings(), notCfgSnap, persistSettings:=False)
        Assert.Equal(PartState.Absent, notCfgCtx.Row("exchange.server.connstring").State)
        Assert.False(notCfgCtx.IsShown("exchange.server.connstring"))
        Assert.Equal(PartState.Ready, notCfgCtx.Row("exchange.server.setup").State)
        Assert.True(notCfgCtx.IsShown("exchange.server.setup"))
    End Sub

    <Fact>
    Public Async Function A_failed_result_goes_when_the_server_state_changes_and_stays_while_it_holds() As Task
        Dim report As New ExchangeProcess.InspectReport With {.Answered = True, .Accounts = 1}
        Dim running As New ExchangeSnapshot With {
            .Report = report, .ServiceExists = True, .ServiceState = ServiceControl.ServiceState.Running}
        Dim stopped As New ExchangeSnapshot With {
            .Report = report, .ServiceExists = True, .ServiceState = ServiceControl.ServiceState.Stopped}
        Dim current As ExchangeSnapshot = running
        Dim ctx As New ServerAdminContext(New ExchangeSettings(), running,
                                          readSnapshot:=Function(ct As CancellationToken) Task.FromResult(current),
                                          persistSettings:=False)

        ctx.SetResult("exchange", New ServerActionResult("refused", False))
        Await ctx.RefreshAsync(CancellationToken.None)
        Assert.Equal("refused", ctx.LastResult("exchange").Text)

        current = stopped
        Await ctx.RefreshAsync(CancellationToken.None)
        Assert.Equal("", ctx.LastResult("exchange").Text)

        ctx.SetResult("exchange", New ServerActionResult("done", True))
        current = running
        Await ctx.RefreshAsync(CancellationToken.None)
        Assert.Equal("done", ctx.LastResult("exchange").Text)
    End Function

    <Fact>
    Public Sub Shared_returns_the_same_instance_on_repeated_reads()
        Dim first As ServerAdminContext = ServerAdminContext.Shared
        Dim second As ServerAdminContext = ServerAdminContext.Shared
        Assert.Same(first, second)
    End Sub

    <Fact>
    Public Sub ServerAdminContext_calls_ExchangeSnapshot_Read_only_inside_RefreshAsync()
        Dim src As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("Ui\ServerAdminContext.vb"))
        Dim allHits As Integer = Regex.Matches(src, "ExchangeSnapshot\.Read\(").Count
        Dim refreshBody As String = ExchangeTestSupport.MethodBody(src, "Friend Async Function RefreshAsync(")
        Dim refreshHits As Integer = Regex.Matches(refreshBody, "ExchangeSnapshot\.Read\(").Count
        Assert.Equal(1, allHits)
        Assert.Equal(1, refreshHits)
        Assert.Contains("ExchangeSnapshot.ReadCheap()", ExchangeTestSupport.MethodBody(src, "Private Shared Function CreateLive()"))
    End Sub

    ''' <summary>
    ''' Structural guard (FMSWIN-1021, extended by FMSWIN-1029): every test class of this project whose source touches one of the
    ''' process-global states - the settings-hive override, the shared server-admin context or the UI language
    ''' (<c>Localization.CurrentCode</c>) - must belong to a non-parallel xUnit collection, so parallel class execution cannot
    ''' read each other's value halfway through.
    ''' </summary>
    <Fact>
    Public Sub Companion_tests_touching_settings_hive_override_shared_context_or_ui_language_disable_parallelization()
        Dim testDir As String = Path.Combine(ExchangeTestSupport.RepoRoot(), "tests", "Companion.Tests")
        Dim files As IEnumerable(Of String) = Directory.GetFiles(testDir, "*Tests.vb", SearchOption.TopDirectoryOnly)
        Dim unserialized As New List(Of String)()

        For Each filePath As String In files
            Dim code As String = ExchangeTestSupport.CodeOnly(File.ReadAllText(filePath))
            Dim touchesGlobalState As Boolean = Regex.IsMatch(code, "\b(ScratchHive|SettingsAppNameOverride)\b") OrElse
                                                Regex.IsMatch(code, "\bServerAdminContext\.Shared\b") OrElse
                                                Regex.IsMatch(code, "\bLocalization\.CurrentCode\b")
            If Not touchesGlobalState Then Continue For

            Dim hasNonParallelCollection As Boolean =
                Regex.IsMatch(code, "<Collection\((ScheduledCollection\.Name|UiLanguageCollection\.Name|""Theme service state"")")
            If Not hasNonParallelCollection Then
                unserialized.Add(Path.GetFileName(filePath))
            End If
        Next

        Assert.True(unserialized.Count = 0,
                    "Tests touching ScratchHive, SettingsAppNameOverride, ServerAdminContext.Shared or Localization.CurrentCode must belong to a non-parallel collection: " &
                    String.Join(", ", unserialized))
    End Sub

End Class
