Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports System.Windows.Threading
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Probe
Imports Sza.UiKit.Shell

Friend NotInheritable Class TimingHarness

    Private Sub New()
    End Sub

    ''' <summary>Shows the window (test host, fixture data), visits the page in count fresh windows and returns
    ''' the elapsed milliseconds the kit itself reported through IKitHost.TimingComplete.</summary>
    Friend Shared Function FirstVisits(windowId As String, pageId As String, count As Integer) As List(Of Double)
        Dim samples As New List(Of Double)(Math.Max(0, count))
        Dim program As String = Catalogs.ProgramOf(windowId)
        Using SceneLanguage.Apply("ru")
            Dim host As FixtureHost = If(String.Equals(program, Catalogs.Manager, StringComparison.Ordinal),
                                         FixtureHost.ForManager(), FixtureHost.ForViewer())
            Dim cat As KitCatalog = Catalogs.Build(program, "default")
            Dim spec As WindowSpec = cat.Find(windowId)
            If spec Is Nothing Then Return samples
            KitApp.EnsureForTest(host, cat)

            Dim expectedName As String = "kit." & windowId & "." & pageId
            For i As Integer = 1 To count
                host.Timings.Clear()
                Dim win As New KitWindow(spec, host) With {
                    .WindowStartupLocation = WindowStartupLocation.Manual,
                    .Left = 40.0,
                    .Top = 40.0,
                    .ShowActivated = False
                }
                Dim rendered As Boolean = False
                AddHandler win.ContentRendered, Sub(s, e) rendered = True
                Try
                    If win.HasShell Then
                        win.Navigate(pageId, Nothing)
                    End If
                    win.Show()
                    WaitUntilRendered(rendered, host, expectedName, windowId, KitTimingKind.FirstVisit)
                    Dim sample = ExtractTiming(host, expectedName, KitTimingKind.FirstVisit)
                    If Not sample.HasValue Then
                        sample = ExtractTiming(host, windowId, KitTimingKind.FirstVisit)
                    End If
                    If sample.HasValue Then samples.Add(sample.Value)
                Finally
                    Try
                        win.Close()
                    Catch
                    End Try
                    ProbeStage.DrainDispatcher(DispatcherPriority.Background)
                End Try
            Next
        End Using
        Return samples
    End Function

    Friend Shared Function RepeatVisits(windowId As String, pageId As String, count As Integer) As List(Of Double)
        Dim samples As New List(Of Double)(Math.Max(0, count))
        Dim program As String = Catalogs.ProgramOf(windowId)
        Using SceneLanguage.Apply("ru")
            Dim host As FixtureHost = If(String.Equals(program, Catalogs.Manager, StringComparison.Ordinal),
                                         FixtureHost.ForManager(), FixtureHost.ForViewer())
            Dim cat As KitCatalog = Catalogs.Build(program, "default")
            Dim spec As WindowSpec = cat.Find(windowId)
            If spec Is Nothing Then Return samples
            Dim tree As NavTree = If(spec.Tree IsNot Nothing, spec.Tree.Invoke(), Nothing)
            Dim pages = ModelWalk.Pages(tree)
            Dim otherPage As PageNode = pages.FirstOrDefault(Function(p) p IsNot Nothing AndAlso Not String.Equals(p.Id, pageId, StringComparison.Ordinal))
            If otherPage Is Nothing Then Return samples

            KitApp.EnsureForTest(host, cat)
            Dim expectedName As String = "kit." & windowId & "." & pageId
            Dim win As New KitWindow(spec, host) With {
                .WindowStartupLocation = WindowStartupLocation.Manual,
                .Left = 40.0,
                .Top = 40.0,
                .ShowActivated = False
            }
            Dim rendered As Boolean = False
            AddHandler win.ContentRendered, Sub(s, e) rendered = True
            Try
                win.Navigate(pageId, Nothing)
                win.Show()
                WaitUntilRendered(rendered, host, expectedName, windowId, KitTimingKind.FirstVisit)
                win.Navigate(otherPage.Id, Nothing)
                ProbeStage.DrainDispatcher(DispatcherPriority.ContextIdle)

                For i As Integer = 1 To count
                    host.Timings.Clear()
                    win.Navigate(pageId, Nothing)
                    WaitForTiming(host, expectedName, KitTimingKind.RepeatVisit)
                    Dim sample = ExtractTiming(host, expectedName, KitTimingKind.RepeatVisit)
                    If sample.HasValue Then samples.Add(sample.Value)
                    win.Navigate(otherPage.Id, Nothing)
                    ProbeStage.DrainDispatcher(DispatcherPriority.ContextIdle)
                Next
            Finally
                Try
                    win.Close()
                Catch
                End Try
                ProbeStage.DrainDispatcher(DispatcherPriority.Background)
            End Try
        End Using
        Return samples
    End Function

    Friend Shared Function DialogOpens(windowId As String, dialogId As String, count As Integer) As List(Of Double)
        Dim samples As New List(Of Double)(Math.Max(0, count))
        Dim program As String = Catalogs.ProgramOf(windowId)
        Using SceneLanguage.Apply("ru")
            Dim cat As KitCatalog = Catalogs.Build(program, "default")
            Dim scene As DialogScene = cat.Dialogs.FirstOrDefault(
                Function(d) d IsNot Nothing AndAlso
                            String.Equals(d.WindowId, windowId, StringComparison.Ordinal) AndAlso
                            String.Equals(d.Id, dialogId, StringComparison.Ordinal))
            If scene Is Nothing Then
                Dim altProgram As String = If(String.Equals(program, Catalogs.Manager, StringComparison.Ordinal),
                                              Catalogs.Viewer, Catalogs.Manager)
                cat = Catalogs.Build(altProgram, "default")
                scene = cat.Dialogs.FirstOrDefault(
                    Function(d) d IsNot Nothing AndAlso
                                String.Equals(d.WindowId, windowId, StringComparison.Ordinal) AndAlso
                                String.Equals(d.Id, dialogId, StringComparison.Ordinal))
                If scene IsNot Nothing Then program = altProgram
            End If
            If scene Is Nothing OrElse scene.Build Is Nothing Then Return samples
            Dim host As FixtureHost = If(String.Equals(program, Catalogs.Manager, StringComparison.Ordinal),
                                         FixtureHost.ForManager(), FixtureHost.ForViewer())
            KitApp.EnsureForTest(host, cat)

            For i As Integer = 1 To count
                host.Timings.Clear()
                Dim dlgSpec As DialogSpec = scene.Build.Invoke("default")
                If dlgSpec Is Nothing Then Continue For
                Dim started As Long = host.TimingBegin()
                Dim dlg As KitDialog = KitDialogs.Build(dlgSpec, host)
                dlg.WindowStartupLocation = WindowStartupLocation.Manual
                dlg.Left = 60.0
                dlg.Top = 60.0
                dlg.ShowActivated = False
                Dim rendered As Boolean = False
                AddHandler dlg.ContentRendered,
                    Sub(s, e)
                        rendered = True
                        host.TimingComplete(dlgSpec.Id, KitTimingKind.Dialog, started)
                    End Sub
                Try
                    dlg.Show()
                    WaitUntilRendered(rendered, host, dlgSpec.Id, Nothing, KitTimingKind.Dialog)
                    Dim sample = ExtractTiming(host, dlgSpec.Id, KitTimingKind.Dialog)
                    If sample.HasValue Then samples.Add(sample.Value)
                Finally
                    Try
                        dlg.CloseForProbe()
                    Catch
                    End Try
                    ProbeStage.DrainDispatcher(DispatcherPriority.Background)
                End Try
            Next
        End Using
        Return samples
    End Function

    ''' <summary>False when the process cannot show a window that draws (a locked or non-interactive session).</summary>
    Friend Shared Function DesktopDraws() As Boolean
        If Not Environment.UserInteractive Then Return False
        Try
            Dim panel As New Grid With {.Width = 32, .Height = 32, .Background = Brushes.Black}
            panel.Children.Add(New Border With {.Width = 16, .Height = 16, .Background = Brushes.White})
            panel.Measure(New Size(32, 32))
            panel.Arrange(New Rect(0, 0, 32, 32))
            panel.UpdateLayout()
            Dim rtb As New RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32)
            rtb.Render(panel)
            rtb.Freeze()
            Return RenderCheck.DistinctColours(rtb, 2) >= 2
        Catch
            Return False
        End Try
    End Function

    Private Shared Sub WaitUntilRendered(ByRef rendered As Boolean, host As FixtureHost, name As String, altName As String, kind As KitTimingKind)
        Dim deadline As Long = Environment.TickCount64 + 5000L
        While (Not rendered OrElse Not HasTiming(host, name, altName, kind)) AndAlso Environment.TickCount64 < deadline
            ProbeStage.DrainDispatcher(DispatcherPriority.ContextIdle)
            If rendered AndAlso HasTiming(host, name, altName, kind) Then Exit While
            Thread.Sleep(5)
        End While
    End Sub

    Private Shared Function HasTiming(host As FixtureHost, name As String, altName As String, kind As KitTimingKind) As Boolean
        If ExtractTiming(host, name, kind).HasValue Then Return True
        If Not String.IsNullOrEmpty(altName) AndAlso ExtractTiming(host, altName, kind).HasValue Then Return True
        Return False
    End Function

    Private Shared Sub WaitForTiming(host As FixtureHost, name As String, kind As KitTimingKind)
        Dim deadline As Long = Environment.TickCount64 + 3000L
        While Not ExtractTiming(host, name, kind).HasValue AndAlso Environment.TickCount64 < deadline
            ProbeStage.DrainDispatcher(DispatcherPriority.ContextIdle)
            If ExtractTiming(host, name, kind).HasValue Then Exit While
            Thread.Sleep(2)
        End While
    End Sub

    Private Shared Function ExtractTiming(host As FixtureHost, name As String, kind As KitTimingKind) As Double?
        For i As Integer = host.Timings.Count - 1 To 0 Step -1
            Dim t = host.Timings(i)
            If t.Item2 = kind AndAlso String.Equals(t.Item1, name, StringComparison.Ordinal) Then
                Return t.Item3
            End If
        Next
        Return Nothing
    End Function

End Class
