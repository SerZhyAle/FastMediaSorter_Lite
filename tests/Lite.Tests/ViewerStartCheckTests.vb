#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Runtime.ExceptionServices
Imports System.Text.Json
Imports System.Threading
Imports System.Windows.Forms
Imports Xunit

''' <summary>
''' Regression tests for FMSWIN-1542: ViewerStartCheck exception mode must be applied before
''' MyBase.OnInitialize creates WindowsFormsSynchronizationContext, initialization must be
''' idempotent, and VB single-instance interception must be bypassed during start-check runs.
''' </summary>
Public Class ViewerStartCheckTests

    Private Shared Sub OnStaThread(test As Action)
        Dim failure As Exception = Nothing
        Dim thread As New Thread(
            Sub()
                Try
                    test()
                Catch ex As Exception
                    failure = ex
                End Try
            End Sub)
        thread.SetApartmentState(ApartmentState.STA)
        thread.IsBackground = True
        thread.Start()
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "ViewerStartCheck test did not finish.")
        If failure IsNot Nothing Then ExceptionDispatchInfo.Capture(failure).Throw()
    End Sub

    Private Shared Function FindRepoRoot() As String
        Dim dir As DirectoryInfo = New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            If File.Exists(Path.Combine(dir.FullName, "FastMediaSorter.sln")) Then
                Return dir.FullName
            End If
            dir = dir.Parent
        End While
        Throw New DirectoryNotFoundException("Could not locate repository root from " & AppContext.BaseDirectory)
    End Function

    <Fact>
    Public Sub Initialize_is_idempotent_and_clears_env_vars_on_first_read()
        Dim prevFlag As String = Environment.GetEnvironmentVariable(ViewerStartCheck.EnableEnvVar)
        Dim prevOut As String = Environment.GetEnvironmentVariable(ViewerStartCheck.OutputEnvVar)
        Dim expectedOut As String = Path.Combine(Path.GetTempPath(), "fms-start-check-unit-" & Guid.NewGuid().ToString("N") & ".json")
        Try
            ViewerStartCheck.ResetForTesting()
            Environment.SetEnvironmentVariable(ViewerStartCheck.EnableEnvVar, "1")
            Environment.SetEnvironmentVariable(ViewerStartCheck.OutputEnvVar, expectedOut)

            ViewerStartCheck.Initialize()
            Assert.True(ViewerStartCheck.IsActive)
            Assert.Equal(expectedOut, ViewerStartCheck.OutputPath)
            Assert.Null(Environment.GetEnvironmentVariable(ViewerStartCheck.EnableEnvVar))
            Assert.Null(Environment.GetEnvironmentVariable(ViewerStartCheck.OutputEnvVar))

            ' Second call must preserve state even though environment variables are already cleared.
            ViewerStartCheck.Initialize()
            Assert.True(ViewerStartCheck.IsActive)
            Assert.Equal(expectedOut, ViewerStartCheck.OutputPath)
        Finally
            ViewerStartCheck.ResetForTesting()
            Environment.SetEnvironmentVariable(ViewerStartCheck.EnableEnvVar, prevFlag)
            Environment.SetEnvironmentVariable(ViewerStartCheck.OutputEnvVar, prevOut)
        End Try
    End Sub

    <Fact>
    Public Sub WriteResult_writes_error_json_once_and_ignores_second_write()
        Dim prevFlag As String = Environment.GetEnvironmentVariable(ViewerStartCheck.EnableEnvVar)
        Dim prevOut As String = Environment.GetEnvironmentVariable(ViewerStartCheck.OutputEnvVar)
        Dim outPath As String = Path.Combine(Path.GetTempPath(), "fms-start-check-write-" & Guid.NewGuid().ToString("N") & ".json")
        Try
            ViewerStartCheck.ResetForTesting()
            Environment.SetEnvironmentVariable(ViewerStartCheck.EnableEnvVar, "1")
            Environment.SetEnvironmentVariable(ViewerStartCheck.OutputEnvVar, outPath)
            ViewerStartCheck.Initialize()

            Dim detail As String = ViewerStartCheck.FormatFaultDetail(New InvalidOperationException("deliberate fault"), "fallback")
            ViewerStartCheck.WriteResult("error", "26.12.29.1406", 0, False, detail)
            Dim firstJson As String = File.ReadAllText(outPath)

            Using doc As JsonDocument = JsonDocument.Parse(firstJson)
                Dim root As JsonElement = doc.RootElement
                Assert.Equal("error", root.GetProperty("status").GetString())
                Assert.False(root.GetProperty("shown").GetBoolean())
                Assert.Equal(0, root.GetProperty("emptyStateActionCount").GetInt32())
                Assert.Equal("InvalidOperationException: deliberate fault", root.GetProperty("detail").GetString())
            End Using

            ViewerStartCheck.WriteResult("ok", "26.12.29.1406", 2, True, String.Empty)
            Assert.Equal(firstJson, File.ReadAllText(outPath))
        Finally
            ViewerStartCheck.ResetForTesting()
            Environment.SetEnvironmentVariable(ViewerStartCheck.EnableEnvVar, prevFlag)
            Environment.SetEnvironmentVariable(ViewerStartCheck.OutputEnvVar, prevOut)
            If File.Exists(outPath) Then
                Try
                    File.Delete(outPath)
                Catch
                End Try
            End If
        End Try
    End Sub

    <Fact>
    Public Sub ApplyUnhandledExceptionMode_succeeds_before_first_control_and_guards_after_control_exists()
        Try
            ' Thread A: no control created yet on this thread.
            OnStaThread(
                Sub()
                    ViewerStartCheck.ResetForTesting()
                    Assert.True(ViewerStartCheck.ApplyUnhandledExceptionMode())
                    Assert.True(ViewerStartCheck.ApplyUnhandledExceptionMode())
                End Sub)

            ' Thread B: WindowsFormsSynchronizationContext creates a hidden MarshalingControl handle first.
            OnStaThread(
                Sub()
                    Dim previousContext As SynchronizationContext = SynchronizationContext.Current
                    Dim wfContext As New WindowsFormsSynchronizationContext()
                    Try
                        SynchronizationContext.SetSynchronizationContext(wfContext)
                        ViewerStartCheck.ResetForTesting()
                        Assert.False(ViewerStartCheck.ApplyUnhandledExceptionMode())
                    Finally
                        SynchronizationContext.SetSynchronizationContext(previousContext)
                        wfContext.Dispose()
                    End Try
                End Sub)
        Finally
            ViewerStartCheck.ResetForTesting()
        End Try
    End Sub

    <Fact>
    Public Sub ApplicationModel_and_ApplicationEvents_wire_start_check_before_first_control()
        Dim repoRoot As String = FindRepoRoot()
        Dim model As String = File.ReadAllText(Path.Combine(repoRoot, "src", "ApplicationModel.vb"))
        Dim events As String = File.ReadAllText(Path.Combine(repoRoot, "src", "Application_Events.vb"))

        Dim ctorInitIdx As Integer = model.IndexOf("ViewerStartCheck.Initialize()", StringComparison.Ordinal)
        Dim shouldUseIdx As Integer = model.IndexOf("SingleInstanceProtocol.ShouldUseVbSingleInstance(", StringComparison.Ordinal)
        Assert.True(ctorInitIdx >= 0, "MyApplication.New must initialize ViewerStartCheck.")
        Assert.True(shouldUseIdx > ctorInitIdx, "ViewerStartCheck.Initialize() must precede ShouldUseVbSingleInstance.")
        Assert.Contains("OrElse ViewerStartCheck.IsActive", model.Substring(ctorInitIdx, shouldUseIdx - ctorInitIdx))

        Dim onInitStart As Integer = model.IndexOf("Protected Overrides Function OnInitialize(", StringComparison.Ordinal)
        Assert.True(onInitStart >= 0, "OnInitialize override not found in ApplicationModel.vb.")
        Dim onInitEnd As Integer = model.IndexOf("End Function", onInitStart, StringComparison.Ordinal)
        Assert.True(onInitEnd > onInitStart, "OnInitialize closing End Function not found.")
        Dim onInitBody As String = model.Substring(onInitStart, onInitEnd - onInitStart)
        Dim applyIdx As Integer = onInitBody.IndexOf("ViewerStartCheck.ApplyUnhandledExceptionMode()", StringComparison.Ordinal)
        Dim baseInitIdx As Integer = onInitBody.IndexOf("MyBase.OnInitialize(", StringComparison.Ordinal)
        Assert.True(applyIdx >= 0, "OnInitialize must call ViewerStartCheck.ApplyUnhandledExceptionMode().")
        Assert.True(baseInitIdx > applyIdx, "ApplyUnhandledExceptionMode() must run strictly before MyBase.OnInitialize().")

        Dim onUnhandledStart As Integer = model.IndexOf("Protected Overrides Function OnUnhandledException(", StringComparison.Ordinal)
        Assert.True(onUnhandledStart >= 0, "OnUnhandledException override not found in ApplicationModel.vb.")
        Dim onUnhandledEnd As Integer = model.IndexOf("End Function", onUnhandledStart, StringComparison.Ordinal)
        Assert.True(onUnhandledEnd > onUnhandledStart, "OnUnhandledException closing End Function not found.")
        Dim onUnhandledBody As String = model.Substring(onUnhandledStart, onUnhandledEnd - onUnhandledStart)
        Assert.Contains("ViewerStartCheck.IsActive", onUnhandledBody)
        Assert.Contains("ViewerStartCheck.WriteResult(""error""", onUnhandledBody)

        Dim startupStart As Integer = events.IndexOf("Private Sub MyApplication_Startup(", StringComparison.Ordinal)
        Assert.True(startupStart >= 0, "MyApplication_Startup not found in Application_Events.vb.")
        Dim startupEnd As Integer = events.IndexOf("End Sub", startupStart, StringComparison.Ordinal)
        Assert.True(startupEnd > startupStart, "MyApplication_Startup closing End Sub not found.")
        Dim startupBody As String = events.Substring(startupStart, startupEnd - startupStart)
        Assert.Contains("ViewerStartCheck.ApplyUnhandledExceptionMode()", startupBody)
        Assert.DoesNotContain("SetUnhandledExceptionMode(", startupBody)
    End Sub

End Class
#End If
