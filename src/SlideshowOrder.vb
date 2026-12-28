Option Strict On

Imports System.Collections.Generic

''' <summary>
''' "Which file does the slideshow show next", as pure arithmetic (audit 048, A-04).
'''
''' The shuffle-without-repeats order used to be honoured only when the slideshow STARTED
''' and by the "random file" button; every timer tick went through a separate branch that
''' always drew plain random with repeats - the same file twice in a row included - so the
''' option the user picked did nothing after the first slide. One function for every caller
''' is what keeps the two from drifting apart again.
'''
''' Both builds compile it; only the mainline ever asks for the shuffle cycle (the setting
''' is a .NET 10 preference), so the x86 viewer keeps its plain random.
''' </summary>
Public NotInheritable Class ShuffleCycle

    Private queue As New Queue(Of Integer)()
    Private cycle_Total As Integer

    ''' <summary>Forgets the current cycle - a new list starts a new one.</summary>
    Public Sub Reset()
        queue.Clear()
        cycle_Total = 0
    End Sub

    ''' <summary>
    ''' The next index of a cycle that visits every index of a list of <paramref name="total"/>
    ''' exactly once before any repeats. A new cycle never starts with
    ''' <paramref name="current"/>, so the seam between two cycles never shows the same file
    ''' twice in a row. A changed list size starts a new cycle.
    ''' </summary>
    Public Function NextIndex(total As Integer, current As Integer, rng As Random) As Integer
        If total <= 1 Then Return 0
        If cycle_Total <> total OrElse queue.Count = 0 Then
            Dim values As New List(Of Integer)(total)
            For i As Integer = 0 To total - 1
                If i <> current Then values.Add(i)
            Next
            For i As Integer = values.Count - 1 To 1 Step -1
                Dim j As Integer = rng.Next(i + 1)
                Dim swap As Integer = values(i)
                values(i) = values(j)
                values(j) = swap
            Next
            If values.Count = 0 Then values.Add(0)
            queue = New Queue(Of Integer)(values)
            cycle_Total = total
        End If
        Return queue.Dequeue()
    End Function

End Class

Public Module SlideshowOrder

    ''' <summary>
    ''' The index the slideshow moves to from <paramref name="current"/>.
    ''' Sequential wraps round to the first file; random draws with repeats; the shuffle
    ''' cycle draws without repeats (<see cref="ShuffleCycle"/>).
    ''' </summary>
    Public Function NextIndex(is_Random As Boolean, is_Shuffle_Cycle As Boolean,
                              total As Integer, current As Integer,
                              rng As Random, cycle As ShuffleCycle) As Integer
        If total <= 0 Then Return 0
        If Not is_Random Then
            Dim following As Integer = current + 1
            If following < 0 OrElse following > total - 1 Then following = 0
            Return following
        End If
        If is_Shuffle_Cycle AndAlso cycle IsNot Nothing Then Return cycle.NextIndex(total, current, rng)
        Return RandomExcluding(total, current, rng)
    End Function

    ''' <summary>
    ''' MEDIA-VIEWER rule 2: a random pick that never lands on <paramref name="excluded"/>
    ''' (the file on screen) when another file exists. An excluded index outside the list
    ''' (nothing shown yet) excludes nothing.
    ''' </summary>
    Public Function RandomExcluding(total As Integer, excluded As Integer, rng As Random) As Integer
        If total <= 1 Then Return 0
        If excluded < 0 OrElse excluded >= total Then Return rng.Next(0, total)
        Dim pick As Integer = rng.Next(0, total - 1)
        If pick >= excluded Then pick += 1
        Return pick
    End Function

End Module

''' <summary>Action resolved for a click on one of the modern toolbar slideshow toggle buttons (FMSWIN-1062).</summary>
Public Enum SlideshowToolbarClickAction
    StopSlideshow = 0
    StartOrdered = 1
    StartRandom = 2
End Enum

''' <summary>
''' Pure state, click-resolution and tooltip-key rules for the modern floating toolbar's two
''' slideshow toggles (<c>btn_Slideshow</c> and <c>btn_Random_Slideshow</c>, FMSWIN-1062).
''' </summary>
Public Module SlideshowToolbarRules

    Public Const OrderedStartTooltipKey As String = "Слайд-шоу (S) - нажмите для запуска, ещё раз или Esc для остановки; повторное S ускоряет в 2 раза"
    Public Const OrderedStopTooltipKey As String = "Остановить слайд-шоу (клик или Esc); клавиша S ускоряет в 2 раза"
    Public Const RandomStartTooltipKey As String = "Случайное слайд-шоу (I, F5) - нажмите для запуска, ещё раз или Esc для остановки; повторное I/F5 ускоряет в 2 раза"
    Public Const RandomStopTooltipKey As String = "Остановить случайное слайд-шоу (клик или Esc); клавиша I/F5 ускоряет в 2 раза"

    ''' <summary>Whether the ordered slideshow toggle is highlighted: active slideshow in ordered mode.</summary>
    Public Function IsOrderedToggleChecked(isSlideshowRunning As Boolean, isRandomMode As Boolean) As Boolean
        Return isSlideshowRunning AndAlso Not isRandomMode
    End Function

    ''' <summary>Whether the random slideshow toggle is highlighted: active slideshow in random mode.</summary>
    Public Function IsRandomToggleChecked(isSlideshowRunning As Boolean, isRandomMode As Boolean) As Boolean
        Return isSlideshowRunning AndAlso isRandomMode
    End Function

    ''' <summary>
    ''' Resolves a click on a slideshow toolbar toggle.
    ''' Clicking the active toggle stops the slideshow cleanly on the current item; clicking an inactive
    ''' toggle starts (or switches to) that mode at the configured base interval. When the user's slideshow
    ''' order preference maps the ordered button to random mode, clicking either button while random mode
    ''' runs stops the slideshow rather than restarting it.
    ''' </summary>
    Public Function ResolveToolbarClick(clickedRandomButton As Boolean,
                                        isSlideshowRunning As Boolean,
                                        isRandomMode As Boolean,
                                        orderedUsesRandomPreference As Boolean) As SlideshowToolbarClickAction
        Dim targetRandom As Boolean = clickedRandomButton OrElse orderedUsesRandomPreference
        If isSlideshowRunning AndAlso isRandomMode = targetRandom Then
            Return SlideshowToolbarClickAction.StopSlideshow
        End If
        Return If(targetRandom, SlideshowToolbarClickAction.StartRandom, SlideshowToolbarClickAction.StartOrdered)
    End Function

    ''' <summary>Returns the registered localization key for a slideshow toolbar toggle's hover tooltip.</summary>
    Public Function TooltipKey(isRandomButton As Boolean, isActiveToggle As Boolean) As String
        If isRandomButton Then
            Return If(isActiveToggle, RandomStopTooltipKey, RandomStartTooltipKey)
        End If
        Return If(isActiveToggle, OrderedStopTooltipKey, OrderedStartTooltipKey)
    End Function

End Module
