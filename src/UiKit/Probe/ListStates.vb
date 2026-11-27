Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Windows
Imports Fms.UiKit.Controls
Imports Fms.UiKit.Lists
Imports Fms.UiKit.Model

Namespace Probe

    ''' <summary>Puts every KitList under a body into a list state of KIT_API 7.6.</summary>
    Friend NotInheritable Class ListStates

        Private Sub New()
        End Sub

        ''' <returns>True when at least one list took the state.</returns>
        Friend Shared Function Apply(body As FrameworkElement, state As String) As Boolean
            If body Is Nothing OrElse String.IsNullOrEmpty(state) Then Return False
            Dim lists = ProbeStage.FindAllVisuals(Of KitList)(body)
            If lists.Count = 0 Then Return False

            Dim anyApplied As Boolean = False
            For Each lst As KitList In lists
                Select Case state.ToLowerInvariant()
                    Case "empty"
                        lst.Core.ForceState(ListLoadState.Empty)
                        anyApplied = True
                    Case "loading"
                        lst.Core.ForceState(ListLoadState.Loading)
                        anyApplied = True
                    Case "failed"
                        lst.Core.ForceState(ListLoadState.Failed)
                        anyApplied = True
                    Case "selected"
                        Dim firstRow = lst.Core.Rows.FirstOrDefault(Function(r) Not r.IsGroup)
                        If firstRow IsNot Nothing Then
                            lst.Selection.[Select]({firstRow.Key})
                            anyApplied = True
                        End If
                    Case "editing"
                        Dim firstRow = lst.Core.Rows.FirstOrDefault(Function(r) Not r.IsGroup)
                        Dim editCol = lst.VisibleColumns.FirstOrDefault(Function(c) c.HasEditor)
                        If firstRow IsNot Nothing AndAlso editCol IsNot Nothing Then
                            lst.BeginEdit(firstRow.Key, editCol.Id)
                            anyApplied = True
                        End If
                    Case "compact"
                        If (lst.Spec.Presentations And ListPresentation.Compact) <> 0 Then
                            If lst.ApplyProbeState("compact") Then anyApplied = True
                        End If
                    Case "tiles"
                        If (lst.Spec.Presentations And ListPresentation.Tiles) <> 0 Then
                            If lst.ApplyProbeState("tiles") Then anyApplied = True
                        End If
                    Case "columns:wide"
                        If lst.Spec.Sizing = ColumnSizing.User Then
                            If lst.ApplyProbeState("columns:wide") Then anyApplied = True
                        End If
                    Case Else
                        If state.StartsWith("rows:", StringComparison.OrdinalIgnoreCase) Then
                            ' Data state owned by the fixture; Apply returns False per spec 05-D.
                        End If
                End Select
            Next

            Return anyApplied
        End Function

    End Class

End Namespace
