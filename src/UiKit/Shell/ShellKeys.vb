Imports System.Windows
Imports System.Windows.Input
Imports System.Windows.Media
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows

Namespace Shell

    Friend Enum ShellRegion
        Tree = 0
        Page = 1
        Status = 2
    End Enum

    Friend NotInheritable Class ShellKeys

        Private Sub New()
        End Sub

        ''' <summary>The window-level keys. True = the key was used.</summary>
        Friend Shared Function Handle(window As KitWindow, e As KeyEventArgs) As Boolean
            If window Is Nothing OrElse e Is Nothing OrElse Not window.HasShell Then Return False

            Dim mods As ModifierKeys = Keyboard.Modifiers
            Dim key As Key = If(e.Key = Key.System, e.SystemKey, e.Key)

            If key = Key.F AndAlso mods = ModifierKeys.Control Then
                If window.SearchBoxControl IsNot Nothing Then
                    window.SearchBoxControl.FocusBox()
                    Return True
                End If
                Return False
            End If

            If key = Key.F6 AndAlso (mods = ModifierKeys.None OrElse mods = ModifierKeys.Shift) Then
                Dim present As IReadOnlyList(Of ShellRegion) = PresentRegions(window)
                Dim current As ShellRegion = RegionOf(window, TryCast(Keyboard.FocusedElement, DependencyObject))
                Dim nextReg As ShellRegion = NextRegion(current, present, forward:=(mods = ModifierKeys.None))
                FocusRegion(window, nextReg)
                Return True
            End If

            If key = Key.Escape AndAlso mods = ModifierKeys.None Then
                If window.View IsNot Nothing AndAlso window.View.IsNarrowMode AndAlso window.View.IsDrawerOpen Then
                    window.View.CloseDrawer()
                    window.View.FocusDrawerToggle()
                    Return True
                End If
                If window.Spec.Modal OrElse window.Spec.CloseOnEscape Then
                    window.Session.CloseWindow(Nothing)
                End If
                Return True
            End If

            If key = Key.F1 AndAlso mods = ModifierKeys.None Then
                Dim focused As DependencyObject = TryCast(Keyboard.FocusedElement, DependencyObject)
                If window.HeaderControl IsNot Nothing Then
                    window.HeaderControl.OpenHelp(focused)
                    Return True
                End If
                ' A window without a page header (a canvas) takes the same route; one without a page opens its topic.
                Dim page As PageNode = window.Pages?.CurrentPage
                If page IsNot Nothing Then
                    HelpRoute.Open(window.Host, window.Spec, page, focused)
                    Return True
                End If
                Return HelpRoute.OpenDialog(window.Host, window.Spec.HelpSurface, Nothing, focused)
            End If

            If mods = (ModifierKeys.Control Or ModifierKeys.Shift) Then
                If key = Key.OemMinus OrElse key = Key.Subtract Then
                    If window.HeaderControl IsNot Nothing AndAlso window.HeaderControl.CanCollapseAll Then
                        window.HeaderControl.CollapseAll()
                        Return True
                    End If
                    Return False
                End If
                If key = Key.OemPlus OrElse key = Key.Add Then
                    If window.HeaderControl IsNot Nothing AndAlso window.HeaderControl.CanExpandAll Then
                        window.HeaderControl.ExpandAll()
                        Return True
                    End If
                    Return False
                End If
            End If

            Return False
        End Function

        Friend Shared Function RegionOf(window As KitWindow, focused As DependencyObject) As ShellRegion
            If window Is Nothing OrElse focused Is Nothing Then Return ShellRegion.Page
            Dim cur As DependencyObject = focused
            While cur IsNot Nothing
                If window.Rail IsNot Nothing AndAlso Object.ReferenceEquals(cur, window.Rail) Then
                    Return ShellRegion.Tree
                End If
                If window.SearchBoxControl IsNot Nothing AndAlso Object.ReferenceEquals(cur, window.SearchBoxControl) Then
                    Return ShellRegion.Tree
                End If
                If TypeOf cur Is RailHandle Then
                    Return ShellRegion.Tree
                End If
                If window.StatusBandControl IsNot Nothing AndAlso Object.ReferenceEquals(cur, window.StatusBandControl) Then
                    Return ShellRegion.Status
                End If
                If window.Pages IsNot Nothing AndAlso window.Pages.CurrentBody IsNot Nothing AndAlso
                   Object.ReferenceEquals(cur, window.Pages.CurrentBody.Root) Then
                    Return ShellRegion.Page
                End If
                cur = GetParentObject(cur)
            End While
            Return ShellRegion.Page
        End Function

        ''' <summary>The next region in the order Tree, Page, Status among those present; wraps.</summary>
        Friend Shared Function NextRegion(current As ShellRegion, present As IReadOnlyList(Of ShellRegion),
                                          forward As Boolean) As ShellRegion
            If present Is Nothing OrElse present.Count = 0 Then Return current
            Dim idx As Integer = -1
            For i As Integer = 0 To present.Count - 1
                If present(i) = current Then
                    idx = i
                    Exit For
                End If
            Next
            If idx < 0 Then Return present(0)
            Dim stepDir As Integer = If(forward, 1, -1)
            Dim nextIdx As Integer = (idx + stepDir + present.Count) Mod present.Count
            Return present(nextIdx)
        End Function

        Friend Shared Sub FocusRegion(window As KitWindow, region As ShellRegion)
            If window Is Nothing Then Return
            Select Case region
                Case ShellRegion.Tree
                    If window.View IsNot Nothing AndAlso window.View.IsNarrowMode AndAlso Not window.View.IsDrawerOpen Then
                        window.View.IsDrawerOpen = True
                    End If
                    If window.Rail IsNot Nothing Then
                        window.Rail.FocusOpenRow()
                    End If
                Case ShellRegion.Page
                    If window.Pages IsNot Nothing AndAlso window.Pages.CurrentBody IsNot Nothing Then
                        Dim focusId As String = Nothing
                        If window.Memory IsNot Nothing AndAlso Not String.IsNullOrEmpty(window.CurrentPageId) Then
                            Dim ps = window.Memory.PageStateOf(window.CurrentPageId)
                            If ps IsNot Nothing Then focusId = ps.FocusId
                        End If
                        If Not String.IsNullOrEmpty(focusId) AndAlso window.Pages.CurrentBody.Reveal(focusId) Then
                            Return
                        End If
                        Dim root As FrameworkElement = window.Pages.CurrentBody.Root
                        If root IsNot Nothing Then
                            If Not root.MoveFocus(New TraversalRequest(FocusNavigationDirection.First)) Then
                                root.Focus()
                            End If
                        End If
                    End If
                Case ShellRegion.Status
                    If window.StatusBandControl IsNot Nothing Then
                        window.StatusBandControl.FocusCommand()
                    End If
            End Select
        End Sub

        Private Shared Function PresentRegions(window As KitWindow) As IReadOnlyList(Of ShellRegion)
            Dim list As New List(Of ShellRegion)(3)
            If window.Rail IsNot Nothing AndAlso window.Spec.Kind = WindowKind.Shell Then
                list.Add(ShellRegion.Tree)
            End If
            list.Add(ShellRegion.Page)
            If window.StatusBandControl IsNot Nothing AndAlso window.StatusBandControl.CommandBar IsNot Nothing Then
                list.Add(ShellRegion.Status)
            End If
            Return list
        End Function

        Private Shared Function GetParentObject(child As DependencyObject) As DependencyObject
            If TypeOf child Is Visual OrElse TypeOf child Is Media3D.Visual3D Then
                Dim p As DependencyObject = VisualTreeHelper.GetParent(child)
                If p IsNot Nothing Then Return p
            End If
            Return LogicalTreeHelper.GetParent(child)
        End Function

    End Class

End Namespace
