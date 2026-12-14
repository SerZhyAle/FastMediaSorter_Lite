Imports System.Collections.ObjectModel
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Shell

    Friend NotInheritable Class NavRailBuilder

        Private Sub New()
        End Sub

        ''' <summary>Resolves entry availability per KIT_API 2.9 (until 03-D ModelWalk.StateOf lands).</summary>
        Friend Shared Function ResolveEntryState(entry As NavEntry, parts As IInstalledParts) As Availability
            If entry Is Nothing Then Return Availability.Absent
            If Not String.IsNullOrEmpty(entry.Part) Then
                If parts Is Nothing OrElse Not parts.Has(entry.Part) Then
                    Return Availability.Absent
                End If
            End If
            If entry.Availability IsNot Nothing Then
                Try
                    Dim avail As Availability = entry.Availability.Invoke()
                    If avail IsNot Nothing Then Return avail
                Catch
                    Return Availability.Ready
                End Try
            End If
            Return Availability.Ready
        End Function

        ''' <summary>The drawn rows of the tree for this installed set, in declared order.</summary>
        Friend Shared Function Build(tree As NavTree, parts As IInstalledParts, strings As IKitStrings,
                                     catalog As KitCatalog,
                                     Optional sectionExpanded As Func(Of String, Boolean?) = Nothing,
                                     Optional expandAll As Boolean = False) As IReadOnlyList(Of NavRailRow)
            Dim result As New List(Of NavRailRow)()
            If tree Is Nothing OrElse tree.Sections Is Nothing Then
                Return New ReadOnlyCollection(Of NavRailRow)(result)
            End If

            For Each section As NavSection In tree.Sections
                If section Is Nothing OrElse section.Entries Is Nothing OrElse section.Entries.Length = 0 Then Continue For
                Dim sectionRows As New List(Of NavRailRow)()

                For Each entry As NavEntry In section.Entries
                    If entry Is Nothing Then Continue For
                    Dim avail As Availability = ResolveEntryState(entry, parts)
                    If avail.State = PartState.Absent Then Continue For

                    Dim page As PageNode = TryCast(entry, PageNode)
                    If page IsNot Nothing Then
                        sectionRows.Add(CreatePageRow(RailRowKind.Page, page, avail))
                        If page.Children IsNot Nothing Then
                            For Each child As PageNode In page.Children
                                If child Is Nothing Then Continue For
                                Dim childAvail As Availability = ResolveEntryState(child, parts)
                                If childAvail.State = PartState.Absent Then Continue For
                                sectionRows.Add(CreatePageRow(RailRowKind.ChildPage, child, childAvail))
                            Next
                        End If
                        Continue For
                    End If

                    Dim jump As JumpNode = TryCast(entry, JumpNode)
                    If jump IsNot Nothing Then
                        sectionRows.Add(CreateJumpRow(jump, strings, catalog))
                    End If
                Next

                If sectionRows.Count > 0 Then
                    If Not String.IsNullOrEmpty(section.Caption) Then
                        For Each sr As NavRailRow In sectionRows
                            sr.IsIndented = True
                            sr.SectionId = section.Id
                        Next
                        Dim isCollapsible As Boolean = section.Collapsible
                        Dim isExpanded As Boolean = True
                        If isCollapsible AndAlso Not expandAll Then
                            Dim remembered As Boolean? = If(sectionExpanded IsNot Nothing, sectionExpanded.Invoke(section.Id), Nothing)
                            isExpanded = If(remembered.HasValue, remembered.Value, section.InitiallyOpen)
                        End If
                        result.Add(New NavRailRow(RailRowKind.Heading, section.Id, ShellRules.PlainCaption(section.Caption)) With {
                            .IsCollapsible = isCollapsible,
                            .IsExpanded = isExpanded,
                            .PageIds = DrawnPageIds(sectionRows)
                        })
                        If isExpanded Then
                            result.AddRange(sectionRows)
                        End If
                    Else
                        For Each sr As NavRailRow In sectionRows
                            sr.SectionId = section.Id
                        Next
                        result.AddRange(sectionRows)
                    End If
                End If
            Next

            Return New ReadOnlyCollection(Of NavRailRow)(result)
        End Function

        ''' <summary>The ids of the Page and ChildPage rows, in drawn order.</summary>
        Friend Shared Function DrawnPageIds(rows As IReadOnlyList(Of NavRailRow)) As IReadOnlyList(Of String)
            Dim ids As New List(Of String)()
            If rows IsNot Nothing Then
                For Each r As NavRailRow In rows
                    If r IsNot Nothing AndAlso (r.Kind = RailRowKind.Page OrElse r.Kind = RailRowKind.ChildPage) Then
                        ids.Add(r.Id)
                    End If
                Next
            End If
            Return New ReadOnlyCollection(Of String)(ids)
        End Function

        ''' <summary>True when both lists have the same Signature sequence.</summary>
        Friend Shared Function SameRows(a As IReadOnlyList(Of NavRailRow), b As IReadOnlyList(Of NavRailRow)) As Boolean
            If Object.ReferenceEquals(a, b) Then Return True
            If a Is Nothing OrElse b Is Nothing Then Return False
            If a.Count <> b.Count Then Return False
            For i As Integer = 0 To a.Count - 1
                Dim ra As NavRailRow = a(i)
                Dim rb As NavRailRow = b(i)
                If ra Is Nothing AndAlso rb Is Nothing Then Continue For
                If ra Is Nothing OrElse rb Is Nothing Then Return False
                If Not String.Equals(ra.Signature, rb.Signature, StringComparison.Ordinal) Then Return False
            Next
            Return True
        End Function

        ''' <summary>The page entry with this id, children included; Nothing when the tree has none.</summary>
        Friend Shared Function FindPage(tree As NavTree, pageId As String) As PageNode
            If tree Is Nothing OrElse tree.Sections Is Nothing OrElse String.IsNullOrEmpty(pageId) Then Return Nothing
            For Each section As NavSection In tree.Sections
                If section Is Nothing OrElse section.Entries Is Nothing Then Continue For
                For Each entry As NavEntry In section.Entries
                    Dim page As PageNode = TryCast(entry, PageNode)
                    If page Is Nothing Then Continue For
                    If String.Equals(page.Id, pageId, StringComparison.Ordinal) Then Return page
                    If page.Children IsNot Nothing Then
                        For Each child As PageNode In page.Children
                            If child IsNot Nothing AndAlso String.Equals(child.Id, pageId, StringComparison.Ordinal) Then
                                Return child
                            End If
                        Next
                    End If
                Next
            Next
            Return Nothing
        End Function

        ''' <summary>The id of the section containing this page (children included); Nothing when not found.</summary>
        Friend Shared Function SectionIdOfPage(tree As NavTree, pageId As String) As String
            If tree Is Nothing OrElse tree.Sections Is Nothing OrElse String.IsNullOrEmpty(pageId) Then Return Nothing
            For Each section As NavSection In tree.Sections
                If section Is Nothing OrElse section.Entries Is Nothing Then Continue For
                For Each entry As NavEntry In section.Entries
                    Dim page As PageNode = TryCast(entry, PageNode)
                    If page Is Nothing Then Continue For
                    If String.Equals(page.Id, pageId, StringComparison.Ordinal) Then Return section.Id
                    If page.Children IsNot Nothing Then
                        For Each child As PageNode In page.Children
                            If child IsNot Nothing AndAlso String.Equals(child.Id, pageId, StringComparison.Ordinal) Then
                                Return section.Id
                            End If
                        Next
                    End If
                Next
            Next
            Return Nothing
        End Function

        Private Shared Function CreatePageRow(kind As RailRowKind, page As PageNode, avail As Availability) As NavRailRow
            Dim row As New NavRailRow(kind, page.Id, ShellRules.PlainCaption(page.Caption)) With {
                .Glyph = page.Glyph,
                .Entry = page,
                .State = avail.State,
                .Reason = avail.Reason,
                .IsIndented = (kind = RailRowKind.ChildPage)
            }
            ApplyBadge(row, page)
            Return row
        End Function

        Private Shared Function CreateJumpRow(jump As JumpNode, strings As IKitStrings, catalog As KitCatalog) As NavRailRow
            Dim tipText As String = Nothing
            If Not String.IsNullOrEmpty(jump.TargetWindow) AndAlso catalog IsNot Nothing AndAlso strings IsNot Nothing Then
                Dim targetSpec As WindowSpec = catalog.Find(jump.TargetWindow)
                If targetSpec IsNot Nothing AndAlso targetSpec.Title IsNot Nothing Then
                    Dim targetTitle As String = ShellRules.PlainCaption(targetSpec.Title.Invoke())
                    tipText = strings.OpensWindowTip(If(targetTitle, ""))
                End If
            End If
            ' A Jump row is drawn as a button: the "opens a window" glyph stands left of the text (owner decision,
            ' 2026-12-02), in the place a tab keeps its own icon; jump.Glyph is not drawn on the rail.
            Dim row As New NavRailRow(RailRowKind.Jump, jump.Id, ShellRules.PlainCaption(jump.Caption)) With {
                .Glyph = "nav.open-external",
                .Entry = jump,
                .State = PartState.Ready,
                .Tip = tipText
            }
            ApplyBadge(row, jump)
            Return row
        End Function

        Private Shared Sub ApplyBadge(row As NavRailRow, entry As NavEntry)
            If entry.Badge IsNot Nothing Then
                Try
                    Dim text As String = entry.Badge.Invoke()
                    row.Badge = If(String.IsNullOrEmpty(text), Nothing, text)
                Catch
                    row.Badge = Nothing
                End Try
            End If
            If entry.BadgeTone IsNot Nothing Then
                Try
                    row.BadgeTone = entry.BadgeTone.Invoke()
                Catch
                    row.BadgeTone = Tone.Neutral
                End Try
            Else
                row.BadgeTone = Tone.Neutral
            End If
        End Sub

    End Class

End Namespace
