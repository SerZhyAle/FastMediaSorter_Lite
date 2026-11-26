Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' The diagnostics window of the Share Manager overview (ticket FMSWIN-0379): a fixed set of lines - one per kind of
''' verdict and action, the longest reasons the model writes - laid out without any live read, in a left-to-right
''' language with long words and in a right-to-left one, at the window's default and its minimum width. Nothing may be
''' cut off at the reading end and no button may be narrower than its caption.
''' </summary>
<Collection(UiLanguageCollection.Name), Trait("Kind", "UiForm"), Trait("Form", "Diagnostics_Form")>
Public Class DiagnosticsFormLayoutTests

    Private Shared Function SampleLines() As List(Of DiagnosticLine)
        Dim r As New DiagnosticReadings With {
            .AutostartOn = False, .ArmedOperations = 1,
            .SftpInstalled = True, .ServerFeaturesOn = True, .WorkerAvailable = True, .WorkerAnswered = True,
            .SftpRunning = True, .Port = 2222, .PortVerdict = PortVerdict.Blocked,
            .ScheduledInstalled = True, .OperationsRead = True, .PausedRead = True, .FileDoPresent = False,
            .AccountOffered = True, .AccountConfigured = True, .AccountState = ExchangeAgentState.SignInAgain,
            .ExchangeServerInstalled = True, .ExchangeServerKind = ExchangeRunKind.Stopped}
        r.Operations.Add(New DiagnosticOperationReading With {.Name = "Nightly backup of the photo archive", .LastRunFailed = True,
            .Reason = "", .NeedsFileDo = True})
        r.Operations.Add(New DiagnosticOperationReading With {.Name = "Move downloads", .LastRunFailed = False})
        Dim lines As List(Of DiagnosticLine) = DiagnosticsModel.Checks(r)
        lines.Add(DiagnosticsModel.InternetLine(DiagnosticVerdict.Fails, ""))
        Return lines
    End Function

    <Theory>
    <InlineData("ru")>
    <InlineData("de")>
    <InlineData("ar")>
    Public Sub Lines_and_commands_fit_the_window_at_default_and_minimum_width(language As String)
        ExchangeTestSupport.OnUi(
            Sub()
                Dim previous = Localization.CurrentCode
                Try
                    Localization.CurrentCode = language
                    Using form As New Diagnostics_Form()
                        form.Show()
                        form.ShowLinesForTest(SampleLines(), internetOffered:=True)
                        Application.DoEvents()
                        AssertFits(form, language, "default")
                        form.ClientSize = New Size(form.MinimumSize.Width, form.ClientSize.Height)
                        Application.DoEvents()
                        AssertFits(form, language, "minimum")
                        form.Close()
                    End Using
                Finally
                    Localization.CurrentCode = previous
                End Try
            End Sub)
    End Sub

    Private Shared Sub AssertFits(form As Form, language As String, suffix As String)
        Dim scroll As Panel = DirectCast(form.Controls.Find("diagScroll", True).Single(), Panel)
        Dim list As Control = form.Controls.Find("diagLines", True).Single()
        Assert.True(list.Controls.Count > 0, "The window shows no line.")
        Assert.True(list.Width <= scroll.ClientSize.Width + 1,
                    $"{language}/{suffix}: the lines are {list.Width} px wide in a {scroll.ClientSize.Width} px view.")
        For Each c As Control In Descendants(list)
            If Not c.Visible OrElse c.Parent Is Nothing Then Continue For
            Assert.True(c.Right <= c.Parent.ClientSize.Width + 1,
                        $"{language}/{suffix}: {c.GetType().Name} '{c.Text}' ends at {c.Right} in a {c.Parent.ClientSize.Width} px parent.")
        Next
        For Each b As Button In Descendants(form).OfType(Of Button)()
            If Not b.Visible Then Continue For
            Assert.True(b.Width + 1 >= b.GetPreferredSize(Size.Empty).Width,
                        $"{language}/{suffix}: button '{b.Text}' is {b.Width} px for a {b.GetPreferredSize(Size.Empty).Width} px caption.")
        Next
        Dim commands As Control = form.Controls.Find("diagCommands", True).Single()
        Dim lastButton = commands.Controls.OfType(Of Button)().Where(Function(b) b.Visible).Last()
        Assert.True(commands.Height >= lastButton.Bottom + lastButton.Margin.Bottom - 1, $"{language}/{suffix}: the command row clips its last button.")
        Capture(form, language, suffix)
    End Sub

    Private Shared Iterator Function Descendants(root As Control) As IEnumerable(Of Control)
        For Each c As Control In root.Controls
            Yield c
            For Each d As Control In Descendants(c)
                Yield d
            Next
        Next
    End Function

    Private Shared Sub Capture(form As Form, language As String, suffix As String)
        Dim directory = Environment.GetEnvironmentVariable("FMS_SHOT_DIR")
        If String.IsNullOrEmpty(directory) Then Return
        IO.Directory.CreateDirectory(directory)
        Using bitmap As New Bitmap(form.Width, form.Height)
            form.DrawToBitmap(bitmap, New Rectangle(Point.Empty, form.Size))
            bitmap.Save(Path.Combine(directory, "diagnostics-" & language & "-" & suffix & ".png"))
        End Using
    End Sub
End Class
