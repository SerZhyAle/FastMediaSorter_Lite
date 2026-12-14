Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.Runtime.CompilerServices
Imports System.Security
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Documents
Imports System.Windows.Markup
Imports System.Windows.Media
Imports System.Windows.Threading
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Sza.UiKit.Shell
Imports Sza.UiKit.Theme

Namespace Probe

    Friend Interface IProbeStateTarget
        Function ApplyProbeState(state As String) As Boolean
    End Interface

    ''' <summary>One unshown layout of one page or dialog at one scene.</summary>
    Friend NotInheritable Class ProbeStage
        Implements IDisposable

        Private Const MinDialogHeight As Double = 120.0
        Private ReadOnly _window As Window
        Private ReadOnly _prevMaskSecrets As Boolean
        Private _disposed As Boolean

        Private Sub New(root As Border, body As FrameworkElement, pageBody As FrameworkElement,
                        host As SceneHost, scene As ProbeScene, widthUnits As Double, heightUnits As Double,
                        stateApplied As Boolean, trace As BindingTrace, window As Window,
                        prevMaskSecrets As Boolean, windowId As String, pageId As String,
                        isDialog As Boolean, contentSpec As Model.PageContent)
            Me.Root = root
            Me.Body = body
            Me.PageBody = pageBody
            Me.Host = host
            Me.Scene = scene
            Me.WidthUnits = widthUnits
            Me.HeightUnits = heightUnits
            Me.PixelWidth = Math.Max(1, CInt(Math.Round(widthUnits * scene.Dpi, MidpointRounding.AwayFromZero)))
            Me.PixelHeight = Math.Max(1, CInt(Math.Round(heightUnits * scene.Dpi, MidpointRounding.AwayFromZero)))
            Me.StateApplied = stateApplied
            Me.Trace = trace
            Me.WindowId = windowId
            Me.PageId = pageId
            Me.IsDialog = isDialog
            Me.ContentSpec = contentSpec
            _window = window
            _prevMaskSecrets = prevMaskSecrets
        End Sub

        Friend ReadOnly Property Root As Border
        Friend ReadOnly Property Body As FrameworkElement
        Friend ReadOnly Property PageBody As FrameworkElement
        Friend ReadOnly Property Host As SceneHost
        Friend ReadOnly Property Scene As ProbeScene
        Friend ReadOnly Property WidthUnits As Double
        Friend ReadOnly Property HeightUnits As Double
        Friend ReadOnly Property PixelWidth As Integer
        Friend ReadOnly Property PixelHeight As Integer
        Friend ReadOnly Property StateApplied As Boolean
        Friend ReadOnly Property Trace As BindingTrace
        Friend ReadOnly Property WindowId As String
        Friend ReadOnly Property PageId As String
        Friend ReadOnly Property IsDialog As Boolean
        Friend ReadOnly Property ContentSpec As Model.PageContent

        Friend Shared Function ForPage(spec As WindowSpec, pageId As String, scene As ProbeScene,
                                       host As SceneHost, options As ProbeOptions) As ProbeStage
            ProbeTrail.Phase("ForPage " & pageId)
            ArgumentNullException.ThrowIfNull(spec)
            ArgumentNullException.ThrowIfNull(scene)
            ArgumentNullException.ThrowIfNull(host)
            If Application.Current Is Nothing Then
                Throw New InvalidOperationException("KitApp.Ensure first")
            End If
            RuntimeHelpers.RunClassConstructor(GetType(ListPageBody).TypeHandle)
            Dim opts As ProbeOptions = If(options, ProbeOptions.Default)

            Dim prevMask As Boolean = HandOverView.MaskSecrets
            HandOverView.MaskSecrets = True
            Dim trace As BindingTrace = BindingTrace.Begin()
            Dim win As KitWindow = Nothing

            Try
                Dim tree As NavTree = If(spec.Tree IsNot Nothing, spec.Tree.Invoke(), Nothing)
                Dim targetPage As PageNode = FindPage(tree, pageId)
                Dim contentSpec As Model.PageContent = Nothing
                If targetPage IsNot Nothing AndAlso targetPage.Content IsNot Nothing Then
                    Try
                        contentSpec = targetPage.Content.Invoke()
                    Catch ex As Exception
                        Throw New PageRenderException("page '" & pageId & "' failed to build: " & ex.GetType().Name &
                                                      ": " & ex.Message, ex)
                    End Try
                End If

                Dim state As String = If(scene.State, "default")
                Dim isExpanded As Boolean = String.Equals(state, "expanded", StringComparison.Ordinal)
                Dim isCollapsed As Boolean = String.Equals(state, "collapsed", StringComparison.Ordinal)
                Dim isView As Boolean = state.StartsWith("view:", StringComparison.Ordinal)

                If isExpanded OrElse isCollapsed Then
                    Dim groupsDict As New Dictionary(Of String, Boolean)(StringComparer.Ordinal)
                    Dim sp = TryCast(contentSpec, SettingsPage)
                    If sp IsNot Nothing Then
                        For Each g As SettingGroup In ModelWalk.Groups(sp)
                            groupsDict(g.Id) = isExpanded
                        Next
                    End If
                    host.NavOverride = New NavState With {
                        .LastPageId = pageId,
                        .Pages = New Dictionary(Of String, PageState)(StringComparer.Ordinal) From {
                            {pageId, New PageState With {.Groups = groupsDict}}
                        }
                    }
                ElseIf isView Then
                    Dim viewId As String = state.Substring("view:".Length)
                    host.NavOverride = New NavState With {
                        .LastPageId = pageId,
                        .Pages = New Dictionary(Of String, PageState)(StringComparer.Ordinal) From {
                            {pageId, New PageState With {.View = viewId}}
                        }
                    }
                Else
                    host.NavOverride = Nothing
                End If

                win = New KitWindow(spec, host)
                If win.HasShell Then
                    win.Navigate(pageId, Nothing)
                    RequirePage(win, spec, pageId)
                End If

                Dim bodyEl As FrameworkElement = If(DirectCast(win.View, FrameworkElement), TryCast(win.Content, FrameworkElement))
                win.Content = Nothing
                If bodyEl Is Nothing Then
                    bodyEl = New Grid()
                End If

                Dim pageBodyEl As FrameworkElement = bodyEl
                Dim currentBody As IPageBody = If(win.Pages IsNot Nothing, win.Pages.CurrentBody, Nothing)
                If currentBody IsNot Nothing AndAlso currentBody.Root IsNot Nothing Then
                    pageBodyEl = currentBody.Root
                End If

                Dim widthUnits As Double
                Dim heightUnits As Double
                ComputeWindowSize(spec, scene, opts, widthUnits, heightUnits)

                Dim root As Border = BuildRoot(bodyEl, host, scene, widthUnits, heightUnits, win)
                Dim stage As New ProbeStage(root, bodyEl, pageBodyEl, host, scene, widthUnits, heightUnits,
                                            stateApplied:=True, trace:=trace, window:=win,
                                            prevMaskSecrets:=prevMask, windowId:=spec.Id, pageId:=pageId,
                                            isDialog:=False, contentSpec:=contentSpec)

                stage.Layout()
                stage.WaitForLists()
                stage.Layout()

                Dim applied As Boolean = ApplyPageState(stage, currentBody, contentSpec, state, opts)
                If applied AndAlso Not String.Equals(state, "default", StringComparison.Ordinal) Then
                    stage.WaitForLists()
                    stage.Layout()
                End If

                Return New ProbeStage(root, bodyEl, pageBodyEl, host, scene, widthUnits, heightUnits,
                                      stateApplied:=applied, trace:=trace, window:=win,
                                      prevMaskSecrets:=prevMask, windowId:=spec.Id, pageId:=pageId,
                                      isDialog:=False, contentSpec:=contentSpec)
            Catch
                trace.Dispose()
                HandOverView.MaskSecrets = prevMask
                If win IsNot Nothing Then
                    Try
                        win.Content = Nothing
                        win.Close()
                    Catch
                    End Try
                End If
                Throw
            End Try
        End Function

        ''' <summary>Throws PageRenderException unless the window, after a navigation, shows a body for the asked page.
        ''' A window swallows a page that throws while it is built, so every judge and capture asks here.</summary>
        Friend Shared Sub RequirePage(win As KitWindow, spec As WindowSpec, pageId As String)
            Dim failure As Exception = win.PageFailure
            If failure IsNot Nothing Then
                Throw New PageRenderException("page '" & pageId & "' failed to build: " & failure.GetType().Name &
                                              ": " & failure.Message, failure)
            End If
            If win.Pages Is Nothing Then Return
            If win.Pages.CurrentBody Is Nothing OrElse win.Pages.CurrentBody.Root Is Nothing Then
                Throw New PageRenderException("page '" & pageId & "' has no body")
            End If
            If Not String.Equals(win.CurrentPageId, ShellRules.[Alias](pageId, spec.Aliases), StringComparison.Ordinal) Then
                Throw New PageRenderException("page '" & pageId & "' did not open; the window shows '" & win.CurrentPageId & "'")
            End If
        End Sub

        Friend Shared Function ForDialog(spec As DialogSpec, scene As ProbeScene,
                                         host As SceneHost, options As ProbeOptions) As ProbeStage
            ProbeTrail.Phase("ForDialog")
            ArgumentNullException.ThrowIfNull(spec)
            ArgumentNullException.ThrowIfNull(scene)
            ArgumentNullException.ThrowIfNull(host)
            If Application.Current Is Nothing Then
                Throw New InvalidOperationException("KitApp.Ensure first")
            End If
            RuntimeHelpers.RunClassConstructor(GetType(ListPageBody).TypeHandle)
            Dim opts As ProbeOptions = If(options, ProbeOptions.Default)

            Dim prevMask As Boolean = HandOverView.MaskSecrets
            HandOverView.MaskSecrets = True
            Dim trace As BindingTrace = BindingTrace.Begin()
            Dim dlg As KitDialog = Nothing

            Try
                dlg = KitDialogs.Build(spec, host)
                ' Posed before the content is measured: the failure line and the answers change its height.
                Dim posed As Boolean = PoseFailure(dlg, spec)
                Dim bodyEl As FrameworkElement = TryCast(dlg.Content, FrameworkElement)
                dlg.Content = Nothing
                If bodyEl Is Nothing Then
                    bodyEl = KitDialogs.BuildBody(spec, host)
                End If

                Dim m As KitMetrics = host.Metrics()
                Dim targetW As Double = If(Not Double.IsNaN(dlg.Width) AndAlso dlg.Width > 0, dlg.Width, KitDialog.TargetWidth(spec.Width, m))
                Dim sizeToContent As Boolean = Double.IsNaN(dlg.Height) OrElse dlg.Height <= 0
                Dim targetH As Double = If(sizeToContent, MinDialogHeight, dlg.Height)

                Dim root As Border = BuildRoot(bodyEl, host, scene, targetW, targetH, dlg)
                Dim stage As New ProbeStage(root, bodyEl, bodyEl, host, scene, targetW, targetH,
                                            stateApplied:=True, trace:=trace, window:=dlg,
                                            prevMaskSecrets:=prevMask, windowId:="dialog", pageId:=spec.Id,
                                            isDialog:=True, contentSpec:=Nothing)

                stage.LayoutCore(sizeToContent)
                stage.WaitForLists()
                targetH = stage.LayoutCore(sizeToContent)

                Dim state As String = If(scene.State, "default")
                Dim applied As Boolean
                If opts.AfterAnswer Then
                    applied = ApplyAfterAnswer(dlg, state, opts.AnswerTimeout)
                Else
                    applied = posed OrElse ApplyDialogState(stage, state, opts)
                End If
                If applied AndAlso Not String.Equals(state, "default", StringComparison.Ordinal) Then
                    stage.WaitForLists()
                    targetH = stage.LayoutCore(sizeToContent)
                End If

                Return New ProbeStage(root, bodyEl, bodyEl, host, scene, targetW, targetH,
                                      stateApplied:=applied, trace:=trace, window:=dlg,
                                      prevMaskSecrets:=prevMask, windowId:="dialog", pageId:=spec.Id,
                                      isDialog:=True, contentSpec:=Nothing)
            Catch
                trace.Dispose()
                HandOverView.MaskSecrets = prevMask
                If dlg IsNot Nothing Then
                    Try
                        dlg.Content = Nothing
                        dlg.CloseForProbe()
                    Catch
                    End Try
                End If
                Throw
            End Try
        End Function

        Friend Sub Layout()
            LayoutCore(sizeToContent:=False)
        End Sub

        Friend Sub SettleForRender()
            ProbeTrail.Phase("SettleForRender")
            DrainDispatcher(DispatcherPriority.Loaded)
            Root.UpdateLayout()
        End Sub

        Private Function LayoutCore(sizeToContent As Boolean) As Double
            ProbeTrail.Phase("LayoutCore")
            Dim dpiScale As New DpiScale(Scene.Dpi, Scene.Dpi)
            ApplyRootDpi(dpiScale)
            Root.Width = WidthUnits
            Root.Height = If(sizeToContent, Double.NaN, HeightUnits)
            MeasureAndArrange(sizeToContent)
            DrainDispatcher(DispatcherPriority.Loaded)
            ' Re-apply target DPI after templates expand so newly created visuals use Scene.Dpi, not host monitor DPI
            ApplyRootDpi(dpiScale)
            InvalidateMeasureTree(Root)
            Dim height As Double = MeasureAndArrange(sizeToContent)
            ' Resolve deferred RelativeSource/DataBind bindings created by templates expanded on the second pass.
            DrainDispatcher(DispatcherPriority.Loaded)
            height = MeasureAndArrange(sizeToContent)
            SettleDpi(dpiScale, sizeToContent)
            ' A DPI correction or a scroll layout callback can change the desired size after the first arrange.
            If sizeToContent Then height = MeasureAndArrange(sizeToContent)
            Return height
        End Function

        Private Sub ApplyRootDpi(dpiScale As DpiScale)
            VisualTreeHelper.SetRootDpi(Root, dpiScale)
            EditorHooks.ResetTextBoxLineMetrics(Root)
        End Sub

        Private Function MeasureAndArrange(sizeToContent As Boolean) As Double
            ProbeTrail.Phase("Root.Measure")
            Root.Measure(New Size(WidthUnits, If(sizeToContent, Double.PositiveInfinity, HeightUnits)))
            Dim height As Double = HeightUnits
            If sizeToContent Then
                height = Math.Ceiling(Math.Max(MinDialogHeight, Root.DesiredSize.Height) * Scene.Dpi) / Scene.Dpi
            End If
            ProbeTrail.Phase("Root.Arrange")
            Root.Arrange(New Rect(0.0, 0.0, WidthUnits, height))
            ProbeTrail.Phase("Root.UpdateLayout")
            Root.UpdateLayout()
            Return height
        End Function

        ''' <summary>A host process that is not per-monitor aware gives a visual created during layout the first scale
        ''' the process ever used, not its parent's, so in a run over several scales it is rounded at the wrong one.
        ''' Only a root takes a scale, so the root is given it again, and only the stray elements are laid out again:
        ''' invalidating the whole tree makes a list rebuild its cells, which would be strays once more.</summary>
        Private Sub SettleDpi(dpiScale As DpiScale, sizeToContent As Boolean)
            For pass As Integer = 1 To 4
                ProbeTrail.Phase("SettleDpi pass " & pass)
                Dim strays As New List(Of UIElement)()
                CollectStrays(Root, dpiScale, strays)
                If strays.Count = 0 Then Return
                VisualTreeHelper.SetRootDpi(Root, dpiScale)
                Dim resetBoxes As New HashSet(Of TextBox)()
                For Each stray As UIElement In strays
                    Dim ownerBox As TextBox = FindSelfOrAncestorTextBox(stray)
                    If ownerBox IsNot Nothing AndAlso resetBoxes.Add(ownerBox) Then
                        EditorHooks.ResetTextBoxMetrics(ownerBox)
                    End If
                    stray.InvalidateMeasure()
                    stray.InvalidateArrange()
                Next
                If sizeToContent Then
                    MeasureAndArrange(sizeToContent)
                Else
                    Root.UpdateLayout()
                End If
                DrainDispatcher(DispatcherPriority.Loaded)
            Next
        End Sub

        ''' <summary>The elements at or under <paramref name="node"/> that carry another scale than the scene's.</summary>
        Private Shared Sub CollectStrays(node As DependencyObject, dpiScale As DpiScale, strays As List(Of UIElement))
            Dim element = TryCast(node, UIElement)
            If element IsNot Nothing AndAlso Math.Abs(VisualTreeHelper.GetDpi(element).DpiScaleX - dpiScale.DpiScaleX) > 0.001 Then
                strays.Add(element)
            End If
            Dim n As Integer = VisualTreeHelper.GetChildrenCount(node)
            For i As Integer = 0 To n - 1
                CollectStrays(VisualTreeHelper.GetChild(node, i), dpiScale, strays)
            Next
        End Sub

        Private Shared Function FindSelfOrAncestorTextBox(node As DependencyObject) As TextBox
            Dim current As DependencyObject = node
            While current IsNot Nothing
                Dim tb As TextBox = TryCast(current, TextBox)
                If tb IsNot Nothing Then Return tb
                If Not TypeOf current Is Visual Then Return Nothing
                current = VisualTreeHelper.GetParent(current)
            End While
            Return Nothing
        End Function

        Private Shared Sub InvalidateMeasureTree(node As DependencyObject)
            If node Is Nothing Then Return
            Dim ui = TryCast(node, UIElement)
            If ui IsNot Nothing Then
                ui.InvalidateMeasure()
            End If
            Dim n As Integer = VisualTreeHelper.GetChildrenCount(node)
            For i As Integer = 0 To n - 1
                InvalidateMeasureTree(VisualTreeHelper.GetChild(node, i))
            Next
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            If _disposed Then Return
            _disposed = True
            Try
                Root.Child = Nothing
            Catch
            End Try
            If _window IsNot Nothing Then
                Try
                    _window.Content = Nothing
                    Dim dialog = TryCast(_window, KitDialog)
                    If dialog Is Nothing Then
                        _window.Close()
                    Else
                        dialog.CloseForProbe()
                    End If
                Catch
                End Try
            End If
            Trace.Dispose()
            HandOverView.MaskSecrets = _prevMaskSecrets
        End Sub

        Private Sub WaitForLists()
            ProbeTrail.Phase("WaitForLists")
            Dim lists = FindAllVisuals(Of KitList)(PageBody)
            If lists.Count = 0 Then Return
            Dim deadline As Long = Environment.TickCount64 + 1500L
            While Environment.TickCount64 < deadline
                Dim anyLoading As Boolean = False
                For Each l As KitList In lists
                    If l.Core.State = ListLoadState.Loading AndAlso Not l.Core.WasStateForced Then
                        anyLoading = True
                        Exit For
                    End If
                Next
                If Not anyLoading Then Exit While
                DrainDispatcher(DispatcherPriority.Background)
                System.Threading.Thread.Sleep(5)
            End While
        End Sub

        Private Shared Function ApplyPageState(stage As ProbeStage, currentBody As IPageBody,
                                               contentSpec As Model.PageContent, state As String,
                                               options As ProbeOptions) As Boolean
            If String.IsNullOrEmpty(state) OrElse String.Equals(state, "default", StringComparison.Ordinal) Then
                Return True
            End If
            If String.Equals(state, "expanded", StringComparison.Ordinal) Then
                If currentBody IsNot Nothing Then currentBody.SetAllGroups(True)
                Return True
            End If
            If String.Equals(state, "collapsed", StringComparison.Ordinal) Then
                If currentBody IsNot Nothing Then currentBody.SetAllGroups(False)
                Return True
            End If
            If state.StartsWith("view:", StringComparison.Ordinal) Then
                Dim viewId As String = state.Substring("view:".Length)
                Dim lp = TryCast(contentSpec, ListPage)
                If lp IsNot Nothing AndAlso lp.Views IsNot Nothing AndAlso
                   lp.Views.Any(Function(v) v IsNot Nothing AndAlso String.Equals(v.Id, viewId, StringComparison.Ordinal)) Then
                    Dim lpb = TryCast(currentBody, ListPageBody)
                    If lpb IsNot Nothing Then
                        lpb.SelectView(viewId)
                    End If
                    Return True
                End If
                Return False
            End If
            If options.DataState Then
                Return True
            End If

            Dim cp = TryCast(contentSpec, CustomPage)
            If cp IsNot Nothing AndAlso cp.Scenes IsNot Nothing Then
                For Each sc As ProbeSceneSpec In cp.Scenes
                    If sc IsNot Nothing AndAlso String.Equals(sc.State, state, StringComparison.Ordinal) Then
                        Using KitApp.UseHost(stage.Host)
                            sc.Prepare?.Invoke(stage.PageBody)
                        End Using
                        Return True
                    End If
                Next
            End If

            For Each target As IProbeStateTarget In FindAllTargets(stage.PageBody)
                If target.ApplyProbeState(state) Then Return True
            Next

            If ListStates.Apply(stage.PageBody, state) Then
                Return True
            End If

            Return False
        End Function

        ''' <summary>Draws a progress dialog that declares <see cref="ProgressDialog.ProbeFailure"/> as its failed job
        ''' leaves it. The job itself never starts here: it may raise an elevation prompt.</summary>
        Private Shared Function PoseFailure(dlg As KitDialog, spec As DialogSpec) As Boolean
            Dim progress As ProgressDialog = TryCast(spec, ProgressDialog)
            If progress Is Nothing OrElse progress.ProbeFailure Is Nothing Then Return False
            Dim view As ProgressView = TryCast(dlg.View, ProgressView)
            Return view IsNot Nothing AndAlso view.Pose(dlg, progress.ProbeFailure)
        End Function

        Private Shared Function ApplyAfterAnswer(dlg As KitDialog, state As String, timeout As TimeSpan) As Boolean
            If String.IsNullOrEmpty(state) OrElse state = "default" Then Return False

            Const probeSecret As String = "probe-only-synthetic-secret-01"
            Dim editor = TryCast(dlg.View, EditorView)
            Dim secret = TryCast(dlg.View, SecretView)
            If editor IsNot Nothing Then
                Dim spec = DirectCast(dlg.Spec, EditorDialog)
                For Each group In If(spec.Groups, Array.Empty(Of SettingGroup)())
                    For Each row In If(group?.Rows, Array.Empty(Of SettingBase)()).OfType(Of SecretSetting)()
                        Dim value As New SecureString()
                        For Each character In probeSecret
                            value.AppendChar(character)
                        Next
                        editor.Draft.SetSecret(row.Id, value)
                    Next
                Next
            ElseIf secret IsNot Nothing Then
                Dim spec = DirectCast(dlg.Spec, SecretDialog)
                If spec.Check Is Nothing OrElse spec.MinLength > probeSecret.Length Then Return False
                secret.SecretBox.Password = probeSecret
                If secret.ConfirmSecretBox IsNot Nothing Then secret.ConfirmSecretBox.Password = probeSecret
            Else
                Return False
            End If

            dlg.View.Opened(dlg)
            Dim answer = dlg.Bar.Answers.FirstOrDefault(
                Function(candidate) candidate.Enabled AndAlso candidate.OnPress Is Nothing AndAlso
                    (candidate.Role = AnswerRole.Affirmative OrElse candidate.Role = AnswerRole.Destructive))
            If answer Is Nothing Then Return False

            Dim dispatcher = dlg.Dispatcher
            Dim operation = dispatcher.InvokeAsync(Of Task(Of DialogOutcome))(
                Function() dlg.View.AnswerAsync(answer)).Task.Unwrap()
            Dim frame As New DispatcherFrame()
            Dim deadline As Long = Environment.TickCount64 + CLng(timeout.TotalMilliseconds)
            Dim timer As New DispatcherTimer(DispatcherPriority.Background, dispatcher) With {
                .Interval = TimeSpan.FromMilliseconds(10)
            }
            AddHandler timer.Tick,
                Sub(sender, args)
                    If operation.IsCompleted OrElse Environment.TickCount64 >= deadline Then frame.Continue = False
                End Sub
            timer.Start()
            Try
                Dispatcher.PushFrame(frame)
            Finally
                timer.Stop()
            End Try
            If Not operation.IsCompleted Then
                Dim observer = operation.ContinueWith(Sub(failed)
                                                          Dim observed = failed.Exception
                                                      End Sub, TaskContinuationOptions.OnlyOnFaulted)
                Throw New TimeoutException($"Scripted answer for dialog '{dlg.Spec.Id}' timed out.")
            End If

            Return operation.GetAwaiter().GetResult() Is Nothing AndAlso
                If(secret IsNot Nothing, Not String.IsNullOrEmpty(secret.ErrorMessage), Not String.IsNullOrEmpty(dlg.LineText))
        End Function

        Private Shared Function ApplyDialogState(stage As ProbeStage, state As String, options As ProbeOptions) As Boolean
            If String.IsNullOrEmpty(state) OrElse String.Equals(state, "default", StringComparison.Ordinal) Then
                Return True
            End If
            If options.DataState Then Return True
            For Each target As IProbeStateTarget In FindAllTargets(stage.PageBody)
                If target.ApplyProbeState(state) Then Return True
            Next
            If ListStates.Apply(stage.PageBody, state) Then Return True
            Return False
        End Function

        Private Shared Function BuildRoot(body As FrameworkElement, host As SceneHost, scene As ProbeScene,
                                          widthUnits As Double, heightUnits As Double,
                                          Optional sourceWindow As Window = Nothing) As Border
            Dim pal As KitPalette = host.Palette()
            Dim bg As New SolidColorBrush(pal.ColorOf("SurfaceWindow"))
            bg.Freeze()
            Dim fg As New SolidColorBrush(pal.ColorOf("TextPrimary"))
            fg.Freeze()

            Dim root As New Border With {
                .Child = body,
                .Background = bg,
                .FlowDirection = If(host.IsRightToLeft, FlowDirection.RightToLeft, FlowDirection.LeftToRight),
                .UseLayoutRounding = True,
                .SnapsToDevicePixels = True
            }
            If sourceWindow IsNot Nothing Then
                Dim xmlns As XmlnsDictionary = XmlAttributeProperties.GetXmlnsDictionary(sourceWindow)
                If xmlns IsNot Nothing Then
                    XmlAttributeProperties.SetXmlnsDictionary(root, xmlns)
                End If
                For Each binding As System.Windows.Input.CommandBinding In sourceWindow.CommandBindings
                    root.CommandBindings.Add(binding)
                Next
            End If
            If Not Double.IsNaN(widthUnits) Then root.Width = widthUnits
            If Not Double.IsNaN(heightUnits) Then root.Height = heightUnits
            If host.UiCulture IsNot Nothing Then
                root.Language = XmlLanguage.GetLanguage(host.UiCulture.IetfLanguageTag)
            End If
            TextOptions.SetTextFormattingMode(root, TextFormattingMode.Display)
            If Not String.IsNullOrWhiteSpace(host.FontFamilyName) Then
                TextElement.SetFontFamily(root, New FontFamily(host.FontFamilyName))
            End If
            TextElement.SetFontSize(root, host.Metrics().Text)
            TextElement.SetForeground(root, fg)
            root.Resources.MergedDictionaries.Add(MetricResources.Build(host.Metrics()))
            root.Resources.MergedDictionaries.Add(ThemeResources.Build(pal))
            Return root
        End Function

        Private Shared Sub ComputeWindowSize(spec As WindowSpec, scene As ProbeScene, options As ProbeOptions,
                                             ByRef widthUnits As Double, ByRef heightUnits As Double)
            Dim w As Double = spec.DefaultWidth
            Dim h As Double = spec.DefaultHeight
            Dim sizeText As String = If(scene.Size, "default")
            If String.Equals(sizeText, "minimum", StringComparison.OrdinalIgnoreCase) Then
                w = spec.MinWidth
                h = spec.MinHeight
            ElseIf Not String.Equals(sizeText, "default", StringComparison.OrdinalIgnoreCase) Then
                Dim parts As String() = sizeText.Split("x"c, "X"c)
                Dim pw As Double
                Dim ph As Double
                If parts.Length = 2 AndAlso
                   Double.TryParse(parts(0), NumberStyles.Float, CultureInfo.InvariantCulture, pw) AndAlso
                   Double.TryParse(parts(1), NumberStyles.Float, CultureInfo.InvariantCulture, ph) AndAlso
                   pw > 0 AndAlso ph > 0 Then
                    w = pw
                    h = ph
                Else
                    Throw New ArgumentException("Invalid scene size: " & sizeText, NameOf(scene))
                End If
            End If
            Dim f As Double = Math.Max(0.5, scene.Factor)
            widthUnits = Math.Max(100.0, w * f - options.FrameWidth)
            heightUnits = Math.Max(100.0, h * f - options.FrameHeight)
        End Sub

        Private Shared Function FindPage(tree As NavTree, pageId As String) As PageNode
            If tree Is Nothing OrElse String.IsNullOrEmpty(pageId) Then Return Nothing
            For Each p As PageNode In ModelWalk.Pages(tree)
                If String.Equals(p.Id, pageId, StringComparison.Ordinal) Then Return p
            Next
            Return Nothing
        End Function

        Friend Shared Sub DrainDispatcher(priority As DispatcherPriority)
            ProbeTrail.Phase("DrainDispatcher " & priority.ToString())
            Dim frame As New DispatcherFrame()
            Dispatcher.CurrentDispatcher.BeginInvoke(priority, New Action(Sub() frame.Continue = False))
            Dispatcher.PushFrame(frame)
        End Sub

        Private Shared Function FindAllTargets(root As DependencyObject) As List(Of IProbeStateTarget)
            Dim result As New List(Of IProbeStateTarget)()
            If root Is Nothing Then Return result
            Dim q As New Queue(Of DependencyObject)()
            q.Enqueue(root)
            While q.Count > 0
                Dim cur = q.Dequeue()
                Dim target = TryCast(cur, IProbeStateTarget)
                If target IsNot Nothing Then result.Add(target)
                Dim n As Integer = VisualTreeHelper.GetChildrenCount(cur)
                For i As Integer = 0 To n - 1
                    q.Enqueue(VisualTreeHelper.GetChild(cur, i))
                Next
            End While
            Return result
        End Function

        Friend Shared Function FindAllVisuals(Of T As DependencyObject)(root As DependencyObject) As List(Of T)
            Dim result As New List(Of T)()
            If root Is Nothing Then Return result
            Dim q As New Queue(Of DependencyObject)()
            q.Enqueue(root)
            While q.Count > 0
                Dim cur = q.Dequeue()
                Dim typed = TryCast(cur, T)
                If typed IsNot Nothing Then result.Add(typed)
                Dim n As Integer = VisualTreeHelper.GetChildrenCount(cur)
                For i As Integer = 0 To n - 1
                    q.Enqueue(VisualTreeHelper.GetChild(cur, i))
                Next
            End While
            Return result
        End Function

    End Class

End Namespace
