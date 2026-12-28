Imports System.Windows
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Shell

    ''' <summary>Rules of the shell that need no visual. Every member is a pure function.</summary>
    Friend NotInheritable Class ShellRules

        Private Sub New()
        End Sub

        ''' <summary>Shell: "&lt;pageCaption&gt; - &lt;title&gt;", or title alone while no page is open. SinglePage: title.
        ''' Canvas: "&lt;detail&gt; - &lt;title&gt;", or title alone while detail is Nothing or empty. (G20)</summary>
        Friend Shared Function ComposeTitle(kind As WindowKind, pageCaption As String,
                                            detail As String, title As String) As String
            Dim baseTitle As String = If(PlainCaption(title), "")
            Select Case kind
                Case WindowKind.Shell
                    Dim pageText As String = PlainCaption(pageCaption)
                    If String.IsNullOrEmpty(pageText) Then Return baseTitle
                    If String.IsNullOrEmpty(baseTitle) Then Return pageText
                    Return pageText & " - " & baseTitle
                Case WindowKind.Canvas
                    If String.IsNullOrEmpty(detail) Then Return baseTitle
                    If String.IsNullOrEmpty(baseTitle) Then Return detail
                    Return detail & " - " & baseTitle
                Case Else
                    Return baseTitle
            End Select
        End Function

        ''' <summary>A caption without its access marker: "&amp;x" -> "x", "&amp;&amp;" -> "&amp;". Nothing gives Nothing.</summary>
        Friend Shared Function PlainCaption(caption As String) As String
            If caption Is Nothing Then Return Nothing
            Return KitText.PlainText(caption)
        End Function

        ''' <summary>The page to open. Order: requested, remembered, firstPage, the first of drawn. Each
        ''' candidate goes through aliases (at most four hops) and is taken only when drawn holds it.
        ''' Nothing when drawn is empty.</summary>
        Friend Shared Function ResolvePage(requested As String, remembered As String, firstPage As String,
                                           drawn As IReadOnlyList(Of String),
                                           aliases As IReadOnlyDictionary(Of String, String)) As String
            If drawn Is Nothing OrElse drawn.Count = 0 Then Return Nothing

            Dim drawnSet As New HashSet(Of String)(StringComparer.Ordinal)
            For Each id As String In drawn
                If Not String.IsNullOrEmpty(id) Then drawnSet.Add(id)
            Next
            If drawnSet.Count = 0 Then Return Nothing

            Dim candidates As String() = {requested, remembered, firstPage}
            For Each candidate As String In candidates
                If String.IsNullOrEmpty(candidate) Then Continue For
                Dim mapped As String = [Alias](candidate, aliases)
                If Not String.IsNullOrEmpty(mapped) AndAlso drawnSet.Contains(mapped) Then
                    Return mapped
                End If
            Next

            Return drawn(0)
        End Function

        ''' <summary>One id through aliases (at most four hops); the id itself when aliases is Nothing or has no entry.</summary>
        Friend Shared Function [Alias](id As String, aliases As IReadOnlyDictionary(Of String, String)) As String
            If String.IsNullOrEmpty(id) OrElse aliases Is Nothing OrElse aliases.Count = 0 Then Return id
            Dim current As String = id
            For hop As Integer = 1 To 4
                Dim nextId As String = Nothing
                If Not aliases.TryGetValue(current, nextId) OrElse String.IsNullOrEmpty(nextId) Then
                    Exit For
                End If
                current = nextId
            Next
            Return current
        End Function

        Friend Const DefaultDrawerBreakpoint As Double = 720.0
        Friend Const DefaultPageMinUnits As Double = 480.0
        Friend Const RailHandleUnits As Double = 6.0
        Friend Const RailStepUnits As Double = 16.0
        Friend Const RailBigStepUnits As Double = 64.0

        Friend Shared Function IsNarrowForDrawer(width As Double, metrics As KitMetrics) As Boolean
            Dim bp As Double = If(metrics IsNot Nothing AndAlso metrics.DrawerBreakpoint > 0.0, metrics.DrawerBreakpoint, DefaultDrawerBreakpoint)
            Return width > 0.0 AndAlso width < bp
        End Function

        ''' <summary>widestRow = 0 -> RailDefaultWidth; else Ceiling(widestRow) clamped to RailMinWidth .. RailMaxWidth.
        ''' RailMaxWidth limits only this derived width (SETTINGS-NAVIGATION 2.9 section 2 rule 8).</summary>
        Friend Shared Function RailWidth(widestRow As Double, metrics As KitMetrics) As Double
            If metrics Is Nothing Then Throw New ArgumentNullException(NameOf(metrics))
            If widestRow <= 0.0 Then Return metrics.RailDefaultWidth
            Dim ceiled As Double = Math.Ceiling(widestRow)
            If ceiled < metrics.RailMinWidth Then Return metrics.RailMinWidth
            If ceiled > metrics.RailMaxWidth Then Return metrics.RailMaxWidth
            Return ceiled
        End Function

        ''' <summary>Widest rail a window allows: the page keeps its narrow-layout minimum and the rail never exceeds
        ''' half of the window (SETTINGS-NAVIGATION 2.9 section 2 rule 8).</summary>
        Friend Shared Function MaxRailWidth(windowWidth As Double, metrics As KitMetrics) As Double
            Dim f As Double = Math.Max(0.5, If(metrics IsNot Nothing, metrics.Factor, 1.0))
            Return Math.Min(windowWidth - DefaultPageMinUnits * f, windowWidth * 0.5)
        End Function

        ''' <summary>Clamps a rail width into [minWidth, max(minWidth, maxWidth)]; non-finite values yield minWidth.</summary>
        Friend Shared Function ClampRailWidth(width As Double, minWidth As Double, maxWidth As Double) As Double
            If Double.IsNaN(width) OrElse Double.IsInfinity(width) Then Return minWidth
            Dim hi As Double = Math.Max(minWidth, maxWidth)
            Return Math.Max(minWidth, Math.Min(hi, width))
        End Function

        ''' <summary>Effective shown rail width: derived width when no user choice is stored or the window is in
        ''' narrow drawer mode; otherwise the user's logical units scaled by Factor and clamped to
        ''' [RailMinWidth, MaxRailWidth]. An unmeasured window (width &lt;= 0) keeps the choice above RailMinWidth
        ''' until the first layout measures the window.</summary>
        Friend Shared Function EffectiveRailWidth(userUnits As Integer, derivedWidth As Double,
                                                  windowWidth As Double, metrics As KitMetrics) As Double
            If metrics Is Nothing Then Throw New ArgumentNullException(NameOf(metrics))
            If userUnits <= 0 Then Return derivedWidth
            Dim f As Double = Math.Max(0.5, metrics.Factor)
            If windowWidth <= 0.0 Then Return Math.Max(metrics.RailMinWidth, userUnits * f)
            If IsNarrowForDrawer(windowWidth, metrics) Then Return derivedWidth
            Return ClampRailWidth(userUnits * f, metrics.RailMinWidth, MaxRailWidth(windowWidth, metrics))
        End Function

        ''' <summary>Converts a requested shown rail width into clamped logical units (&gt;= 1) for persistence.</summary>
        Friend Shared Function RailWidthToUnits(shownWidth As Double, windowWidth As Double, metrics As KitMetrics) As Integer
            If metrics Is Nothing Then Throw New ArgumentNullException(NameOf(metrics))
            Dim f As Double = Math.Max(0.5, metrics.Factor)
            Dim clamped As Double = If(windowWidth > 0.0,
                                       ClampRailWidth(shownWidth, metrics.RailMinWidth, MaxRailWidth(windowWidth, metrics)),
                                       ClampRailWidth(shownWidth, metrics.RailMinWidth, Double.MaxValue))
            Return Math.Max(1, CInt(Math.Round(clamped / f)))
        End Function

        ''' <summary>Units, each axis alone: Default times factor; cut to 90 % of the work area; then raised to
        ''' Min times factor when that minimum fits inside the whole work area. Rounded down to a whole unit.</summary>
        Friend Shared Function DefaultSize(spec As WindowSpec, factor As Double,
                                           workArea As Size) As Size
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            Dim f As Double = If(factor > 0.0, factor, 1.0)
            Dim w As Double = ClampAxis(spec.DefaultWidth * f, spec.MinWidth * f, workArea.Width)
            Dim h As Double = ClampAxis(spec.DefaultHeight * f, spec.MinHeight * f, workArea.Height)
            Return New Size(w, h)
        End Function

        Private Shared Function ClampAxis(desired As Double, minVal As Double, work As Double) As Double
            Dim result As Double = desired
            If work > 0.0 Then
                Dim ninety As Double = work * 0.9
                If result > ninety Then result = ninety
                If result < minVal AndAlso minVal <= work Then
                    result = minVal
                End If
            ElseIf result < minVal Then
                result = minVal
            End If
            Return Math.Floor(Math.Max(0.0, result))
        End Function

        ''' <summary>Clamps a window's logical minimum size to the monitor's logical work area so
        ''' WM_GETMINMAXINFO never overrides DefaultSize or WindowPlacer.ClampToWorkArea (FMSWIN-1257).
        ''' When a scaled minimum fits inside whole units of the work area, it is kept as-is; otherwise
        ''' it is cut to 90 % of the work area (matching DefaultSize).</summary>
        Friend Shared Function ClampMinSize(spec As WindowSpec, factor As Double,
                                            workArea As Size) As Size
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            Dim f As Double = Math.Max(0.5, factor)
            Dim w As Double = ClampMinAxis(spec.MinWidth * f, workArea.Width)
            Dim h As Double = ClampMinAxis(spec.MinHeight * f, workArea.Height)
            Return New Size(w, h)
        End Function

        Friend Shared Function ClampMinAxis(desiredMin As Double, work As Double) As Double
            Dim cleanMin As Double = If(Double.IsNaN(desiredMin) OrElse Double.IsInfinity(desiredMin) OrElse desiredMin < 0.0, 0.0, desiredMin)
            If Double.IsNaN(work) OrElse Double.IsInfinity(work) OrElse work <= 0.0 Then
                Return cleanMin
            End If
            Dim wholeWork As Double = Math.Floor(work)
            If cleanMin <= wholeWork Then
                Return cleanMin
            End If
            Return Math.Floor(work * 0.9)
        End Function

    End Class

End Namespace
