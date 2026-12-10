Option Strict On

Imports System.Globalization
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Controls.Primitives
Imports System.Windows.Markup
Imports System.Windows.Media
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Sza.UiKit.Shell
Imports Ui.Tests.Fixtures

Namespace Rows

    Friend NotInheritable Class FakeSession
        Implements IPageSession

        Public ReadOnly Property Notifications As New List(Of Tuple(Of String, Tone))()
        Public ReadOnly Property Navigations As New List(Of Tuple(Of String, String))()
        Public ReadOnly Property OpenedWindows As New List(Of Tuple(Of String, String))()
        Public ReadOnly Property ShownDialogs As New List(Of DialogSpec)()
        Public ReadOnly Property RanJobs As New List(Of ProgressDialog)()
        Public ReadOnly Property ClosedResults As New List(Of Object)()
        Public Property RefreshCalls As Integer
        Public Property LastTitleDetail As String

        Public ReadOnly Property OwnerHandle As IntPtr Implements IPageSession.OwnerHandle
            Get
                Return IntPtr.Zero
            End Get
        End Property

        Public ReadOnly Property Cancel As CancellationToken Implements IPageSession.Cancel
            Get
                Return CancellationToken.None
            End Get
        End Property

        Public Function RefreshAsync() As Task Implements IPageSession.RefreshAsync
            RefreshCalls += 1
            Return Task.CompletedTask
        End Function

        Public Sub Notify(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.Notify
            Notifications.Add(Tuple.Create(text, tone))
        End Sub

        Public Sub Navigate(pageId As String, Optional rowId As String = Nothing) Implements IPageSession.Navigate
            Navigations.Add(Tuple.Create(pageId, rowId))
        End Sub

        Public Sub OpenWindow(windowId As String, Optional pageId As String = Nothing) Implements IPageSession.OpenWindow
            OpenedWindows.Add(Tuple.Create(windowId, pageId))
        End Sub

        Public Function ShowAsync(dialog As DialogSpec) As Task(Of DialogOutcome) Implements IPageSession.ShowAsync
            ShownDialogs.Add(dialog)
            Return Task.FromResult(Of DialogOutcome)(Nothing)
        End Function

        Public Function RunAsync(job As ProgressDialog) As Task(Of DialogOutcome) Implements IPageSession.RunAsync
            RanJobs.Add(job)
            Return Task.FromResult(Of DialogOutcome)(Nothing)
        End Function

        Public Sub CloseWindow(Optional result As Object = Nothing) Implements IPageSession.CloseWindow
            ClosedResults.Add(result)
        End Sub

        Public Function RunInStatusAsync(caption As String, work As Func(Of IProgressSink, CancellationToken, Task)) As Task Implements IPageSession.RunInStatusAsync
            Return Task.CompletedTask
        End Function

        Public Sub SetTitleDetail(text As String) Implements IPageSession.SetTitleDetail
            LastTitleDetail = text
        End Sub

        Public Sub SetStatus(text As String, Optional tone As Tone = Tone.Neutral) Implements IPageSession.SetStatus
        End Sub

    End Class

    Friend NotInheritable Class RowBench

        Public ReadOnly Property Host As ShellFixtureHost
        Public ReadOnly Property Session As FakeSession
        Public ReadOnly Property Root As FrameworkElement
        Public ReadOnly Property Groups As IReadOnlyList(Of GroupModel)
        Public ReadOnly Property Body As IPageBody
        Public ReadOnly Property Stack As GroupStack

        Private Sub New(host As ShellFixtureHost, session As FakeSession, root As FrameworkElement,
                        groups As IReadOnlyList(Of GroupModel), body As IPageBody, stack As GroupStack)
            Me.Host = host
            Me.Session = session
            Me.Root = root
            Me.Groups = groups
            Me.Body = body
            Me.Stack = stack
        End Sub

        Public Shared Function Show(groups As SettingGroup(), Optional width As Double = 744.0,
                                    Optional host As ShellFixtureHost = Nothing,
                                    Optional session As FakeSession = Nothing,
                                    Optional draftSets As DraftSet() = Nothing,
                                    Optional container As Func(Of Availability) = Nothing,
                                    Optional rtl As Boolean = False,
                                    Optional cultureName As String = "ru") As RowBench
            Dim h As ShellFixtureHost = If(host, New ShellFixtureHost(dark:=False, factor:=1.0))
            h.IsRightToLeft = rtl
            h.LanguageCode = cultureName
            h.UiCulture = New CultureInfo(cultureName)
            Dim s As FakeSession = If(session, New FakeSession())

            KitApp.EnsureForTest(h, New KitCatalog("test", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))

            Dim page As New SettingsPage With {
                .Groups = groups,
                .DraftSets = draftSets
            }
            Dim scope As New RowScope(h, s, "bench") With {
                .Container = container,
                .CommandContext = Function() New CommandContext(Nothing, Nothing, s)
            }
            Dim stack As GroupStack = Nothing
            scope.Reevaluate = Sub() If stack IsNot Nothing Then stack.Reevaluate()
            If draftSets IsNot Nothing AndAlso draftSets.Length > 0 Then
                scope.Drafts = New DraftSession(draftSets, scope)
            End If
            stack = New GroupStack(ModelWalk.Groups(page), scope, Nothing)
            stack.Refresh()

            Dim grid As New Grid With {
                .FlowDirection = If(rtl, FlowDirection.RightToLeft, FlowDirection.LeftToRight),
                .Language = XmlLanguage.GetLanguage(h.UiCulture.IetfLanguageTag)
            }
            Grid.SetIsSharedSizeScope(grid, True)
            SettingRow.SetCaptionLimit(grid, width * 0.4)

            Dim panel As New StackPanel With {.Orientation = Orientation.Vertical}
            For Each gm As GroupModel In stack.Groups
                panel.Children.Add(New GroupBlock With {.Model = gm})
            Next
            grid.Children.Add(panel)

            LayoutElement(grid, width, 2000.0)
            Return New RowBench(h, s, grid, stack.Groups, Nothing, stack)
        End Function

        Public Shared Function ShowPage(window As WindowSpec, pageId As String, Optional width As Double = 744.0,
                                        Optional height As Double = 600.0,
                                        Optional host As ShellFixtureHost = Nothing,
                                        Optional session As FakeSession = Nothing) As RowBench
            Dim h As ShellFixtureHost = If(host, New ShellFixtureHost(dark:=False, factor:=1.0))
            Dim s As FakeSession = If(session, New FakeSession())
            KitApp.EnsureForTest(h, New KitCatalog("test", New WindowSpec() {window}, Array.Empty(Of DialogScene)()))

            Dim pageNode As PageNode = ModelWalk.Pages(window.Tree.Invoke()).First(Function(p) String.Equals(p.Id, pageId, StringComparison.Ordinal))
            Dim content As SettingsPage = DirectCast(pageNode.Content.Invoke(), SettingsPage)
            Dim body As IPageBody = SettingsPageBody.Create(pageNode, content, s, h)
            body.Root.Language = XmlLanguage.GetLanguage(h.UiCulture.IetfLanguageTag)
            body.Root.FlowDirection = If(h.IsRightToLeft, FlowDirection.RightToLeft, FlowDirection.LeftToRight)

            LayoutElement(body.Root, width, height)
            Dim spBody As SettingsPageBody = DirectCast(body, SettingsPageBody)
            Return New RowBench(h, s, body.Root, spBody.Stack.Groups, body, spBody.Stack)
        End Function

        Public Sub Relayout(Optional width As Double = 744.0, Optional height As Double = 2000.0)
            LayoutElement(Root, width, height)
        End Sub

        Public Function Editor(rowId As String) As FrameworkElement
            Dim sr As SettingRow = FindSettingRow(rowId)
            If sr IsNot Nothing Then
                Dim editorHost As DependencyObject = TryCast(sr.Template?.FindName("PART_Editor", sr), DependencyObject)
                If editorHost IsNot Nothing Then
                    For Each fe As FrameworkElement In Descendants(Of FrameworkElement)(editorHost)
                        If String.Equals(AutomationProperties.GetAutomationId(fe), rowId, StringComparison.Ordinal) Then
                            Return fe
                        End If
                    Next
                End If
            End If
            For Each fe As FrameworkElement In Descendants(Of FrameworkElement)(Root)
                If TypeOf fe Is SettingRow Then Continue For
                If String.Equals(AutomationProperties.GetAutomationId(fe), rowId, StringComparison.Ordinal) Then
                    Return fe
                End If
            Next
            Return Nothing
        End Function

        Public Function FindSettingRow(rowId As String) As SettingRow
            For Each sr As SettingRow In Descendants(Of SettingRow)(Root)
                If sr.Model IsNot Nothing AndAlso String.Equals(sr.Model.Id, rowId, StringComparison.Ordinal) Then
                    Return sr
                End If
            Next
            Return Nothing
        End Function

        Public Function TextOf(rowId As String) As String
            Dim sr As SettingRow = FindSettingRow(rowId)
            If sr Is Nothing Then Return ""
            Dim sb As New StringBuilder()
            For Each tb As TextBlock In Descendants(Of TextBlock)(sr)
                If Not String.IsNullOrEmpty(tb.Text) Then
                    If sb.Length > 0 Then sb.Append(" | ")
                    sb.Append(tb.Text)
                End If
            Next
            For Each box As TextBox In Descendants(Of TextBox)(sr)
                If Not String.IsNullOrEmpty(box.Text) Then
                    If sb.Length > 0 Then sb.Append(" | ")
                    sb.Append(box.Text)
                End If
            Next
            Return sb.ToString()
        End Function

        Public Function TabOrder() As IReadOnlyList(Of String)
            Dim ids As New List(Of String)()
            For Each fe As FrameworkElement In Descendants(Of FrameworkElement)(Root)
                If fe.Visibility <> Visibility.Visible OrElse Not fe.IsEnabled OrElse Not fe.Focusable Then Continue For
                If TypeOf fe Is SettingRow OrElse TypeOf fe Is GroupBlock Then Continue For
                Dim id As String = AutomationProperties.GetAutomationId(fe)
                If Not String.IsNullOrEmpty(id) AndAlso Not ids.Contains(id) Then
                    ids.Add(id)
                End If
            Next
            Return ids
        End Function

        Public Sub Toggle(rowId As String)
            Dim cb As CheckBox = TryCast(Editor(rowId), CheckBox)
            If cb Is Nothing Then Throw New InvalidOperationException("No CheckBox editor for " & rowId)
            cb.IsChecked = Not cb.IsChecked.GetValueOrDefault()
            Sta.PumpDispatcher()
        End Sub

        Public Shared Sub LayoutElement(el As FrameworkElement, width As Double, height As Double)
            el.ApplyTemplate()
            el.Measure(New Size(width, height))
            el.Arrange(New Rect(0.0, 0.0, width, height))
            el.UpdateLayout()
            Sta.PumpDispatcher()
            el.Measure(New Size(width, height))
            el.Arrange(New Rect(0.0, 0.0, width, height))
            el.UpdateLayout()
        End Sub

        Public Shared Iterator Function Descendants(Of T As DependencyObject)(root As DependencyObject) As IEnumerable(Of T)
            If root Is Nothing Then Return
            Dim count As Integer = VisualTreeHelper.GetChildrenCount(root)
            For i As Integer = 0 To count - 1
                Dim child As DependencyObject = VisualTreeHelper.GetChild(root, i)
                Dim match As T = TryCast(child, T)
                If match IsNot Nothing Then Yield match
                For Each nested As T In Descendants(Of T)(child)
                    Yield nested
                Next
            Next
        End Function

    End Class

End Namespace
