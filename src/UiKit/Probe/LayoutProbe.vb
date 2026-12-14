Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.Windows
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Probe

    ''' <summary>Builds a window or dialog unshown, lays it out at a scene and reports faults F1 - F12.</summary>
    Public NotInheritable Class LayoutProbe

        Private Sub New()
        End Sub

        Public Shared Function Check(spec As WindowSpec, pageId As String, scene As ProbeScene,
                                     host As IKitHost) As IReadOnlyList(Of ProbeFault)
            Dim applicable As Boolean = False
            Return Check(spec, pageId, scene, host, ProbeOptions.Default, applicable)
        End Function

        Public Shared Function CheckDialog(spec As DialogSpec, scene As ProbeScene,
                                           host As IKitHost) As IReadOnlyList(Of ProbeFault)
            Dim applicable As Boolean = False
            Return CheckDialog(spec, scene, host, ProbeOptions.Default, applicable)
        End Function

        Friend Shared Function Check(spec As WindowSpec, pageId As String, scene As ProbeScene, host As IKitHost,
                                     options As ProbeOptions, ByRef applicable As Boolean) As List(Of ProbeFault)
            ArgumentNullException.ThrowIfNull(spec)
            ArgumentNullException.ThrowIfNull(scene)
            ArgumentNullException.ThrowIfNull(host)
            Dim opts As ProbeOptions = If(options, ProbeOptions.Default)
            Dim sceneHost As SceneHost = WrapHost(host, scene)

            Dim tree As NavTree = If(spec.Tree IsNot Nothing, spec.Tree.Invoke(), Nothing)
            If tree IsNot Nothing Then
                Dim drawn As Boolean = False
                For Each entry As NavEntry In ModelWalk.Entries(tree, sceneHost.Parts)
                    If String.Equals(entry.Id, pageId, StringComparison.Ordinal) Then
                        drawn = True
                        Exit For
                    End If
                Next
                If Not drawn Then
                    applicable = False
                    Return New List(Of ProbeFault)()
                End If
            End If

            Try
                Using stage As ProbeStage = ProbeStage.ForPage(spec, pageId, scene, sceneHost, opts)
                    If Not stage.StateApplied Then
                        applicable = False
                        Return New List(Of ProbeFault)()
                    End If
                    applicable = True
                    Return Judge(stage, spec.Id, pageId, opts)
                End Using
            Catch ex As PageRenderException
                applicable = True
                Return New List(Of ProbeFault) From {
                    New ProbeFault(FaultCode.F13, spec.Id, pageId, pageId, ex.Message, scene)}
            End Try
        End Function

        Friend Shared Function CheckDialog(spec As DialogSpec, scene As ProbeScene, host As IKitHost,
                                           options As ProbeOptions, ByRef applicable As Boolean) As List(Of ProbeFault)
            ArgumentNullException.ThrowIfNull(spec)
            ArgumentNullException.ThrowIfNull(scene)
            ArgumentNullException.ThrowIfNull(host)
            Dim opts As ProbeOptions = If(options, ProbeOptions.Default)
            Dim sceneHost As SceneHost = WrapHost(host, scene)

            Using stage As ProbeStage = ProbeStage.ForDialog(spec, scene, sceneHost, opts)
                If Not stage.StateApplied Then
                    applicable = False
                    Return New List(Of ProbeFault)()
                End If
                applicable = True
                Return Judge(stage, "dialog", spec.Id, opts)
            End Using
        End Function

        Friend Shared Function Judge(stage As ProbeStage, windowId As String, pageId As String,
                                     options As ProbeOptions) As List(Of ProbeFault)
            Dim opts As ProbeOptions = If(options, ProbeOptions.Default)
            Dim walk As ProbeWalk = ProbeWalk.Over(stage)
            Dim sink As New ProbeSink(windowId, pageId, stage.Scene)

            ' Geometry rules: F1, F2, F3, F7
            ProbeTrail.Phase("Judge geometry rules")
            GeometryRules.Clipped(walk, sink, opts)
            GeometryRules.CutText(stage, walk, sink, opts)
            GeometryRules.Overlap(walk, sink, opts)
            GeometryRules.Blank(stage, walk, sink, opts)

            ' List rules: F4, F5, F6 + remove F2 on trimming cells of a Details list
            ProbeTrail.Phase("Judge list rules")
            Dim lists = ListRules.ListsOf(walk, stage.Host.Metrics())
            Dim cachedColumns As New Dictionary(Of IProbeList, IReadOnlyList(Of ProbeColumn))()
            ListRules.HorizontalScroll(stage, walk, sink, opts, lists)
            ListRules.CutColumns(stage, walk, sink, opts, lists, cachedColumns)
            ListRules.Stretched(stage, walk, sink, opts, lists)

            If lists.Count > 0 Then
                RemoveTrimCellF2(walk, sink, lists, cachedColumns)
            End If

            ' Interaction & precision rules: F8, F9, F10, F11, F12
            ProbeTrail.Phase("Judge interaction rules")
            InteractionRules.SmallTargets(stage, walk, sink, opts)
            InteractionRules.NoName(walk, sink)
            PrecisionRules.TraceErrors(stage, sink)
            PrecisionRules.OffGrid(stage, walk, sink, opts)
            InteractionRules.FocusOrder(stage, walk, sink, opts)

            If opts.AssertRemeasure Then
                CheckRemeasureStability(stage, walk, sink, opts)
            End If

            Return sink.Faults
        End Function

        Friend Shared Function WrapHost(host As IKitHost, scene As ProbeScene) As SceneHost
            Dim existing = TryCast(host, SceneHost)
            If existing IsNot Nothing Then Return existing
            Dim parts As IInstalledParts
            If String.IsNullOrEmpty(scene.SetId) Then
                parts = If(host.Parts, SceneSets.Parts("sharing"))
            ElseIf SceneSets.IsKnown(scene.SetId) Then
                parts = SceneSets.Parts(scene.SetId)
            ElseIf host.Parts IsNot Nothing AndAlso String.Equals(host.Parts.SetId, scene.SetId, StringComparison.Ordinal) Then
                parts = host.Parts
            Else
                parts = SceneSets.Parts(scene.SetId)
            End If
            Return New SceneHost(host, scene, parts)
        End Function

        Private Shared Sub RemoveTrimCellF2(walk As ProbeWalk, sink As ProbeSink,
                                            lists As List(Of Tuple(Of ProbeElement, IProbeList)),
                                            cachedColumns As Dictionary(Of IProbeList, IReadOnlyList(Of ProbeColumn)))
            Dim elemById As New Dictionary(Of String, ProbeElement)(StringComparer.Ordinal)
            For Each e As ProbeElement In walk.Elements
                If Not elemById.ContainsKey(e.Id) Then elemById(e.Id) = e
            Next
            For i As Integer = sink.Faults.Count - 1 To 0 Step -1
                Dim f = sink.Faults(i)
                If f.Code <> FaultCode.F2 Then Continue For
                Dim pe As ProbeElement = Nothing
                If elemById.TryGetValue(f.ElementId, pe) AndAlso
                   ListRules.IsTrimCell(pe.Element, lists, cachedColumns) Then
                    sink.Faults.RemoveAt(i)
                End If
            Next
        End Sub

        Private Shared Sub CheckRemeasureStability(stage As ProbeStage, firstWalk As ProbeWalk,
                                                   sink As ProbeSink, options As ProbeOptions)
            Dim firstBounds As New Dictionary(Of FrameworkElement, Rect)()
            For Each e As ProbeElement In firstWalk.Elements
                firstBounds(e.Element) = e.Bounds
                e.Element.InvalidateMeasure()
            Next
            stage.Layout()
            Dim secondWalk As ProbeWalk = ProbeWalk.Over(stage)
            Dim t As Double = options.Tolerance
            For Each e As ProbeElement In secondWalk.Elements
                Dim prev As Rect
                If firstBounds.TryGetValue(e.Element, prev) Then
                    If Math.Abs(e.Bounds.X - prev.X) > t OrElse Math.Abs(e.Bounds.Y - prev.Y) > t OrElse
                       Math.Abs(e.Bounds.Width - prev.Width) > t OrElse Math.Abs(e.Bounds.Height - prev.Height) > t Then
                        sink.Add(FaultCode.F11, e, String.Format(CultureInfo.InvariantCulture,
                            "layout not stable on a second pass ({0:0.#},{1:0.#} {2:0.#}x{3:0.#} -> {4:0.#},{5:0.#} {6:0.#}x{7:0.#})",
                            prev.X, prev.Y, prev.Width, prev.Height, e.Bounds.X, e.Bounds.Y, e.Bounds.Width, e.Bounds.Height))
                    End If
                End If
            Next
        End Sub

    End Class

End Namespace
