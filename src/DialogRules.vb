#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Drawing

' The pure half of the dialog layer (ticket 124): everything a modal window, a question and a notification
' DECIDE, with no control, no handle and no Graphics in it - so the decisions can be held by tests and the
' WinForms glue (DialogLayer.vb, Ask_Dialog.vb, Main_Form.Notify.vb) stays thin.
'
' Whole-file "#If Not NETFRAMEWORK": the net48 fallback keeps its system boxes and its "!" prefix (the
' maintenance policy of CLAUDE.md), so nothing here exists there.

''' <summary>How much a message matters. One scale for the status line, the toast and the thumbnail panel -
''' replaces the leading "!" that used to be the only carrier (124 UX-206).</summary>
Friend Enum NotifyLevel
    Info = 0
    Warning = 1
    [Error] = 2
End Enum

''' <summary>A message split into what is said and how much it matters.</summary>
Friend Structure NotifyMessage
    Friend ReadOnly Text As String
    Friend ReadOnly Level As NotifyLevel

    Friend Sub New(text As String, level As NotifyLevel)
        Me.Text = If(text, String.Empty)
        Me.Level = level
    End Sub
End Structure

''' <summary>What a <see cref="NotifyLevel"/> turns into on screen (124 section 3.3). Pure.</summary>
Friend NotInheritable Class NotifyRules

    Private Sub New()
    End Sub

    ''' <summary>The old carrier of "this is a problem": a leading exclamation mark (with or without a space
    ''' after it - both "! Идёт.." and "!Ждите.." exist in the tree).</summary>
    Friend Const LegacyPrefix As Char = "!"c

    ''' <summary>Toast lifetime for a warning, in milliseconds (the spec asks for two to three seconds).</summary>
    Friend Const WarningToastMs As Integer = 2500

    ''' <summary>Toast lifetime for an error, in milliseconds.</summary>
    Friend Const ErrorToastMs As Integer = 3000

    ''' <summary>Splits a status text into its words and its level. A leading "!" is the legacy warning
    ''' marker and is removed (the level carries it now); every other text is information. Never throws on
    ''' Nothing.</summary>
    Friend Shared Function Classify(text As String) As NotifyMessage
        If String.IsNullOrEmpty(text) Then Return New NotifyMessage(String.Empty, NotifyLevel.Info)
        If text(0) <> LegacyPrefix Then Return New NotifyMessage(text, NotifyLevel.Info)
        Dim start As Integer = 1
        While start < text.Length AndAlso text(start) = " "c
            start += 1
        End While
        Return New NotifyMessage(text.Substring(start), NotifyLevel.Warning)
    End Function

    ''' <summary>True for a legacy "problem" text - what the thumbnail panel used to detect by looking at the
    ''' first character.</summary>
    Friend Shared Function IsWarningOrWorse(text As String) As Boolean
        Return Classify(text).Level >= NotifyLevel.Warning
    End Function

    ''' <summary>Whether a message raises a toast over the media. Only a warning or an error, and only when the
    ''' status line cannot be seen (full screen without panels, 124 Q124-3): an information toast per
    ''' navigation would defeat the very mode it speaks in.</summary>
    Friend Shared Function ShouldToast(level As NotifyLevel, statusLineVisible As Boolean) As Boolean
        Return level >= NotifyLevel.Warning AndAlso Not statusLineVisible
    End Function

    ''' <summary>An error that had to be shown as a toast also plays the system "hand" sound - the one signal
    ''' that reaches a person who is looking at a picture rather than at a status line.</summary>
    Friend Shared Function ShouldPlaySound(level As NotifyLevel, toasted As Boolean) As Boolean
        Return toasted AndAlso level = NotifyLevel.Error
    End Function

    ''' <summary>How long a toast stays: zero for information (it is never one).</summary>
    Friend Shared Function ToastMilliseconds(level As NotifyLevel) As Integer
        Select Case level
            Case NotifyLevel.Error : Return ErrorToastMs
            Case NotifyLevel.Warning : Return WarningToastMs
            Case Else : Return 0
        End Select
    End Function

    ''' <summary>The ink a message of this level is written in, on a surface of <paramref name="background"/>.
    ''' Information is the plain foreground. A warning or an error takes the application theme's own role colour
    ''' (124 Q124-2) and is blended towards the foreground until it reads at <paramref name="minimumContrast"/>:
    ''' the status line sits on a colour taken from the picture, so no fixed hue can be trusted on it.</summary>
    Friend Shared Function InkFor(level As NotifyLevel, roleColour As Color, foreground As Color, background As Color,
                                  Optional minimumContrast As Double = 4.5R) As Color
        If level = NotifyLevel.Info Then Return foreground
        Dim candidate As Color = Color.FromArgb(255, roleColour)
        Dim step_Count As Integer = 0
        While ChromeTheme.ContrastRatio(candidate, background) < minimumContrast AndAlso step_Count < 20
            candidate = ChromeTheme.Blend(candidate, foreground, 0.1F)
            step_Count += 1
        End While
        ' On a mid-grey the supplied foreground itself may not reach the floor (white on #808080 is 3.9:1): the
        ' plain black or white that reads better on this surface is the last resort.
        If ChromeTheme.ContrastRatio(candidate, background) < minimumContrast Then
            Dim black As Color = Color.Black
            Dim white As Color = Color.White
            candidate = If(ChromeTheme.ContrastRatio(black, background) >= ChromeTheme.ContrastRatio(white, background), black, white)
        End If
        Return candidate
    End Function

    ''' <summary>The ink for a message of this level on a surface of colour <paramref name="fill"/>, with the
    ''' application theme's own warning and danger roles of the light or the dark table, whichever the surface is
    ''' (a dark surface takes the lightened hues). The result is contrast-checked against the fill
    ''' (<see cref="InkFor"/>); information is the plain foreground.</summary>
    Friend Shared Function InkOnSurface(level As NotifyLevel, fill As Color, foreground As Color) As Color
        If level = NotifyLevel.Info Then Return foreground
        Dim palette As ThemePalette = ThemePalette.ForDark(ChromeTheme.IsDark(fill))
        Dim role As Color = palette.ColorOf(If(level = NotifyLevel.Error, ThemeRole.Danger, ThemeRole.Warning))
        Return InkFor(level, role, foreground, fill)
    End Function

End Class

''' <summary>The face a piece of UI the viewer draws itself (a status footer, a badge, the file HUD) is written in: the
''' script face of the interface language when it needs one (Arabic, Urdu, Hindi, Bengali, Chinese - the pinned
''' Microsoft Sans Serif and the stock "Segoe UI" the paint code asked for cover none of them well), else the face
''' the code always used (124 UX-216). Never for the CONTENT of a file - a text file's own words are not the UI language.</summary>
Friend NotInheritable Class ScriptFonts

    Private Sub New()
    End Sub

    Friend Shared Function Family(fallback As String) As String
        Dim script As String = Localization.FontFamily()
        Return If(String.IsNullOrEmpty(script), fallback, script)
    End Function

End Class

''' <summary>Counts of supported items inside the current folder that are not shown under the active
''' navigation filters (FMSWIN-1066): documents hidden while IncludeDocumentInNavigation is off, and
''' openable archives (.zip/.cbz/.7z/.rar/.cbr) on a plain local folder.</summary>
Friend Structure EmptyFolderHiddenSummary
    Friend ReadOnly HiddenDocumentCount As Integer
    Friend ReadOnly ArchiveCount As Integer
    Friend ReadOnly UnsupportedCount As Integer

    Friend Sub New(hiddenDocumentCount As Integer, archiveCount As Integer, Optional unsupportedCount As Integer = 0)
        Me.HiddenDocumentCount = Math.Max(0, hiddenDocumentCount)
        Me.ArchiveCount = Math.Max(0, archiveCount)
        Me.UnsupportedCount = Math.Max(0, unsupportedCount)
    End Sub

    Friend Shared ReadOnly Property Empty As EmptyFolderHiddenSummary
        Get
            Return New EmptyFolderHiddenSummary(0, 0, 0)
        End Get
    End Property

    Friend ReadOnly Property HasHiddenDocuments As Boolean
        Get
            Return HiddenDocumentCount > 0
        End Get
    End Property

    Friend ReadOnly Property HasArchives As Boolean
        Get
            Return ArchiveCount > 0
        End Get
    End Property

    Friend ReadOnly Property HasUnsupportedFiles As Boolean
        Get
            Return UnsupportedCount > 0
        End Get
    End Property

    Friend ReadOnly Property HasAny As Boolean
        Get
            Return HiddenDocumentCount > 0 OrElse ArchiveCount > 0
        End Get
    End Property
End Structure

''' <summary>What the empty surface says (124 UX-209, FMSWIN-1066): when the folder is genuinely empty, it says
''' so and names F4; when supported documents or archives exist in the folder under the current filters, it names
''' what is hidden and how to open it.</summary>
Friend NotInheritable Class EmptyStateRules

    Private Sub New()
    End Sub

    ''' <summary>The default title and hint for a genuinely empty folder, localized.</summary>
    Friend Shared Function Lines() As String()
        Return Lines(EmptyFolderHiddenSummary.Empty)
    End Function

    ''' <summary>The title and novice-friendly hint lines for an empty surface with optional hidden documents or
    ''' openable archives in the current folder.</summary>
    Friend Shared Function Lines(summary As EmptyFolderHiddenSummary) As String()
        If Not summary.HasAny AndAlso Not summary.HasUnsupportedFiles Then
            Return New String() {Localization.T("Папка пустая"), Localization.T("F4 - открыть файл из другой папки")}
        End If

        Dim result As New List(Of String)(5) From {
            Localization.T("Нет файлов для показа")
        }
        If summary.HasHiddenDocuments Then
            result.Add(Localization.TF(
                "Скрыто настройками документов: {0}. Включите показ документов ниже или откройте файл клавишей F4.",
                summary.HiddenDocumentCount))
        End If
        If summary.HasArchives Then
            result.Add(Localization.TF(
                "Найдено архивов: {0}. Чтобы открыть архив, нажмите правой кнопкой по полю папки и выберите «Открыть архив..» или перетащите архив в окно.",
                summary.ArchiveCount))
        End If
        If summary.HasUnsupportedFiles Then
            result.Add(Localization.TF("Файлов неизвестного типа: {0}", summary.UnsupportedCount))
        End If
        If Not summary.HasHiddenDocuments Then
            result.Add(Localization.T("F4 - открыть файл из другой папки"))
        End If
        Return result.ToArray()
    End Function

    ''' <summary>The status-bar sentence for an empty folder listing: avoids claiming "no files in folder" when
    ''' supported documents or archives are present under current filters.</summary>
    Friend Shared Function StatusText(summary As EmptyFolderHiddenSummary) As String
        If summary.HasAny OrElse summary.HasUnsupportedFiles Then Return Localization.T("Нет файлов для показа")
        Return NotifyRules.Classify(Localization.T("! Нет файлов в папке")).Text
    End Function

    ''' <summary>Status-bar sentence that also avoids claiming "no files in folder" when a remote folder
    ''' contains navigable child subfolders (FMSWIN-1503).</summary>
    Friend Shared Function StatusText(summary As EmptyFolderHiddenSummary, remoteSubfolderCount As Integer) As String
        If remoteSubfolderCount > 0 Then Return Localization.TF("Подпапок: {0}", remoteSubfolderCount)
        Return StatusText(summary)
    End Function

    ''' <summary>Counts non-junk entries that are excluded from <paramref name="visibleExtensions"/> either because
    ''' <paramref name="includeDocumentsInNavigation"/> is off (matching <paramref name="documentExtensions"/>) or
    ''' because they are openable archives (when <paramref name="includeArchives"/> is True).</summary>
    Friend Shared Function CountHidden(fileNames As IEnumerable(Of String),
                                       visibleExtensions As ISet(Of String),
                                       documentExtensions As ISet(Of String),
                                       includeDocumentsInNavigation As Boolean,
                                       includeArchives As Boolean) As EmptyFolderHiddenSummary
        If fileNames Is Nothing Then Return EmptyFolderHiddenSummary.Empty

        Dim hiddenDocs As Integer = 0
        Dim archives As Integer = 0
        Dim unsupported As Integer = 0
        Dim checkDocs As Boolean = Not includeDocumentsInNavigation AndAlso
                                   documentExtensions IsNot Nothing AndAlso
                                   documentExtensions.Count > 0

        For Each name As String In fileNames
            If String.IsNullOrEmpty(name) OrElse MediaBrowsing.IsJunk(name) Then Continue For
            Dim ext As String = MediaKindClassifier.ExtensionOf(name)
            If ext.Length > 0 AndAlso visibleExtensions IsNot Nothing AndAlso visibleExtensions.Contains(ext) Then Continue For
            If checkDocs AndAlso ext.Length > 0 AndAlso documentExtensions.Contains(ext) Then
                hiddenDocs += 1
            ElseIf includeArchives AndAlso ext.Length > 0 AndAlso ArchiveEntryFilter.Openable_Extensions.Contains(ext) Then
                archives += 1
            Else
                unsupported += 1
            End If
        Next

        Return New EmptyFolderHiddenSummary(hiddenDocs, archives, unsupported)
    End Function

End Class

''' <summary>Pure placement for the empty-surface text block and action buttons (FMSWIN-1066): centres one or two
''' buttons under the hint text in reading order (LTR or RTL), and stacks them vertically when the surface is too
''' narrow for one row.</summary>
Friend NotInheritable Class EmptyStateActionLayout

    Private Sub New()
    End Sub

    Friend Structure Result
        Friend ReadOnly TextTop As Integer
        Friend ReadOnly ButtonBounds As Rectangle()
        Friend ReadOnly FooterLinkBounds As Rectangle

        Friend Sub New(textTop As Integer, buttonBounds As Rectangle())
            Me.New(textTop, buttonBounds, Rectangle.Empty)
        End Sub

        Friend Sub New(textTop As Integer, buttonBounds As Rectangle(), footerLinkBounds As Rectangle)
            Me.TextTop = textTop
            Me.ButtonBounds = buttonBounds
            Me.FooterLinkBounds = footerLinkBounds
        End Sub
    End Structure

    Friend Shared Function Arrange(area As Rectangle, textHeight As Integer, buttonSizes As IList(Of Size),
                                   textToButtonsGap As Integer, buttonGap As Integer, rtl As Boolean) As Result
        Return Arrange(area, textHeight, buttonSizes, textToButtonsGap, buttonGap, rtl, Size.Empty, 0)
    End Function

    Friend Shared Function Arrange(area As Rectangle, textHeight As Integer, buttonSizes As IList(Of Size),
                                   textToButtonsGap As Integer, buttonGap As Integer, rtl As Boolean,
                                   footerLinkSize As Size, buttonsToLinkGap As Integer) As Result
        Dim count As Integer = If(buttonSizes Is Nothing, 0, buttonSizes.Count)
        Dim hasLink As Boolean = footerLinkSize.Width > 0 AndAlso footerLinkSize.Height > 0
        If count = 0 AndAlso Not hasLink Then
            Dim topOnly As Integer = area.Top + Math.Max(0, (area.Height - textHeight) \ 2)
            Return New Result(topOnly, Array.Empty(Of Rectangle)(), Rectangle.Empty)
        End If

        Dim linkW As Integer = If(hasLink, Math.Max(0, Math.Min(footerLinkSize.Width, area.Width)), 0)
        Dim linkH As Integer = If(hasLink, Math.Max(0, footerLinkSize.Height), 0)

        Dim clamped() As Size = Array.Empty(Of Size)()
        Dim rowWidth As Integer = 0
        Dim rowHeight As Integer = 0
        Dim singleRow As Boolean = True
        Dim buttonsTotalHeight As Integer = 0

        If count > 0 Then
            ReDim clamped(count - 1)
            For i As Integer = 0 To count - 1
                Dim w As Integer = Math.Max(0, Math.Min(buttonSizes(i).Width, area.Width))
                Dim h As Integer = Math.Max(0, buttonSizes(i).Height)
                clamped(i) = New Size(w, h)
                rowWidth += w
                If i > 0 Then rowWidth += buttonGap
                If h > rowHeight Then rowHeight = h
            Next

            singleRow = (count = 1) OrElse (rowWidth <= area.Width)
            If singleRow Then
                buttonsTotalHeight = rowHeight
            Else
                For i As Integer = 0 To count - 1
                    buttonsTotalHeight += clamped(i).Height
                    If i > 0 Then buttonsTotalHeight += buttonGap
                Next
            End If
        End If

        Dim gapAboveButtons As Integer = If(count > 0 AndAlso textHeight > 0, textToButtonsGap, 0)
        Dim gapAboveLink As Integer = If(hasLink AndAlso (textHeight > 0 OrElse count > 0), buttonsToLinkGap, 0)
        Dim totalHeight As Integer = textHeight + gapAboveButtons + buttonsTotalHeight + gapAboveLink + linkH
        Dim blockTop As Integer = area.Top + Math.Max(0, (area.Height - totalHeight) \ 2)
        Dim buttonsTop As Integer = blockTop + textHeight + gapAboveButtons
        Dim bounds() As Rectangle = Array.Empty(Of Rectangle)()

        If count > 0 Then
            ReDim bounds(count - 1)
            If singleRow Then
                Dim x As Integer = area.Left + Math.Max(0, (area.Width - rowWidth) \ 2)
                If rtl AndAlso count > 1 Then
                    For i As Integer = count - 1 To 0 Step -1
                        Dim y As Integer = buttonsTop + (rowHeight - clamped(i).Height) \ 2
                        bounds(i) = New Rectangle(x, y, clamped(i).Width, clamped(i).Height)
                        x += clamped(i).Width + buttonGap
                    Next
                Else
                    For i As Integer = 0 To count - 1
                        Dim y As Integer = buttonsTop + (rowHeight - clamped(i).Height) \ 2
                        bounds(i) = New Rectangle(x, y, clamped(i).Width, clamped(i).Height)
                        x += clamped(i).Width + buttonGap
                    Next
                End If
            Else
                Dim y As Integer = buttonsTop
                For i As Integer = 0 To count - 1
                    Dim x As Integer = area.Left + Math.Max(0, (area.Width - clamped(i).Width) \ 2)
                    bounds(i) = New Rectangle(x, y, clamped(i).Width, clamped(i).Height)
                    y += clamped(i).Height + buttonGap
                Next
            End If
        End If

        Dim linkTop As Integer = buttonsTop + buttonsTotalHeight + gapAboveLink
        Dim footerBounds As Rectangle = If(hasLink,
                                           New Rectangle(area.Left + Math.Max(0, (area.Width - linkW) \ 2), linkTop, linkW, linkH),
                                           Rectangle.Empty)
        Return New Result(blockTop, bounds, footerBounds)
    End Function

End Class

''' <summary>Where a window opened by the viewer goes. Pure arithmetic over rectangles.</summary>
Friend NotInheritable Class DialogPlacement

    Private Sub New()
    End Sub

    ''' <summary>The top-left of a window of <paramref name="size"/> centred on <paramref name="anchor"/> (the
    ''' viewer), kept entirely inside <paramref name="workArea"/> (the viewer's monitor). A window larger than
    ''' the area is pinned to its start corner.</summary>
    Friend Shared Function CenterOn(size As Size, anchor As Rectangle, workArea As Rectangle) As Point
        Dim x As Integer = anchor.Left + (anchor.Width - size.Width) \ 2
        Dim y As Integer = anchor.Top + (anchor.Height - size.Height) \ 2
        x = Math.Min(x, workArea.Right - size.Width)
        y = Math.Min(y, workArea.Bottom - size.Height)
        x = Math.Max(x, workArea.Left)
        y = Math.Max(y, workArea.Top)
        Return New Point(x, y)
    End Function

    ''' <summary>Where a toast sits over the media: centred horizontally, its bottom edge <paramref name="bottomMargin"/>
    ''' above the media area's bottom (low enough not to cover the picture's subject, high enough to clear the
    ''' status strip's reveal zone), and never outside the media area - a toast larger than the area is cut to it.</summary>
    Friend Shared Function ToastBounds(media As Rectangle, size As Size, bottomMargin As Integer) As Rectangle
        Dim w As Integer = Math.Min(size.Width, media.Width)
        Dim h As Integer = Math.Min(size.Height, media.Height)
        Dim x As Integer = media.Left + (media.Width - w) \ 2
        Dim y As Integer = Math.Max(media.Top, media.Bottom - bottomMargin - h)
        Return New Rectangle(x, y, w, h)
    End Function

    ''' <summary>The size of a window capped to its monitor's working area.</summary>
    Friend Shared Function Capped(size As Size, workArea As Rectangle) As Size
        Return New Size(Math.Min(size.Width, workArea.Width), Math.Min(size.Height, workArea.Height))
    End Function

    ''' <summary>L0361 rule S6 (1): a window's declared MINIMUM size capped at <see cref="FormScale.MinimumShareOfWorkArea"/>
    ''' (90 %) of the working area, so a minimum never takes the whole monitor. The window's own size is still capped at the
    ''' whole area by <see cref="Capped"/>. An unknown area (a side of 0 or less) leaves that side as declared.</summary>
    Friend Shared Function CappedMinimum(minimum As Size, workArea As Rectangle) As Size
        Dim w As Integer = FormScale.ShareOfLength(workArea.Width, FormScale.MinimumShareOfWorkArea)
        Dim h As Integer = FormScale.ShareOfLength(workArea.Height, FormScale.MinimumShareOfWorkArea)
        Return New Size(If(w > 0, Math.Min(minimum.Width, w), minimum.Width),
                        If(h > 0, Math.Min(minimum.Height, h), minimum.Height))
    End Function

End Class

Friend NotInheritable Class NotifyToastLayout
    Friend Const LogicalPadding As Integer = 14
    Friend Const LogicalAccentWidth As Integer = 4

    Private Sub New()
    End Sub

    Friend Shared Function Measure(text As String, mediaBounds As Rectangle, dpiScale As Single,
                                   measureText As Func(Of String, Integer, Size)) As Rectangle
        Return Measure(text, mediaBounds, Function(logical) UiScale.Px(logical, dpiScale), measureText)
    End Function

    Friend Shared Function Measure(text As String, mediaBounds As Rectangle, toPixels As Func(Of Integer, Integer),
                                   measureText As Func(Of String, Integer, Size)) As Rectangle
        Dim pad As Integer = toPixels(LogicalPadding)
        Dim bar As Integer = toPixels(LogicalAccentWidth)
        Dim margin As Integer = toPixels(24)
        Dim maxWidth As Integer = Math.Max(toPixels(160), Math.Min(toPixels(560), mediaBounds.Width - 2 * margin))
        Dim textBox As Size = measureText(text, maxWidth - 2 * pad - bar)
        Dim cardSize As New Size(textBox.Width + 2 * pad + bar, textBox.Height + 2 * pad)
        Return DialogPlacement.ToastBounds(mediaBounds, cardSize, toPixels(64))
    End Function
End Class

''' <summary>Makes a hand-authored absolute layout survive a longer caption (124 UX-203): a label that
''' wrapped onto a second line needs room, so everything below it moves down by exactly that much; a button
''' whose caption outgrew it widens towards the start edge of the row, pushing its neighbours aside. Pure
''' arithmetic over rectangles, so the rules are held without a window.</summary>
Friend NotInheritable Class DialogReflow

    Private Sub New()
    End Sub

    ''' <summary>New bounds for every item after the ones that need more height have grown. An item needing
    ''' no more than it has is only moved. The shift of an item is the largest total growth along any chain of
    ''' items above it (an item is "above" when its bottom edge is at or over this one's top), so two labels
    ''' growing side by side push what is under them once, not twice.</summary>
    ''' <param name="bounds">Current bounds, in the order of the controls.</param>
    ''' <param name="neededHeights">The height each item needs, or 0 for "as it is".</param>
    ''' <param name="clientGrowth">How much taller the client area has to become so nothing falls off the bottom.</param>
    Friend Shared Function GrowVertical(bounds As IList(Of Rectangle), neededHeights As IList(Of Integer), ByRef clientGrowth As Integer) As Rectangle()
        Dim count As Integer = bounds.Count
        Dim result(count - 1) As Rectangle
        Dim delta(count - 1) As Integer
        Dim shift(count - 1) As Integer
        For i As Integer = 0 To count - 1
            Dim need As Integer = If(i < neededHeights.Count, neededHeights(i), 0)
            delta(i) = If(need > bounds(i).Height, need - bounds(i).Height, 0)
        Next

        Dim order As New List(Of Integer)()
        For i As Integer = 0 To count - 1
            order.Add(i)
        Next
        order.Sort(Function(a, b) bounds(a).Top.CompareTo(bounds(b).Top))

        For Each j As Integer In order
            Dim best As Integer = 0
            For Each i As Integer In order
                If i = j Then Continue For
                If bounds(i).Top >= bounds(j).Top Then Continue For
                If bounds(i).Bottom <= bounds(j).Top Then best = Math.Max(best, shift(i) + delta(i))
            Next
            shift(j) = best
        Next

        Dim oldBottom As Integer = Integer.MinValue
        Dim newBottom As Integer = Integer.MinValue
        For i As Integer = 0 To count - 1
            Dim r As Rectangle = bounds(i)
            result(i) = New Rectangle(r.Left, r.Top + shift(i), r.Width, r.Height + delta(i))
            oldBottom = Math.Max(oldBottom, r.Bottom)
            newBottom = Math.Max(newBottom, result(i).Bottom)
        Next
        clientGrowth = If(count = 0, 0, Math.Max(0, newBottom - oldBottom))
        Return result
    End Function

    ''' <summary>Widens every item that needs more width towards the left (the start edge of a row of
    ''' right-aligned buttons keeps its right edge), then moves any neighbour in the same row that the wider one
    ''' now covers further left by the overlap, cascading, with <paramref name="gap"/> between them. Items on
    ''' other rows are untouched.</summary>
    ''' <param name="neededWidths">The width each item needs, or 0 for "as it is".</param>
    Friend Shared Function GrowTowardsStart(bounds As IList(Of Rectangle), neededWidths As IList(Of Integer), gap As Integer) As Rectangle()
        Dim count As Integer = bounds.Count
        Dim result(count - 1) As Rectangle
        For i As Integer = 0 To count - 1
            Dim r As Rectangle = bounds(i)
            Dim need As Integer = If(i < neededWidths.Count, neededWidths(i), 0)
            If need > r.Width Then
                result(i) = New Rectangle(r.Right - need, r.Top, need, r.Height)
            Else
                result(i) = r
            End If
        Next
        ' Right to left: whoever is covered by the item to its right gives way.
        Dim order As New List(Of Integer)()
        For i As Integer = 0 To count - 1
            order.Add(i)
        Next
        order.Sort(Function(a, b) result(b).Right.CompareTo(result(a).Right))
        For Each i As Integer In order
            For Each j As Integer In order
                If i = j Then Continue For
                If result(j).Right > result(i).Right Then Continue For
                If result(j).Bottom <= result(i).Top OrElse result(j).Top >= result(i).Bottom Then Continue For
                If result(j).Right + gap > result(i).Left AndAlso result(j).Left < result(i).Left Then
                    Dim overlap As Integer = result(j).Right + gap - result(i).Left
                    result(j) = New Rectangle(result(j).Left - overlap, result(j).Top, result(j).Width, result(j).Height)
                End If
            Next
        Next
        Return result
    End Function

    ''' <summary>The mirror of <see cref="GrowTowardsStart"/> for a row that starts at the left edge: an item that
    ''' needs more width keeps its left edge and grows to the right, and the neighbours it now covers move right.
    ''' Done by reflecting the row, so the two cannot disagree.</summary>
    Friend Shared Function GrowTowardsEnd(bounds As IList(Of Rectangle), neededWidths As IList(Of Integer), gap As Integer) As Rectangle()
        Dim mirrored As New List(Of Rectangle)()
        For Each r As Rectangle In bounds
            mirrored.Add(New Rectangle(-r.Right, r.Top, r.Width, r.Height))
        Next
        Dim grown As Rectangle() = GrowTowardsStart(mirrored, neededWidths, gap)
        Dim result(grown.Length - 1) As Rectangle
        For i As Integer = 0 To grown.Length - 1
            result(i) = New Rectangle(-grown(i).Right, grown(i).Top, grown(i).Width, grown(i).Height)
        Next
        Return result
    End Function

End Class

''' <summary>The Settings window's header: one row of square icon tools (search, expand all, collapse all)
''' on the END side of the header and the title block in the room that is left. Pure arithmetic, held by tests.</summary>
Friend NotInheritable Class SettingsHeaderRules

    Private Sub New()
    End Sub

    ''' <summary>Left edge of each of <paramref name="count"/> tools, in reading order (the first tool is the one
    ''' the eye meets first: leftmost in a left-to-right window, rightmost in a right-to-left one). The group sits
    ''' <paramref name="edge"/> from the END side - right, or left under RTL - and never starts before 0.</summary>
    Friend Shared Function ToolLefts(headerWidth As Integer, count As Integer, side As Integer, gap As Integer, edge As Integer, rtl As Boolean) As Integer()
        Dim lefts(Math.Max(0, count) - 1) As Integer
        Dim groupWidth As Integer = ToolsWidth(count, side, gap)
        Dim groupLeft As Integer = If(rtl, edge, Math.Max(0, headerWidth - groupWidth - edge))
        For index As Integer = 0 To count - 1
            lefts(index) = groupLeft + If(rtl, groupWidth - side - index * (side + gap), index * (side + gap))
        Next
        Return lefts
    End Function

    Friend Shared Function ToolsWidth(count As Integer, side As Integer, gap As Integer) As Integer
        Return Math.Max(0, count) * side + Math.Max(0, count - 1) * gap
    End Function

    ''' <summary>The horizontal extent (left, width) the title and subtitle may use: from the start margin to the
    ''' tools, or - under RTL - from the tools to the right margin. At least one pixel wide whatever the window.</summary>
    Friend Shared Function TitleSpan(headerWidth As Integer, count As Integer, side As Integer, gap As Integer, edge As Integer,
                                     startMargin As Integer, toolGap As Integer, rtl As Boolean) As Integer()
        Dim groupWidth As Integer = ToolsWidth(count, side, gap)
        Dim groupLeft As Integer = If(rtl, edge, Math.Max(0, headerWidth - groupWidth - edge))
        Dim left As Integer = If(rtl, groupLeft + groupWidth + toolGap, startMargin)
        Dim right As Integer = If(rtl, headerWidth - startMargin, groupLeft - toolGap)
        Return New Integer() {left, Math.Max(1, right - left)}
    End Function

End Class

''' <summary>One navigable child subfolder entry shown on the viewer's remote folder surface (FMSWIN-1503).</summary>
Friend NotInheritable Class RemoteFolderSurfaceItem
    Friend Sub New(name As String, fullPath As String)
        Me.Name = If(name, String.Empty)
        Me.FullPath = If(fullPath, String.Empty)
    End Sub

    Friend ReadOnly Property Name As String
    Friend ReadOnly Property FullPath As String
End Class

''' <summary>Snapshot of what the viewer's media surface shows for an active remote resource folder (FMSWIN-1503).</summary>
Friend NotInheritable Class RemoteFolderSurfaceModel
    Friend Shared ReadOnly None As New RemoteFolderSurfaceModel(
        isRemote:=False,
        contentKind:=RemoteFolderContentKind.Empty,
        breadcrumb:=String.Empty,
        fileCount:=0,
        subfolders:=Array.Empty(Of RemoteFolderSurfaceItem)(),
        parentPath:=Nothing,
        includedSubfolders:=False,
        subfolderCapReached:=False,
        isHeld:=False)

    Friend Sub New(isRemote As Boolean,
                   contentKind As RemoteFolderContentKind,
                   breadcrumb As String,
                   fileCount As Integer,
                   subfolders As IReadOnlyList(Of RemoteFolderSurfaceItem),
                   parentPath As String,
                   includedSubfolders As Boolean,
                   subfolderCapReached As Boolean,
                   isHeld As Boolean)
        Me.IsRemote = isRemote
        Me.ContentKind = contentKind
        Me.Breadcrumb = If(breadcrumb, String.Empty)
        Me.FileCount = Math.Max(0, fileCount)
        Me.Subfolders = If(subfolders, Array.Empty(Of RemoteFolderSurfaceItem)())
        Me.ParentPath = If(parentPath, String.Empty)
        Me.IncludedSubfolders = includedSubfolders
        Me.SubfolderCapReached = subfolderCapReached
        Me.IsHeld = isHeld
    End Sub

    Friend ReadOnly Property IsRemote As Boolean
    Friend ReadOnly Property ContentKind As RemoteFolderContentKind
    Friend ReadOnly Property Breadcrumb As String
    Friend ReadOnly Property FileCount As Integer
    Friend ReadOnly Property Subfolders As IReadOnlyList(Of RemoteFolderSurfaceItem)
    Friend ReadOnly Property ParentPath As String
    Friend ReadOnly Property IncludedSubfolders As Boolean
    Friend ReadOnly Property SubfolderCapReached As Boolean
    Friend ReadOnly Property IsHeld As Boolean

    Friend ReadOnly Property HasSubfolders As Boolean
        Get
            Return Subfolders.Count > 0
        End Get
    End Property

    Friend ReadOnly Property CanGoUp As Boolean
        Get
            Return IsRemote AndAlso Not String.IsNullOrEmpty(ParentPath)
        End Get
    End Property

    Friend ReadOnly Property ShowIncludeSubfoldersAction As Boolean
        Get
            Return IsRemote AndAlso (HasSubfolders OrElse IncludedSubfolders)
        End Get
    End Property
End Class

''' <summary>Pure text and classification rules for the viewer's remote folder surface (FMSWIN-1503).</summary>
Friend NotInheritable Class RemoteFolderSurfaceRules

    Private Sub New()
    End Sub

    Friend Shared Function BuildModel(session As ResourceSession, fileCount As Integer, isHeld As Boolean) As RemoteFolderSurfaceModel
        If session Is Nothing OrElse session.Resource Is Nothing OrElse session.Provider Is Nothing Then
            Return RemoteFolderSurfaceModel.None
        End If
        Dim currentDir As String = If(String.IsNullOrEmpty(session.CurrentDirectory), session.Resource.RootPath, session.CurrentDirectory)
        Dim breadcrumb As String = RemotePeerBrowserModel.FormatBreadcrumb(
            session.Resource.ExchangeDeviceName,
            session.Resource.DisplayName,
            session.Provider.Kind,
            session.Resource.RootPath,
            currentDir)
        Dim parent As String = RemotePeerBrowserModel.ParentPath(session.Provider.Kind, session.Resource.RootPath, currentDir)
        Dim items As New List(Of RemoteFolderSurfaceItem)()
        If session.Subdirectories IsNot Nothing Then
            For Each entry As ResourceEntry In session.Subdirectories
                If entry Is Nothing OrElse String.IsNullOrEmpty(entry.Name) OrElse String.IsNullOrEmpty(entry.FullPath) Then Continue For
                items.Add(New RemoteFolderSurfaceItem(entry.Name, entry.FullPath))
            Next
        End If
        Dim kind As RemoteFolderContentKind = RemotePeerBrowserModel.Classify(fileCount, items.Count)
        Return New RemoteFolderSurfaceModel(
            isRemote:=True,
            contentKind:=kind,
            breadcrumb:=breadcrumb,
            fileCount:=fileCount,
            subfolders:=items,
            parentPath:=parent,
            includedSubfolders:=session.IncludedSubfolders,
            subfolderCapReached:=session.SubfolderCapReached,
            isHeld:=isHeld)
    End Function

    Friend Shared Function SurfaceLines(model As RemoteFolderSurfaceModel, hiddenSummary As EmptyFolderHiddenSummary) As String()
        If model Is Nothing OrElse Not model.IsRemote Then Return EmptyStateRules.Lines(hiddenSummary)

        Dim lines As New List(Of String)(4)
        Dim displayBreadcrumb As String = If(model.Breadcrumb.Length > 0, Localization.LtrValue(model.Breadcrumb), String.Empty)

        If model.FileCount > 0 Then
            If displayBreadcrumb.Length > 0 Then lines.Add(displayBreadcrumb)
            lines.Add(Localization.TF("Файлов: {0}", model.FileCount))
            If hiddenSummary.HasHiddenDocuments Then
                lines.Add(Localization.TF(
                    "Скрыто настройками документов: {0}. Включите показ документов ниже или откройте файл клавишей F4.",
                    hiddenSummary.HiddenDocumentCount))
            End If
            If hiddenSummary.HasUnsupportedFiles Then
                lines.Add(Localization.TF("Файлов неизвестного типа: {0}", hiddenSummary.UnsupportedCount))
            End If
            lines.Add(Localization.T("Щёлкните здесь или нажмите пробел, чтобы показать первый файл"))
            If model.HasSubfolders Then
                lines.Add(Localization.TF("Подпапок: {0}. Выберите папку ниже, чтобы открыть её.", model.Subfolders.Count))
            End If
            Return lines.ToArray()
        End If

        If model.HasSubfolders Then
            If displayBreadcrumb.Length > 0 Then lines.Add(displayBreadcrumb)
            If model.IncludedSubfolders Then
                lines.Add(Localization.TF("В папке и проверенных подпапках нет файлов для показа. Выберите подпапку ниже ({0}).", model.Subfolders.Count))
            Else
                lines.Add(Localization.TF("В этой папке нет файлов, но есть подпапки: {0}. Выберите папку ниже.", model.Subfolders.Count))
            End If
            If hiddenSummary.HasHiddenDocuments Then
                lines.Add(Localization.TF(
                    "Скрыто настройками документов: {0}. Включите показ документов ниже или откройте файл клавишей F4.",
                    hiddenSummary.HiddenDocumentCount))
            End If
            If hiddenSummary.HasUnsupportedFiles Then
                lines.Add(Localization.TF("Файлов неизвестного типа: {0}", hiddenSummary.UnsupportedCount))
            End If
            Return lines.ToArray()
        End If

        If displayBreadcrumb.Length > 0 Then lines.Add(displayBreadcrumb)
        lines.AddRange(EmptyStateRules.Lines(hiddenSummary))
        Return lines.ToArray()
    End Function

    Friend Shared Function IncludeSubfoldersCaption(included As Boolean) As String
        If included Then Return Localization.T("Только эта папка")
        Return Localization.T("Показать файлы из подпапок")
    End Function

    Friend Shared Function TruncationStatusText(session As ResourceSession) As String
        If session Is Nothing Then Return String.Empty
        Dim sftp As SftpProvider = TryCast(session.Provider, SftpProvider)
        If sftp IsNot Nothing AndAlso sftp.WasTruncated AndAlso sftp.WasTruncatedByTimeout Then
            Return Localization.TF("Сервер перестал отвечать - показано {0} записей", session.Entries.Count)
        End If
        If session.IncludedSubfolders AndAlso session.SubfolderCapReached Then
            Return Localization.TF("Показаны файлы из подпапок с ограничением ({0}). Откройте нужную подпапку для полного списка", session.Entries.Count)
        End If
        If sftp IsNot Nothing AndAlso sftp.WasTruncated Then
            Return Localization.TF("Показаны первые {0} записей", session.Entries.Count.ToString())
        End If
        If session.Provider IsNot Nothing AndAlso session.Provider.Kind = ResourceKind.Drive Then
            Return ExchangeResourceText.OpenedViaDrive(If(session.Resource?.DisplayName, String.Empty))
        End If
        Return String.Empty
    End Function

    Friend Shared Function NavigationFailureText(folderName As String, failure As ResourceFailure) As String
        Dim reason As String = ResourceMessages.ForFailure(failure)
        If String.IsNullOrWhiteSpace(folderName) Then Return reason
        Return Localization.TF("«{0}»: {1}", folderName, reason)
    End Function

End Class

''' <summary>Pure layout for the remote folder header text, action buttons, and bounded scrollable subfolder grid (FMSWIN-1503).</summary>
Friend NotInheritable Class RemoteFolderSurfaceLayout

    Friend Const LogicalTileMinWidth As Integer = 150
    Friend Const LogicalTileMaxWidth As Integer = 280
    Friend Const LogicalTileHeight As Integer = 40
    Friend Const LogicalPanelMaxWidth As Integer = 860

    Private Sub New()
    End Sub

    Friend Structure Result
        Friend ReadOnly TextTop As Integer
        Friend ReadOnly ActionButtonBounds As Rectangle()
        Friend ReadOnly SubfolderPanelBounds As Rectangle
        Friend ReadOnly Columns As Integer
        Friend ReadOnly TileWidth As Integer
        Friend ReadOnly TileHeight As Integer
        Friend ReadOnly NeedsScroll As Boolean

        Friend Sub New(textTop As Integer,
                       actionButtonBounds As Rectangle(),
                       subfolderPanelBounds As Rectangle,
                       columns As Integer,
                       tileWidth As Integer,
                       tileHeight As Integer,
                       needsScroll As Boolean)
            Me.TextTop = textTop
            Me.ActionButtonBounds = If(actionButtonBounds, Array.Empty(Of Rectangle)())
            Me.SubfolderPanelBounds = subfolderPanelBounds
            Me.Columns = Math.Max(0, columns)
            Me.TileWidth = Math.Max(0, tileWidth)
            Me.TileHeight = Math.Max(0, tileHeight)
            Me.NeedsScroll = needsScroll
        End Sub
    End Structure

    Friend Shared Function Arrange(area As Rectangle,
                                   textHeight As Integer,
                                   actionButtonSizes As IList(Of Size),
                                   subfolderCount As Integer,
                                   textToActionsGap As Integer,
                                   actionsToFoldersGap As Integer,
                                   buttonGap As Integer,
                                   tileMinWidth As Integer,
                                   tileMaxWidth As Integer,
                                   tileHeight As Integer,
                                   panelMaxWidth As Integer,
                                   scrollbarWidth As Integer,
                                   rtl As Boolean) As Result
        If subfolderCount <= 0 Then
            Dim baseLayout As EmptyStateActionLayout.Result = EmptyStateActionLayout.Arrange(
                area, textHeight, actionButtonSizes, textToActionsGap, buttonGap, rtl)
            Return New Result(baseLayout.TextTop, baseLayout.ButtonBounds, Rectangle.Empty, 0, 0, 0, False)
        End If

        Dim safeTextHeight As Integer = Math.Max(0, textHeight)
        Dim safeButtonGap As Integer = Math.Max(0, buttonGap)
        Dim safeTileMin As Integer = Math.Max(1, tileMinWidth)
        Dim safeTileMax As Integer = Math.Max(safeTileMin, tileMaxWidth)
        Dim safeTileHeight As Integer = Math.Max(1, tileHeight)
        Dim safeScrollbar As Integer = Math.Max(0, scrollbarWidth)

        Dim actionMeasure As EmptyStateActionLayout.Result = EmptyStateActionLayout.Arrange(
            New Rectangle(area.Left, 0, area.Width, 0), 0, actionButtonSizes, 0, safeButtonGap, rtl)
        Dim actionMinTop As Integer = Integer.MaxValue
        Dim actionMaxBottom As Integer = 0
        For i As Integer = 0 To actionMeasure.ButtonBounds.Length - 1
            Dim r As Rectangle = actionMeasure.ButtonBounds(i)
            If r.Top < actionMinTop Then actionMinTop = r.Top
            If r.Bottom > actionMaxBottom Then actionMaxBottom = r.Bottom
        Next
        If actionMeasure.ButtonBounds.Length = 0 Then actionMinTop = 0
        Dim actionHeight As Integer = Math.Max(0, actionMaxBottom - actionMinTop)

        Dim gapTextToNext As Integer = If(safeTextHeight > 0, Math.Max(0, textToActionsGap), 0)
        Dim gapActionsToFolders As Integer = If(actionHeight > 0, Math.Max(0, actionsToFoldersGap), 0)
        Dim reservedAbove As Integer = safeTextHeight + gapTextToNext + actionHeight + gapActionsToFolders
        Dim maxPanelHeight As Integer = Math.Max(0, area.Height - reservedAbove)

        Dim panelWidth As Integer = Math.Max(1, Math.Min(area.Width, Math.Max(1, panelMaxWidth)))
        Dim cols As Integer = 1
        Dim tileWidth As Integer = Math.Max(1, Math.Min(safeTileMax, panelWidth - 2 * safeButtonGap))
        Dim contentHeight As Integer = 0
        ComputeGrid(panelWidth, subfolderCount, safeTileMin, safeTileMax, safeTileHeight, safeButtonGap, cols, tileWidth, contentHeight)

        Dim needsScroll As Boolean = contentHeight > maxPanelHeight
        If needsScroll Then
            Dim usableWidth As Integer = Math.Max(1, panelWidth - safeScrollbar)
            ComputeGrid(usableWidth, subfolderCount, safeTileMin, safeTileMax, safeTileHeight, safeButtonGap, cols, tileWidth, contentHeight)
        End If

        Dim panelHeight As Integer = Math.Min(contentHeight, maxPanelHeight)
        Dim totalHeight As Integer = reservedAbove + panelHeight
        Dim blockTop As Integer = area.Top + Math.Max(0, (area.Height - totalHeight) \ 2)
        Dim actionsTop As Integer = blockTop + safeTextHeight + gapTextToNext

        Dim shiftedButtons(actionMeasure.ButtonBounds.Length - 1) As Rectangle
        For i As Integer = 0 To actionMeasure.ButtonBounds.Length - 1
            Dim r As Rectangle = actionMeasure.ButtonBounds(i)
            shiftedButtons(i) = New Rectangle(r.Left, actionsTop + (r.Top - actionMinTop), r.Width, r.Height)
        Next

        Dim panelLeft As Integer = area.Left + Math.Max(0, (area.Width - panelWidth) \ 2)
        Dim panelTop As Integer = blockTop + reservedAbove
        Dim panelBounds As New Rectangle(panelLeft, panelTop, panelWidth, panelHeight)

        Return New Result(blockTop, shiftedButtons, panelBounds, cols, tileWidth, safeTileHeight, needsScroll)
    End Function

    Private Shared Sub ComputeGrid(availableWidth As Integer,
                                   subfolderCount As Integer,
                                   tileMinWidth As Integer,
                                   tileMaxWidth As Integer,
                                   tileHeight As Integer,
                                   buttonGap As Integer,
                                   ByRef cols As Integer,
                                   ByRef tileWidth As Integer,
                                   ByRef contentHeight As Integer)
        Dim innerWidth As Integer = Math.Max(1, availableWidth - buttonGap)
        Dim stepWidth As Integer = Math.Max(1, tileMinWidth + buttonGap)
        Dim fitCols As Integer = Math.Max(1, innerWidth \ stepWidth)
        cols = Math.Min(subfolderCount, fitCols)

        Dim rawTileWidth As Integer = (innerWidth - cols * buttonGap) \ cols
        tileWidth = Math.Max(1, Math.Min(tileMaxWidth, Math.Max(tileMinWidth, rawTileWidth)))
        If cols = 1 AndAlso rawTileWidth < tileMinWidth Then
            tileWidth = Math.Max(1, rawTileWidth)
        End If

        Dim rows As Integer = (subfolderCount + cols - 1) \ cols
        contentHeight = rows * tileHeight + (rows + 1) * buttonGap
    End Sub

End Class
#End If
