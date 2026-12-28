Imports System.Collections.ObjectModel
Imports Sza.UiKit.Model

Namespace Rows

    Friend NotInheritable Class GroupStack

        Private ReadOnly _scope As RowScope
        Private ReadOnly _remembered As Func(Of String, Boolean?)

        Public Sub New(groups As IEnumerable(Of SettingGroup), scope As RowScope, remembered As Func(Of String, Boolean?))
            If scope Is Nothing Then Throw New ArgumentNullException(NameOf(scope))
            _scope = scope
            _remembered = remembered
            Me.Groups = New ObservableCollection(Of GroupModel)()

            If groups IsNot Nothing Then
                For Each g As SettingGroup In groups
                    If g Is Nothing Then Continue For
                    If ModelWalk.StateOf(g, scope.Host.Parts).State = PartState.Absent Then Continue For
                    Dim gm As New GroupModel(g, scope, remembered)
                    AddHandler gm.OpenStateChanged, AddressOf OnGroupOpenStateChanged
                    AddHandler gm.VisibilityChanged, AddressOf OnGroupVisibilityChanged
                    Me.Groups.Add(gm)
                Next
            End If

            If scope.Drafts IsNot Nothing Then
                scope.Drafts.AttachBars(Me.Groups)
            End If
        End Sub

        Public ReadOnly Property Groups As ObservableCollection(Of GroupModel)

        Friend Event GroupStateChanged As EventHandler
        Friend Event GroupVisibilityChanged As EventHandler

        Public Function FindRow(rowId As String) As RowModel
            If String.IsNullOrEmpty(rowId) Then Return Nothing
            For Each g As GroupModel In Groups
                Dim found As RowModel = g.Find(rowId)
                If found IsNot Nothing Then Return found
            Next
            Return Nothing
        End Function

        Public Function FindGroup(groupId As String) As GroupModel
            If String.IsNullOrEmpty(groupId) Then Return Nothing
            For Each g As GroupModel In Groups
                If String.Equals(g.Id, groupId, StringComparison.Ordinal) Then Return g
            Next
            Return Nothing
        End Function

        Public Sub Refresh()
            For Each g As GroupModel In Groups
                g.Refresh()
            Next
            If _scope.Drafts IsNot Nothing Then
                _scope.Drafts.AttachBars(Groups)
            End If
        End Sub

        Public Sub Reevaluate()
            For Each g As GroupModel In Groups
                g.Reevaluate()
            Next
        End Sub

        Friend Sub Reorder(ordered As IReadOnlyList(Of SettingGroup))
            If ordered Is Nothing OrElse ordered.Count = 0 Then Return
            Dim byId As New Dictionary(Of String, GroupModel)(StringComparer.Ordinal)
            For Each gm As GroupModel In Groups
                If Not byId.ContainsKey(gm.Id) Then byId(gm.Id) = gm
            Next
            Dim idx As Integer = 0
            For Each sg As SettingGroup In ordered
                If sg Is Nothing Then Continue For
                Dim gm As GroupModel = Nothing
                If byId.TryGetValue(sg.Id, gm) Then
                    Dim currentIdx As Integer = Groups.IndexOf(gm)
                    If currentIdx >= 0 AndAlso currentIdx <> idx Then
                        Groups.Move(currentIdx, idx)
                    End If
                    idx += 1
                End If
            Next
            If _scope.Drafts IsNot Nothing Then
                _scope.Drafts.AttachBars(Groups)
            End If
        End Sub

        Public Function ValidateAll() As RowModel
            Dim firstRefused As RowModel = Nothing
            For Each g As GroupModel In Groups
                If Not g.IsShown Then Continue For
                For Each r As RowModel In g.Rows
                    If Not r.IsShown Then Continue For
                    If Not r.Revalidate() AndAlso firstRefused Is Nothing Then
                        firstRefused = r
                    End If
                Next
            Next
            Return firstRefused
        End Function

        Public Sub Close()
            For Each g As GroupModel In Groups
                RemoveHandler g.OpenStateChanged, AddressOf OnGroupOpenStateChanged
                RemoveHandler g.VisibilityChanged, AddressOf OnGroupVisibilityChanged
                g.Close()
            Next
            Groups.Clear()
        End Sub

        Private Sub OnGroupOpenStateChanged(sender As Object, e As EventArgs)
            RaiseEvent GroupStateChanged(Me, EventArgs.Empty)
        End Sub

        Private Sub OnGroupVisibilityChanged(sender As Object, e As EventArgs)
            RaiseEvent GroupVisibilityChanged(Me, EventArgs.Empty)
        End Sub

    End Class

End Namespace
