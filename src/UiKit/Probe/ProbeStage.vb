Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.Runtime.CompilerServices
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Documents
Imports System.Windows.Markup
Imports System.Windows.Media
Imports System.Windows.Threading
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Dialogs
Imports Fms.UiKit.Host
Imports Fms.UiKit.Lists
Imports Fms.UiKit.Model
Imports Fms.UiKit.Rows
Imports Fms.UiKit.Shell
Imports Fms.UiKit.Theme

Namespace Probe

    Friend Interface IProbeStateTarget
        Function ApplyProbeState(state As String) As Boolean
    End Interface

    ''' <summary>One unshown layout of one page or dialog at one scene.</summary>
    Friend NotInheritable Class ProbeStage
        Implements IDisposable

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
                    contentSpec = targetPage.Content.Invoke()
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

                Dim root As Border = BuildRoot(bodyEl, host, scene, widthUnits, heightUnits)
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

        Friend Shared Function ForDialog(spec As DialogSpec, scene As ProbeScene,
                                         host As SceneHost, options As ProbeOptions) As ProbeStage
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
                Dim bodyEl As FrameworkElement = TryCast(dlg.Content, FrameworkElement)
                dlg.Content = Nothing
                If bodyEl Is Nothing Then
                    bodyEl = KitDialogs.BuildBody(spec, host)
                End If

                Dim m As KitMetrics = host.Metrics()
                Dim targetW As Double = If(Not Double.IsNaN(dlg.Width) AndAlso dlg.Width > 0, dlg.Width, KitDialog.TargetWidth(spec.Width, m))
                Dim targetH As Double
                If Not Double.IsNaN(dlg.Height) AndAlso dlg.Height > 0 Then
                    targetH = dlg.Height
                Else
                    Dim tempRoot As Border = BuildRoot(bodyEl, host, scene, targetW, Double.NaN)
                    VisualTreeHelper.SetRootDpi(tempRoot, New DpiScale(scene.Dpi, scene.Dpi))
                    tempRoot.Measure(New Size(targetW, Double.PositiveInfinity))
                    targetH = Math.Max(120.0, Math.Ceiling(tempRoot.DesiredSize.Height))
                    tempRoot.Child = Nothing
                End If

                Dim root As Border = BuildRoot(bodyEl, host, scene, targetW, targetH)
                Dim stage As New ProbeStage(root, bodyEl, bodyEl, host, scene, targetW, targetH,
                                            stateApplied:=True, trace:=trace, window:=dlg,
                                            prevMaskSecrets:=prevMask, windowId:="dialog", pageId:=spec.Id,
                                            isDialog:=True, contentSpec:=Nothing)

                stage.Layout()
                stage.WaitForLists()
                stage.Layout()

                Dim state As String = If(scene.State, "default")
                Dim applied As Boolean = ApplyDialogState(stage, state, opts)
                If applied AndAlso Not String.Equals(state, "default", StringComparison.Ordinal) Then
                    stage.WaitForLists()
                    stage.Layout()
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
                        dlg.Close()
                    Catch
                    End Try
                End If
                Throw
            End Try
        End Function

        Friend Sub Layout()
            Dim dpiScale As New DpiScale(Scene.Dpi, Scene.Dpi)
            VisualTreeHelper.SetRootDpi(Root, dpiScale)
            Dim sz As New Size(WidthUnits, HeightUnits)
            Root.Width = WidthUnits
            Root.Height = HeightUnits
            Root.Measure(sz)
            Root.Arrange(New Rect(0.0, 0.0, sz.Width, sz.Height))
            Root.UpdateLayout()
            DrainDispatcher(DispatcherPriority.Loaded)
            ' Re-apply target DPI after templates expand so newly created visuals use Scene.Dpi, not host monitor DPI
            VisualTreeHelper.SetRootDpi(Root, dpiScale)
            InvalidateMeasureTree(Root)
            Root.Measure(sz)
            Root.Arrange(New Rect(0.0, 0.0, sz.Width, sz.Height))
            Root.UpdateLayout()
        End Sub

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
                    _window.Close()
                Catch
                End Try
            End If
            Trace.Dispose()
            HandOverView.MaskSecrets = _prevMaskSecrets
        End Sub

        Private Sub WaitForLists()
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
                        sc.Prepare?.Invoke(stage.PageBody)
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
                                          widthUnits As Double, heightUnits As Double) As Border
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
