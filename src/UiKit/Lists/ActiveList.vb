Imports System.Runtime.CompilerServices
Imports System.Windows
Imports Sza.UiKit.Controls

Namespace Lists

    ''' <summary>Tracks the single active KitList per top-level Window (two-pane file panel).</summary>
    Friend NotInheritable Class ActiveList

        Private Shared ReadOnly ByWindow As New ConditionalWeakTable(Of Window, ActiveList)()
        Private _current As KitList

        Private Sub New()
        End Sub

        Friend Shared Function [Of](window As Window) As ActiveList
            If window Is Nothing Then Return Nothing
            Return ByWindow.GetValue(window, Function(w) New ActiveList())
        End Function

        Friend ReadOnly Property Current As KitList
            Get
                Return _current
            End Get
        End Property

        Friend Sub SetCurrent(list As KitList)
            If Object.ReferenceEquals(_current, list) Then Return
            Dim prev = _current
            _current = list
            If prev IsNot Nothing Then
                prev.SetActiveVisual(False)
            End If
            If list IsNot Nothing Then
                list.SetActiveVisual(True)
            End If
        End Sub

    End Class

End Namespace
