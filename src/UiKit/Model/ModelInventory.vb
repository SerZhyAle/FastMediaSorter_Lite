Imports System.Collections.ObjectModel

Namespace Model

    Public NotInheritable Class InventoryLine
        Public Sub New(windowId As String, pageId As String, groupId As String, rowId As String,
                       kind As String, caption As String, description As String, key As String,
                       apply As ApplyMode, part As String, defaultText As String)
            Me.WindowId = windowId
            Me.PageId = pageId
            Me.GroupId = groupId
            Me.RowId = rowId
            Me.Kind = kind
            Me.Caption = caption
            Me.Description = description
            Me.Key = key
            Me.Apply = apply
            Me.Part = part
            Me.DefaultText = defaultText
        End Sub

        Public ReadOnly Property WindowId As String
        Public ReadOnly Property PageId As String
        Public ReadOnly Property GroupId As String
        Public ReadOnly Property RowId As String
        Public ReadOnly Property Kind As String            ' the descriptor type name without "Setting" and without type arguments
        Public ReadOnly Property Caption As String
        Public ReadOnly Property Description As String
        Public ReadOnly Property Key As String
        Public ReadOnly Property Apply As ApplyMode
        Public ReadOnly Property Part As String
        Public ReadOnly Property DefaultText As String     ' invariant text of DefaultValue(); "" = not stated
    End Class

    Public NotInheritable Class ModelInventory

        Private Sub New()
        End Sub

        ''' <summary>One line per declared row of every SettingsPage and of ListPage.Above / .Shared, for every part.</summary>
        Public Shared Function Lines(window As WindowSpec) As IReadOnlyList(Of InventoryLine)
            Dim result As New List(Of InventoryLine)()
            If window Is Nothing OrElse window.Tree Is Nothing Then
                Return New ReadOnlyCollection(Of InventoryLine)(result)
            End If

            Dim tree As NavTree = window.Tree.Invoke()
            For Each page As PageNode In ModelWalk.Pages(tree)
                If page.Content Is Nothing Then Continue For
                Dim content As PageContent = page.Content.Invoke()
                For Each group As SettingGroup In ModelWalk.GroupsOf(content)
                    For Each row As SettingBase In ModelWalk.DeclaredRows(group)
                        result.Add(New InventoryLine(
                            window.Id,
                            page.Id,
                            group.Id,
                            row.Id,
                            KindOf(row),
                            row.Caption,
                            row.Description,
                            row.Key,
                            row.Apply,
                            If(row.Part, If(group.Part, page.Part)),
                            row.DefaultText()))
                    Next
                Next
            Next

            Return New ReadOnlyCollection(Of InventoryLine)(result)
        End Function

        Public Shared Function Lines(catalog As KitCatalog) As IReadOnlyList(Of InventoryLine)
            Dim result As New List(Of InventoryLine)()
            If catalog Is Nothing OrElse catalog.Windows Is Nothing Then
                Return New ReadOnlyCollection(Of InventoryLine)(result)
            End If
            For Each window As WindowSpec In catalog.Windows
                If window IsNot Nothing Then
                    result.AddRange(Lines(window))
                End If
            Next
            Return New ReadOnlyCollection(Of InventoryLine)(result)
        End Function

        Private Shared Function KindOf(row As SettingBase) As String
            Dim name As String = row.GetType().Name
            Dim tick As Integer = name.IndexOf("`"c)
            If tick >= 0 Then name = name.Substring(0, tick)
            Const Suffix As String = "Setting"
            If name.EndsWith(Suffix, StringComparison.Ordinal) AndAlso name.Length > Suffix.Length Then
                name = name.Substring(0, name.Length - Suffix.Length)
            End If
            Return name
        End Function

    End Class

End Namespace
