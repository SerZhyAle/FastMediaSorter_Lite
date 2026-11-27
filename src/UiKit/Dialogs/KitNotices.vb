Imports System.Windows
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell

Namespace Dialogs

    ''' <summary>Entry point for D9 non-activating notices (toast, consent strip, on-top chip).</summary>
    Public NotInheritable Class KitNotices

        Private Shared ReadOnly _open As New List(Of FloatingNotice)()

        Private Sub New()
        End Sub

        ''' <summary>Shows the notice without activating it. Disposing the result removes it. UI thread only.</summary>
        Public Shared Function Show(spec As NoticeSpec) As IDisposable
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            If spec.Commands IsNot Nothing AndAlso spec.Commands.Length > 2 Then
                Throw New ArgumentException("NoticeSpec supports at most two commands.", NameOf(spec))
            End If

            Dim host = KitApp.Host
            Dim notice = Build(spec, host)
            _open.Add(notice)
            PositionNotice(notice, host)
            notice.Show()
            If spec.Kind <> NoticeKind.Chip Then
                Restack(host)
            End If
            Return notice
        End Function

        Friend Shared ReadOnly Property Open As IReadOnlyList(Of FloatingNotice)
            Get
                Return _open.ToArray()
            End Get
        End Property

        Friend Shared Function Build(spec As NoticeSpec, host As IKitHost) As FloatingNotice
            Return New FloatingNotice(spec, host)
        End Function

        ''' <summary>The content a FloatingNotice hosts, attached to no window: the fixture page "notices" of
        ''' slice 04-U lays it out and captures it.</summary>
        Friend Shared Function BuildBody(spec As NoticeSpec, host As IKitHost) As FrameworkElement
            Return FloatingNotice.BuildBodyCore(spec, host, Nothing, Nothing, Nothing).Item1
        End Function

        Friend Shared Sub RemoveOpen(notice As FloatingNotice)
            If notice Is Nothing Then Return
            If _open.Remove(notice) AndAlso notice.Spec.Kind <> NoticeKind.Chip Then
                Restack(KitApp.Host)
            End If
        End Sub

        Private Shared Sub PositionNotice(notice As FloatingNotice, host As IKitHost)
            Dim workArea As Rect = SystemParameters.WorkArea
            Dim m = If(host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            Dim margin As Double = 16.0 * m.Factor
            Dim rtl As Boolean = If(host?.IsRightToLeft, False)

            Dim body = TryCast(notice.Content, FrameworkElement)
            Dim sz As Size = Size.Empty
            If body IsNot Nothing Then
                body.Measure(New Size(Double.PositiveInfinity, Double.PositiveInfinity))
                sz = body.DesiredSize
            End If

            If notice.Spec.Kind = NoticeKind.Chip Then
                Dim placed As Rect
                Dim stored = If(Not String.IsNullOrEmpty(notice.Spec.PlacementKey) AndAlso host IsNot Nothing,
                                host.LoadPlacement(notice.Spec.PlacementKey), Nothing)
                If stored IsNot Nothing AndAlso Not stored.IsEmpty Then
                    placed = NoticePlacement.Clamp(New Rect(stored.Left, stored.Top,
                                                            Math.Max(sz.Width, stored.Width),
                                                            Math.Max(sz.Height, stored.Height)),
                                                   New Rect() {workArea})
                Else
                    placed = NoticePlacement.ChipDefault(workArea, sz, rtl, margin)
                End If
                notice.Left = placed.Left
                notice.Top = placed.Top
            Else
                Restack(host)
            End If
        End Sub

        Private Shared Sub Restack(host As IKitHost)
            Dim stacked As New List(Of FloatingNotice)()
            For i As Integer = _open.Count - 1 To 0 Step -1
                If _open(i).Spec.Kind <> NoticeKind.Chip Then
                    stacked.Add(_open(i))
                End If
            Next
            If stacked.Count = 0 Then Return

            Dim m = If(host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            Dim gap As Double = 8.0 * m.Factor
            Dim margin As Double = 16.0 * m.Factor
            Dim rtl As Boolean = If(host?.IsRightToLeft, False)
            Dim sizes As New List(Of Size)(stacked.Count)
            For Each n As FloatingNotice In stacked
                If n.ActualWidth > 0 AndAlso n.ActualHeight > 0 Then
                    sizes.Add(New Size(n.ActualWidth, n.ActualHeight))
                Else
                    n.Measure(New Size(Double.PositiveInfinity, Double.PositiveInfinity))
                    sizes.Add(n.DesiredSize)
                End If
            Next

            Dim rects = NoticePlacement.Stack(SystemParameters.WorkArea, sizes, rtl, gap, margin)
            For i As Integer = 0 To stacked.Count - 1
                stacked(i).Left = rects(i).Left
                stacked(i).Top = rects(i).Top
            Next
        End Sub

    End Class

End Namespace
