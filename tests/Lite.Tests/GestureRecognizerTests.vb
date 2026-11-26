Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.Windows.Forms
Imports fmsl.Gestures
Imports Xunit

Public Class GestureRecognizerTests

    <Fact>
    Public Sub VectorToDirection_AllFourQuadrants_Correct()
        Assert.Equal(GestureDirection.Right, GestureRecognizer.VectorToDirection(50, 0))
        Assert.Equal(GestureDirection.Left, GestureRecognizer.VectorToDirection(-50, 0))
        Assert.Equal(GestureDirection.Up, GestureRecognizer.VectorToDirection(0, -50))
        Assert.Equal(GestureDirection.Down, GestureRecognizer.VectorToDirection(0, 50))

        ' Diagonals (boundary tests)
        Assert.Equal(GestureDirection.Right, GestureRecognizer.VectorToDirection(50, 10))
        Assert.Equal(GestureDirection.Right, GestureRecognizer.VectorToDirection(50, -10))
        Assert.Equal(GestureDirection.Down, GestureRecognizer.VectorToDirection(10, 50))
        Assert.Equal(GestureDirection.Up, GestureRecognizer.VectorToDirection(10, -50))
        Assert.Equal(GestureDirection.Left, GestureRecognizer.VectorToDirection(-50, 10))
    End Sub

    <Fact>
    Public Sub SingleStep_SwipeRight_Recognized()
        Dim recognizer As New GestureRecognizer With {.MinDistance = 25, .TriggerButton = MouseButtons.Right}
        recognizer.OnMouseDown(MouseButtons.Right, New Point(100, 100))

        Dim code As String = String.Empty
        Dim moved = recognizer.OnMouseMove(New Point(140, 100), code)

        Assert.True(moved)
        Assert.Equal("R", code)
        Assert.True(recognizer.IsActive)

        Dim finalCode As String = String.Empty
        Dim completed = recognizer.OnMouseUp(MouseButtons.Right, New Point(140, 100), finalCode)

        Assert.True(completed)
        Assert.Equal("R", finalCode)
        Assert.False(recognizer.IsActive)
    End Sub

    <Fact>
    Public Sub SingleStep_SwipeLeft_Recognized()
        Dim recognizer As New GestureRecognizer With {.MinDistance = 25, .TriggerButton = MouseButtons.Right}
        recognizer.OnMouseDown(MouseButtons.Right, New Point(100, 100))

        Dim code As String = String.Empty
        Dim moved = recognizer.OnMouseMove(New Point(60, 100), code)

        Assert.True(moved)
        Assert.Equal("L", code)

        Dim finalCode As String = String.Empty
        Dim completed = recognizer.OnMouseUp(MouseButtons.Right, New Point(60, 100), finalCode)

        Assert.True(completed)
        Assert.Equal("L", finalCode)
    End Sub

    <Fact>
    Public Sub TwoStep_LeftUp_DefaultFullscreen_Recognized()
        Dim recognizer As New GestureRecognizer With {.MinDistance = 25, .TriggerButton = MouseButtons.Right}
        recognizer.OnMouseDown(MouseButtons.Right, New Point(100, 100))

        ' Step 1: Move left by 40px
        Dim code As String = String.Empty
        recognizer.OnMouseMove(New Point(60, 100), code)
        Assert.Equal("L", code)

        ' Step 2: Move up by 40px from (60, 100) -> (60, 60)
        recognizer.OnMouseMove(New Point(60, 60), code)
        Assert.Equal("LU", code)

        Dim finalCode As String = String.Empty
        Dim completed = recognizer.OnMouseUp(MouseButtons.Right, New Point(60, 60), finalCode)

        Assert.True(completed)
        Assert.Equal("LU", finalCode)
    End Sub

    <Fact>
    Public Sub SmallMovement_BelowThreshold_IsNotGesture()
        Dim recognizer As New GestureRecognizer With {.MinDistance = 25, .TriggerButton = MouseButtons.Right}
        recognizer.OnMouseDown(MouseButtons.Right, New Point(100, 100))

        ' Move only 10px (below threshold 25)
        Dim code As String = String.Empty
        Dim moved = recognizer.OnMouseMove(New Point(108, 106), code)

        Assert.False(moved)
        Assert.Equal(String.Empty, code)
        Assert.False(recognizer.IsActive)

        Dim finalCode As String = String.Empty
        Dim completed = recognizer.OnMouseUp(MouseButtons.Right, New Point(108, 106), finalCode)

        ' Not a gesture -> normal click can proceed
        Assert.False(completed)
        Assert.Equal(String.Empty, finalCode)
    End Sub

    <Fact>
    Public Sub WrongButton_Ignored()
        Dim recognizer As New GestureRecognizer With {.MinDistance = 25, .TriggerButton = MouseButtons.Right}
        ' Left click when RMB is trigger
        recognizer.OnMouseDown(MouseButtons.Left, New Point(100, 100))
        Assert.False(recognizer.IsTracking)

        Dim code As String = String.Empty
        Dim moved = recognizer.OnMouseMove(New Point(200, 100), code)
        Assert.False(moved)
        Assert.Equal(String.Empty, code)
    End Sub

    <Fact>
    Public Sub Cancel_ResetsState()
        Dim recognizer As New GestureRecognizer With {.MinDistance = 25, .TriggerButton = MouseButtons.Right}
        recognizer.OnMouseDown(MouseButtons.Right, New Point(100, 100))

        Dim code As String = String.Empty
        recognizer.OnMouseMove(New Point(150, 100), code)
        Assert.True(recognizer.IsActive)

        recognizer.Cancel()
        Assert.False(recognizer.IsActive)
        Assert.False(recognizer.IsTracking)

        Dim finalCode As String = String.Empty
        Dim completed = recognizer.OnMouseUp(MouseButtons.Right, New Point(150, 100), finalCode)
        Assert.False(completed)
    End Sub

    <Fact>
    Public Sub DefaultBindings_ContainLeftUpAsToggleFullScreen()
        Dim bindings = GestureActionCatalog.GetDefaultBindings()
        Assert.True(bindings.ContainsKey("LU"))
        Assert.Equal("ToggleFullScreen", bindings("LU"))
        Assert.Equal("NextFile", bindings("R"))
        Assert.Equal("PreviousFile", bindings("L"))
    End Sub

    <Fact>
    Public Sub MouseGesture_FromCode_ParsesCorrectly()
        Dim g = MouseGesture.FromCode("LU")
        Assert.NotNull(g)
        Assert.Equal(GestureDirection.Left, g.Step1)
        Assert.Equal(GestureDirection.Up, g.Step2)
        Assert.Equal("LU", g.Code)
        Assert.Equal("← ↑", g.Glyph)
        Assert.Equal("Влево-Вверх", g.DisplayName)
    End Sub

End Class

#If Not NETFRAMEWORK Then
''' <summary>What a user sees of a gesture (FMSWIN-0386): the catalog titles and the direction names go through the
''' string layer, and the Russian source text stays what <c>DisplayName</c> and <c>Title</c> hold (they are the keys).</summary>
<Collection("LocalizationState")>
Public Class GestureLocalizationTests

    Private Shared Function HasCyrillic(text As String) As Boolean
        Return System.Text.RegularExpressions.Regex.IsMatch(text, "[Ѐ-ӿ]")
    End Function

    <Theory>
    <InlineData("en")>
    <InlineData("de")>
    <InlineData("it")>
    <InlineData("es")>
    <InlineData("fr")>
    <InlineData("pt")>
    <InlineData("ar")>
    <InlineData("hi")>
    <InlineData("bn")>
    <InlineData("ur")>
    <InlineData("zh")>
    Public Sub Every_action_title_and_direction_name_is_translated(code As String)
        Dim saved As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = code
            For Each spec As GestureActionSpec In GestureActionCatalog.AllActions()
                Dim shown As String = GestureActionCatalog.GetActionTitle(spec.Id)
                Assert.False(String.IsNullOrWhiteSpace(shown), spec.Id & " has no title in " & code)
                Assert.False(HasCyrillic(shown), spec.Id & " is not translated into " & code & ": " & shown)
            Next
            For Each gesture As MouseGesture In MouseGesture.StandardGestures()
                Assert.False(HasCyrillic(gesture.LocalizedDisplayName), gesture.Code & " is not translated into " & code)
                Assert.False(HasCyrillic(gesture.ToString()), gesture.Code & " reads Russian in " & code)
            Next
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

    <Fact>
    Public Sub The_russian_source_text_is_what_the_keys_are()
        Dim saved As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "ru"
            Assert.Equal("Развернуть во весь экран / Оконный режим", GestureActionCatalog.GetActionTitle("ToggleFullScreen"))
            Dim g As MouseGesture = MouseGesture.FromCode("LU")
            Assert.Equal("Влево-Вверх", g.DisplayName)
            Assert.Equal("Влево-Вверх", g.LocalizedDisplayName)
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

    <Fact>
    Public Sub A_two_step_gesture_joins_the_translated_names_with_a_hyphen()
        Dim saved As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "en"
            Assert.Equal("Left-Up", MouseGesture.FromCode("LU").LocalizedDisplayName)
            Assert.Equal("Right", MouseGesture.FromCode("R").LocalizedDisplayName)
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

    <Fact>
    Public Sub An_unknown_action_id_is_shown_as_it_is()
        Assert.Equal("NoSuchAction", GestureActionCatalog.GetActionTitle("NoSuchAction"))
    End Sub

End Class
#End If
