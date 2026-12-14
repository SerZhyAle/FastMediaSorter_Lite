Imports System.Collections.ObjectModel
Imports Sza.UiKit.Host

Namespace Model

    Friend NotInheritable Class SearchEntry
        Friend Sub New(pageId As String, groupId As String, rowId As String, caption As String, hint As String,
                       options As IEnumerable(Of String), groupCaption As String, reason As String)
            Me.PageId = pageId
            Me.GroupId = groupId
            Me.RowId = rowId
            Me.Caption = caption
            Me.Hint = hint
            Me.Options = If(options, Array.Empty(Of String)())
            Me.GroupCaption = groupCaption
            Me.Reason = reason
        End Sub

        Public ReadOnly Property PageId As String
        Public ReadOnly Property GroupId As String         ' Nothing for the page's own entry
        Public ReadOnly Property RowId As String           ' Nothing for a page or a group entry
        Public ReadOnly Property Caption As String
        Public ReadOnly Property Hint As String            ' the description, or the purpose of a page
        Public ReadOnly Property Options As IEnumerable(Of String)   ' Keywords, then the texts of Choices()
        Public ReadOnly Property GroupCaption As String
        Public ReadOnly Property Reason As String          ' the Off or Restricted sentence, else Nothing
    End Class

    Friend NotInheritable Class ModelWalk

        Private Sub New()
        End Sub

        ''' <summary>KIT_API 2.9: Part not installed -> Absent; else the declared lambda; else Ready.</summary>
        Friend Shared Function Resolve(part As String, declared As Func(Of Availability),
                                       parts As IInstalledParts) As Availability
            If Not String.IsNullOrEmpty(part) AndAlso (parts Is Nothing OrElse Not parts.Has(part)) Then
                Return Availability.Absent
            End If
            If declared Is Nothing Then Return Availability.Ready
            Dim answer As Availability = declared.Invoke()
            Return If(answer, Availability.Ready)
        End Function

        Friend Shared Function StateOf(entry As NavEntry, parts As IInstalledParts) As Availability
            If entry Is Nothing Then Return Availability.Absent
            Return Resolve(entry.Part, entry.Availability, parts)
        End Function

        Friend Shared Function StateOf(group As SettingGroup, parts As IInstalledParts) As Availability
            If group Is Nothing Then Return Availability.Absent
            Return Resolve(group.Part, group.Availability, parts)
        End Function

        Friend Shared Function StateOf(row As SettingBase, parts As IInstalledParts) As Availability
            If row Is Nothing Then Return Availability.Absent
            Return Resolve(row.Part, row.Availability, parts)
        End Function

        Friend Shared Function CommandIsVisible(command As KitCommand) As Boolean
            If command Is Nothing Then Return False
            Try
                Return command.Visible Is Nothing OrElse command.Visible.Invoke()
            Catch
                Return False
            End Try
        End Function

        Friend Shared Function StateOf(command As KitCommand, parts As IInstalledParts) As Availability
            If command Is Nothing Then Return Availability.Absent
            Return Resolve(command.Part, command.Availability, parts)
        End Function

        ''' <summary>Every entry that is not Absent, in tree order; the children of a page follow it.</summary>
        Friend Shared Function Entries(tree As NavTree, parts As IInstalledParts) As IReadOnlyList(Of NavEntry)
            Dim result As New List(Of NavEntry)()
            If tree Is Nothing OrElse tree.Sections Is Nothing Then
                Return New ReadOnlyCollection(Of NavEntry)(result)
            End If

            For Each section As NavSection In tree.Sections
                If section Is Nothing OrElse section.Entries Is Nothing Then Continue For
                For Each entry As NavEntry In section.Entries
                    If entry Is Nothing Then Continue For
                    If StateOf(entry, parts).State = PartState.Absent Then Continue For
                    result.Add(entry)
                    Dim page As PageNode = TryCast(entry, PageNode)
                    If page IsNot Nothing AndAlso page.Children IsNot Nothing Then
                        For Each child As PageNode In page.Children
                            If child Is Nothing Then Continue For
                            If StateOf(child, parts).State = PartState.Absent Then Continue For
                            result.Add(child)
                        Next
                    End If
                Next
            Next

            Return New ReadOnlyCollection(Of NavEntry)(result)
        End Function

        ''' <summary>Every page of the tree, whatever its state (for the checks and the inventory).</summary>
        Friend Shared Function Pages(tree As NavTree) As IReadOnlyList(Of PageNode)
            Dim result As New List(Of PageNode)()
            If tree Is Nothing OrElse tree.Sections Is Nothing Then
                Return New ReadOnlyCollection(Of PageNode)(result)
            End If

            For Each section As NavSection In tree.Sections
                If section Is Nothing OrElse section.Entries Is Nothing Then Continue For
                For Each entry As NavEntry In section.Entries
                    Dim page As PageNode = TryCast(entry, PageNode)
                    If page Is Nothing Then Continue For
                    result.Add(page)
                    If page.Children IsNot Nothing Then
                        For Each child As PageNode In page.Children
                            If child IsNot Nothing Then result.Add(child)
                        Next
                    End If
                Next
            Next

            Return New ReadOnlyCollection(Of PageNode)(result)
        End Function

        ''' <summary>Groups of a page in drawing order: GroupOrder() when declared (unknown ids skipped, unlisted groups
        ''' after the listed ones), else the declared order.</summary>
        Friend Shared Function Groups(content As SettingsPage) As IReadOnlyList(Of SettingGroup)
            Dim result As New List(Of SettingGroup)()
            If content Is Nothing OrElse content.Groups Is Nothing OrElse content.Groups.Length = 0 Then
                Return New ReadOnlyCollection(Of SettingGroup)(result)
            End If

            Dim declared As New List(Of SettingGroup)()
            For Each g As SettingGroup In content.Groups
                If g IsNot Nothing Then declared.Add(g)
            Next

            If content.GroupOrder Is Nothing Then
                Return New ReadOnlyCollection(Of SettingGroup)(declared)
            End If

            Dim order As String() = content.GroupOrder.Invoke()
            If order Is Nothing OrElse order.Length = 0 Then
                Return New ReadOnlyCollection(Of SettingGroup)(declared)
            End If

            Dim byId As New Dictionary(Of String, SettingGroup)(StringComparer.Ordinal)
            For Each g As SettingGroup In declared
                If Not String.IsNullOrEmpty(g.Id) AndAlso Not byId.ContainsKey(g.Id) Then
                    byId(g.Id) = g
                End If
            Next

            Dim added As New HashSet(Of String)(StringComparer.Ordinal)
            For Each id As String In order
                If String.IsNullOrEmpty(id) Then Continue For
                Dim g As SettingGroup = Nothing
                If byId.TryGetValue(id, g) AndAlso added.Add(id) Then
                    result.Add(g)
                End If
            Next

            For Each g As SettingGroup In declared
                If String.IsNullOrEmpty(g.Id) OrElse Not added.Contains(g.Id) Then
                    result.Add(g)
                End If
            Next

            Return New ReadOnlyCollection(Of SettingGroup)(result)
        End Function

        ''' <summary>What a body draws: group.Rows (Nothing = none), then DynamicRows() when declared (Nothing = none).</summary>
        Friend Shared Function Rows(group As SettingGroup) As IReadOnlyList(Of SettingBase)
            Dim result As New List(Of SettingBase)()
            If group Is Nothing Then Return New ReadOnlyCollection(Of SettingBase)(result)
            If group.Rows IsNot Nothing Then
                For Each r As SettingBase In group.Rows
                    If r IsNot Nothing Then result.Add(r)
                Next
            End If
            If group.DynamicRows IsNot Nothing Then
                Dim dyn As SettingBase() = group.DynamicRows.Invoke()
                If dyn IsNot Nothing Then
                    For Each r As SettingBase In dyn
                        If r IsNot Nothing Then result.Add(r)
                    Next
                End If
            End If
            Return New ReadOnlyCollection(Of SettingBase)(result)
        End Function

        ''' <summary>What search and the inventory read: group.Rows only (Nothing = none). KIT_API 2.4: dynamic rows
        ''' are not indexed by search and take no part in check M15.</summary>
        Friend Shared Function DeclaredRows(group As SettingGroup) As IReadOnlyList(Of SettingBase)
            Dim result As New List(Of SettingBase)()
            If group Is Nothing OrElse group.Rows Is Nothing Then
                Return New ReadOnlyCollection(Of SettingBase)(result)
            End If
            For Each r As SettingBase In group.Rows
                If r IsNot Nothing Then result.Add(r)
            Next
            Return New ReadOnlyCollection(Of SettingBase)(result)
        End Function

        Friend Shared Function SearchEntries(page As PageNode, parts As IInstalledParts) As IReadOnlyList(Of SearchEntry)
            If page Is Nothing Then Return New ReadOnlyCollection(Of SearchEntry)(Array.Empty(Of SearchEntry)())
            Dim content As PageContent = If(page.Content Is Nothing, Nothing, page.Content.Invoke())
            Return SearchEntries(page, content, parts)
        End Function

        Friend Shared Function SearchEntries(page As PageNode, content As PageContent,
                                             parts As IInstalledParts) As IReadOnlyList(Of SearchEntry)
            Dim found As New List(Of SearchEntry)()
            If page Is Nothing Then Return New ReadOnlyCollection(Of SearchEntry)(found)
            Dim pageState As Availability = StateOf(page, parts)
            If pageState.State = PartState.Absent Then Return New ReadOnlyCollection(Of SearchEntry)(found)

            Dim contentState As Availability = If(content IsNot Nothing AndAlso content.State IsNot Nothing,
                                                  Resolve(page.Part, content.State, parts),
                                                  pageState)
            Dim pageReason As String = If(ReasonFor(pageState), ReasonFor(contentState))

            found.Add(New SearchEntry(page.Id, Nothing, Nothing, page.Caption, page.Purpose,
                                      If(page.Keywords, Array.Empty(Of String)()), Nothing, pageReason))

            For Each group As SettingGroup In GroupsOf(content)
                Dim groupState As Availability = StateOf(group, parts)
                If groupState.State = PartState.Absent Then Continue For
                If groupState.State = PartState.Ready AndAlso group.VisibleWhen IsNot Nothing AndAlso Not group.VisibleWhen.Invoke() Then
                    Continue For
                End If

                Dim groupReason As String = If(ReasonFor(groupState), pageReason)
                found.Add(New SearchEntry(page.Id, group.Id, Nothing, group.Caption, group.Description,
                                          Array.Empty(Of String)(), group.Caption, groupReason))

                For Each row As SettingBase In DeclaredRows(group)
                    Dim rowState As Availability = StateOf(row, parts)
                    If rowState.State = PartState.Absent Then Continue For
                    If rowState.State = PartState.Ready AndAlso row.VisibleWhen IsNot Nothing AndAlso Not row.VisibleWhen.Invoke() Then
                        Continue For
                    End If
                    found.Add(New SearchEntry(page.Id, group.Id, row.Id, row.Caption, row.Description,
                                              OptionsOf(row), group.Caption,
                                              If(ReasonFor(rowState), groupReason)))
                Next
            Next

            Return New ReadOnlyCollection(Of SearchEntry)(found)
        End Function

        Friend Shared Function GroupsOf(content As PageContent) As IReadOnlyList(Of SettingGroup)
            Dim result As New List(Of SettingGroup)()
            If content Is Nothing Then Return New ReadOnlyCollection(Of SettingGroup)(result)

            Dim settings As SettingsPage = TryCast(content, SettingsPage)
            If settings IsNot Nothing Then
                Return Groups(settings)
            End If

            Dim listPage As ListPage = TryCast(content, ListPage)
            If listPage IsNot Nothing Then
                If listPage.Views IsNot Nothing AndAlso listPage.Views.Length > 0 Then
                    AddNonNull(result, listPage.Shared)
                    For Each v As ListPageView In listPage.Views
                        If v IsNot Nothing Then AddNonNull(result, v.Above)
                    Next
                Else
                    AddNonNull(result, listPage.Above)
                    AddNonNull(result, listPage.Shared)
                End If
            End If

            Return New ReadOnlyCollection(Of SettingGroup)(result)
        End Function

        Private Shared Sub AddNonNull(target As List(Of SettingGroup), items As SettingGroup())
            If items Is Nothing Then Return
            For Each g As SettingGroup In items
                If g IsNot Nothing Then target.Add(g)
            Next
        End Sub

        Private Shared Function OptionsOf(row As SettingBase) As IEnumerable(Of String)
            Dim list As New List(Of String)()
            If row.Keywords IsNot Nothing Then
                For Each kw As String In row.Keywords
                    If Not String.IsNullOrEmpty(kw) Then list.Add(kw)
                Next
            End If
            Dim choice As ChoiceSetting = TryCast(row, ChoiceSetting)
            If choice IsNot Nothing AndAlso choice.Choices IsNot Nothing Then
                Dim items As ChoiceItem() = choice.Choices.Invoke()
                If items IsNot Nothing Then
                    For Each item As ChoiceItem In items
                        If item IsNot Nothing AndAlso Not String.IsNullOrEmpty(item.Text) Then
                            list.Add(item.Text)
                        End If
                    Next
                End If
            End If
            Return list
        End Function

        Private Shared Function ReasonFor(state As Availability) As String
            If state Is Nothing Then Return Nothing
            If state.State = PartState.Off OrElse state.State = PartState.Restricted Then Return state.Reason
            Return Nothing
        End Function

    End Class

End Namespace
