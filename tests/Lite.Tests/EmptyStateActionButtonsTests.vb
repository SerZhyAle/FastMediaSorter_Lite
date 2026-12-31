#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Runtime.ExceptionServices
Imports System.Threading
Imports System.Windows.Forms
Imports Xunit

''' <summary>
''' Regression tests for FMSWIN-1484 (FMSWIN-1460 stack overflow on startup):
''' empty-state action buttons must be stored in their fields before <c>Controls.Add</c>
''' fires <c>ControlAdded</c>, so layout callbacks cannot recurse or duplicate buttons.
''' </summary>
Public Class EmptyStateActionButtonsTests

    Private Shared Sub OnStaThread(test As Action)
        Dim failure As Exception = Nothing
        Dim thread As New Thread(
            Sub()
                Try
                    test()
                Catch ex As Exception
                    failure = ex
                End Try
            End Sub)
        thread.SetApartmentState(ApartmentState.STA)
        thread.IsBackground = True
        thread.Start()
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Empty-state button test did not finish.")
        If failure IsNot Nothing Then ExceptionDispatchInfo.Capture(failure).Throw()
    End Sub

    Private Shared Function NewButton(name As String) As Button
        Return New Button With {.Name = name, .Visible = False}
    End Function

    <Fact>
    Public Sub Ensure_stores_button_before_ControlAdded_so_welcome_layout_hook_never_reenters()
        OnStaThread(
            Sub()
                Using surface As New Panel()
                    Dim buttons As New EmptyStateActionButtons()
                    Dim seenInControlAdded As Integer = 0
                    Dim recognizedInControlAdded As Integer = 0
                    Dim reentries As Integer = 0

                    Dim ensureAll As Action =
                        Sub()
                            buttons.Ensure(
                                surface,
                                wantDocs:=True, buildDocs:=Function() NewButton("btn_Empty_Include_Documents"),
                                wantArchive:=True, buildArchive:=Function() NewButton("btn_Empty_Open_Archive"),
                                wantFolder:=True, buildFolder:=Function() NewButton("btn_Empty_Open_Folder"),
                                wantComputer:=True, buildComputer:=Function() NewButton("btn_Empty_Other_Computer"))
                        End Sub

                    ' Mirrors Main_Form.Welcome.vb WelcomeInviteChildAdded.
                    AddHandler surface.ControlAdded,
                        Sub(sender As Object, e As ControlEventArgs)
                            seenInControlAdded += 1
                            If buttons.Contains(e.Control) Then
                                recognizedInControlAdded += 1
                                Return
                            End If
                            reentries += 1
                            If reentries > 8 Then
                                Throw New InvalidOperationException("ControlAdded re-entered layout more than 8 times.")
                            End If
                            ensureAll()
                        End Sub

                    ensureAll()
                    ensureAll()

                    Assert.Equal(0, reentries)
                    Assert.Equal(4, seenInControlAdded)
                    Assert.Equal(4, recognizedInControlAdded)
                    Assert.Equal(4, surface.Controls.Count)
                    Assert.Equal(4, buttons.CreatedCount())
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub Ensure_called_twice_with_unconditional_ControlAdded_layout_converges_without_duplicates()
        OnStaThread(
            Sub()
                Using surface As New Panel()
                    Dim buttons As New EmptyStateActionButtons()
                    Dim buildCalls As Integer = 0
                    Dim layoutPasses As Integer = 0
                    Dim depth As Integer = 0
                    Dim allRecognized As Boolean = True

                    Dim wantDocs As Boolean = False
                    Dim wantArchive As Boolean = False
                    Dim wantFolder As Boolean = True
                    Dim wantComputer As Boolean = True

                    Dim makeButton As Func(Of String, Button) =
                        Function(name As String)
                            buildCalls += 1
                            Return NewButton(name)
                        End Function

                    Dim ensureCurrent As Action =
                        Sub()
                            buttons.Ensure(
                                surface,
                                wantDocs, Function() makeButton("btn_Empty_Include_Documents"),
                                wantArchive, Function() makeButton("btn_Empty_Open_Archive"),
                                wantFolder, Function() makeButton("btn_Empty_Open_Folder"),
                                wantComputer, Function() makeButton("btn_Empty_Other_Computer"))
                        End Sub

                    AddHandler surface.ControlAdded,
                        Sub(sender As Object, e As ControlEventArgs)
                            depth += 1
                            Try
                                If depth > 12 Then
                                    Throw New InvalidOperationException("ControlAdded layout exceeded maximum recursion depth.")
                                End If
                                If Not buttons.Contains(e.Control) Then
                                    allRecognized = False
                                End If
                                layoutPasses += 1
                                ensureCurrent()
                            Finally
                                depth -= 1
                            End Try
                        End Sub

                    ' First creation: start actions only.
                    ensureCurrent()
                    ' Second creation: add hidden-document and archive actions.
                    wantDocs = True
                    wantArchive = True
                    ensureCurrent()
                    ' Repeated call with all four already registered.
                    ensureCurrent()

                    Assert.True(allRecognized, "Every button must already be recognised in ControlAdded.")
                    Assert.Equal(4, surface.Controls.Count)
                    Assert.Equal(4, buttons.CreatedCount())
                    Assert.Equal(4, buildCalls)
                    Assert.Equal(4, layoutPasses)
                    Assert.Equal(0, depth)
                End Using
            End Sub)
    End Sub

    <Fact>
    Public Sub EnsureShortcutsLink_stores_link_before_ControlAdded_and_HideAll_hides_it()
        OnStaThread(
            Sub()
                Using surface As New Panel()
                    Dim buttons As New EmptyStateActionButtons()
                    Dim seenInControlAdded As Integer = 0
                    Dim recognizedInControlAdded As Integer = 0

                    AddHandler surface.ControlAdded,
                        Sub(sender As Object, e As ControlEventArgs)
                            seenInControlAdded += 1
                            If buttons.Contains(e.Control) Then recognizedInControlAdded += 1
                        End Sub

                    buttons.EnsureShortcutsLink(
                        surface,
                        wantShortcutsLink:=True,
                        buildShortcutsLink:=Function() New LinkLabel With {.Name = "lnk_Empty_Shortcuts", .Visible = True})
                    buttons.EnsureShortcutsLink(
                        surface,
                        wantShortcutsLink:=True,
                        buildShortcutsLink:=Function()
                                                Throw New InvalidOperationException("Must not build duplicate shortcuts link.")
                                            End Function)

                    Assert.NotNull(buttons.ShortcutsLink)
                    Assert.Equal(1, seenInControlAdded)
                    Assert.Equal(1, recognizedInControlAdded)
                    Assert.Equal(1, surface.Controls.Count)
                    Assert.Equal(1, buttons.CreatedCount())
                    Assert.True(buttons.Contains(buttons.ShortcutsLink))
                    Assert.True(buttons.ShortcutsLink.Visible)

                    buttons.HideAll()
                    Assert.False(buttons.ShortcutsLink.Visible)
                End Using
            End Sub)
    End Sub

End Class
#End If
