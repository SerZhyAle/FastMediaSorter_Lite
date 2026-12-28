Imports System.Collections.ObjectModel
Imports System.Globalization
Imports System.Windows.Threading
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Shell

    Friend NotInheritable Class SearchHit
        Public Sub New(pageId As String, groupId As String, rowId As String)
            Me.PageId = If(pageId, "")
            Me.GroupId = groupId
            Me.RowId = rowId
        End Sub

        Public ReadOnly Property PageId As String
        Public ReadOnly Property GroupId As String
        Public ReadOnly Property RowId As String
        Public Property Caption As String
        Public Property PageCaption As String
        Public Property GroupCaption As String
        Public Property Glyph As String
        Public Property Reason As String
        Public Property Jump As JumpNode
        Friend Property Hint As String
        Friend Property Options As IEnumerable(Of String)
    End Class

    Friend NotInheritable Class SearchIndex

        Private ReadOnly _host As IKitHost
        Private ReadOnly _catalog As KitCatalog
        Private ReadOnly _entries As New List(Of SearchHit)()
        Private ReadOnly _pending As New Queue(Of NavEntry)()
        Private _isComplete As Boolean
        Private _generation As Integer
        Private _pendingOp As DispatcherOperation

        Friend Sub New(host As IKitHost, catalog As KitCatalog)
            If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))
            _host = host
            _catalog = catalog
        End Sub

        Friend ReadOnly Property IsComplete As Boolean
            Get
                Return _isComplete
            End Get
        End Property

        Friend ReadOnly Property Count As Integer
            Get
                Return _entries.Count
            End Get
        End Property

        Friend Sub Begin(tree As NavTree, dispatcher As Dispatcher)
            Drop()
            If tree Is Nothing OrElse tree.Sections Is Nothing Then
                _isComplete = True
                Return
            End If

            For Each section As NavSection In tree.Sections
                If section Is Nothing OrElse section.Entries Is Nothing Then Continue For
                For Each entry As NavEntry In section.Entries
                    If entry Is Nothing Then Continue For
                    Dim avail As Availability = NavRailBuilder.ResolveEntryState(entry, _host.Parts)
                    If avail.State = PartState.Absent Then Continue For
                    _pending.Enqueue(entry)
                    Dim page As PageNode = TryCast(entry, PageNode)
                    If page IsNot Nothing AndAlso page.Children IsNot Nothing Then
                        For Each child As PageNode In page.Children
                            If child Is Nothing Then Continue For
                            Dim childAvail As Availability = NavRailBuilder.ResolveEntryState(child, _host.Parts)
                            If childAvail.State = PartState.Absent Then Continue For
                            _pending.Enqueue(child)
                        Next
                    End If
                Next
            Next

            If _pending.Count = 0 Then
                _isComplete = True
                Return
            End If

            If dispatcher IsNot Nothing Then
                ScheduleNext(dispatcher, _generation)
            End If
        End Sub

        Friend Sub Drop()
            _generation += 1
            Dim op As DispatcherOperation = _pendingOp
            _pendingOp = Nothing
            If op IsNot Nothing AndAlso op.Status = DispatcherOperationStatus.Pending Then
                op.Abort()
            End If
            _entries.Clear()
            _pending.Clear()
            _isComplete = False
        End Sub

        Friend Sub AddSyntheticEntries(entries As IEnumerable(Of SearchHit))
            If entries Is Nothing Then Return
            _entries.AddRange(entries)
            _isComplete = True
        End Sub

        Friend Function Find(query As String, limit As Integer) As IReadOnlyList(Of SearchHit)
            EnsureComplete()
            Dim results As New List(Of SearchHit)()
            If String.IsNullOrWhiteSpace(query) OrElse limit <= 0 Then
                Return New ReadOnlyCollection(Of SearchHit)(results)
            End If

            For Each entry As SearchHit In _entries
                If _host.SearchMatches(query, If(entry.Caption, ""), If(entry.Hint, ""), If(entry.Options, Array.Empty(Of String)())) Then
                    results.Add(entry)
                    If results.Count >= limit Then Exit For
                End If
            Next

            Return New ReadOnlyCollection(Of SearchHit)(results)
        End Function

        Friend Function ToRows(hits As IReadOnlyList(Of SearchHit), query As String) As IReadOnlyList(Of NavRailRow)
            Dim rows As New List(Of NavRailRow)()
            If hits Is Nothing OrElse hits.Count = 0 Then
                Dim emptyText As String = If(_host.Strings IsNot Nothing, _host.Strings.NothingFound, "NothingFound")
                rows.Add(New NavRailRow(RailRowKind.Heading, "@nothing-found", emptyText))
                Return New ReadOnlyCollection(Of NavRailRow)(rows)
            End If

            Dim trimmed As String = If(query, "").Trim()
            Dim culture As CultureInfo = If(_host.UiCulture, CultureInfo.CurrentUICulture)

            For Each h As SearchHit In hits
                Dim rawCaption As String = If(h.Caption, "")
                Dim isPageOrJump As Boolean = String.IsNullOrEmpty(h.RowId) AndAlso String.IsNullOrEmpty(h.GroupId)
                Dim detailPage As String = If(isPageOrJump, Nothing, h.PageCaption)
                Dim detailGroup As String = If(isPageOrJump, Nothing, h.GroupCaption)
                Dim caption As String = rawCaption
                If String.IsNullOrWhiteSpace(caption) Then
                    If Not String.IsNullOrWhiteSpace(h.GroupCaption) Then
                        caption = h.GroupCaption
                        detailGroup = Nothing
                    ElseIf Not String.IsNullOrWhiteSpace(h.PageCaption) Then
                        caption = h.PageCaption
                        detailPage = Nothing
                    End If
                End If
                If Not isPageOrJump AndAlso String.IsNullOrWhiteSpace(rawCaption) AndAlso
                   Not String.IsNullOrEmpty(detailPage) AndAlso
                   String.Equals(caption.Trim(), detailPage.Trim(), StringComparison.CurrentCultureIgnoreCase) Then
                    detailPage = Nothing
                End If

                Dim startIdx As Integer = -1
                Dim matchLen As Integer = 0
                If trimmed.Length > 0 AndAlso caption.Length > 0 Then
                    startIdx = culture.CompareInfo.IndexOf(caption, trimmed, CompareOptions.IgnoreCase Or CompareOptions.IgnoreNonSpace)
                    If startIdx >= 0 Then
                        matchLen = Math.Min(trimmed.Length, caption.Length - startIdx)
                    End If
                End If

                Dim hitId As String = "hit." & h.PageId & "." & If(Not String.IsNullOrEmpty(h.RowId), h.RowId, If(h.GroupId, ""))
                Dim row As New NavRailRow(RailRowKind.Hit, hitId, caption) With {
                    .Glyph = h.Glyph,
                    .Hit = h,
                    .MarkStart = If(startIdx >= 0, startIdx, 0),
                    .MarkLength = matchLen,
                    .DetailPage = detailPage,
                    .DetailGroup = detailGroup,
                    .Reason = h.Reason
                }
                rows.Add(row)
            Next

            Return New ReadOnlyCollection(Of NavRailRow)(rows)
        End Function

        Private Sub ScheduleNext(dispatcher As Dispatcher, gen As Integer)
            _pendingOp = dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                                                New Action(Sub()
                                                               _pendingOp = Nothing
                                                               If gen <> _generation OrElse _isComplete Then Return
                                                               If _pending.Count > 0 Then
                                                                   IndexOne(_pending.Dequeue())
                                                               End If
                                                               If gen <> _generation Then Return
                                                               If _pending.Count = 0 Then
                                                                   _isComplete = True
                                                               Else
                                                                   ScheduleNext(dispatcher, gen)
                                                               End If
                                                           End Sub))
        End Sub

        Private Sub EnsureComplete()
            While _pending.Count > 0
                IndexOne(_pending.Dequeue())
            End While
            _isComplete = True
        End Sub

        Private Sub IndexOne(entry As NavEntry)
            Dim avail As Availability = NavRailBuilder.ResolveEntryState(entry, _host.Parts)
            If avail.State = PartState.Absent Then Return

            Dim reason As String = If(avail.State = PartState.Off OrElse avail.State = PartState.Restricted, avail.Reason, Nothing)

            Dim page As PageNode = TryCast(entry, PageNode)
            If page IsNot Nothing Then
                Dim pageCaption As String = If(ShellRules.PlainCaption(page.Caption), "")
                _entries.Add(New SearchHit(page.Id, Nothing, Nothing) With {
                    .Caption = pageCaption,
                    .PageCaption = pageCaption,
                    .Glyph = page.Glyph,
                    .Hint = page.Purpose,
                    .Options = page.Keywords,
                    .Reason = reason
                })

                IndexPageRows(page, pageCaption, reason)
                Return
            End If

            Dim jump As JumpNode = TryCast(entry, JumpNode)
            If jump IsNot Nothing Then
                Dim jumpCaption As String = If(ShellRules.PlainCaption(jump.Caption), "")
                _entries.Add(New SearchHit(jump.Id, Nothing, Nothing) With {
                    .Caption = jumpCaption,
                    .PageCaption = jumpCaption,
                    .Glyph = jump.Glyph,
                    .Options = jump.Keywords,
                    .Jump = jump
                })
            End If
        End Sub

        ''' <summary>Walks SettingsPage groups and rows directly until 03-D ModelWalk.SearchEntries lands.</summary>
        Private Sub IndexPageRows(page As PageNode, pageCaption As String, pageReason As String)
            If page.Content Is Nothing Then Return
            Dim content As PageContent = Nothing
            Try
                content = page.Content.Invoke()
            Catch
                Return
            End Try
            Dim sp As SettingsPage = TryCast(content, SettingsPage)
            If sp Is Nothing OrElse sp.Groups Is Nothing Then Return

            For Each grp As SettingGroup In sp.Groups
                If grp Is Nothing Then Continue For
                If Not String.IsNullOrEmpty(grp.Part) AndAlso (_host.Parts Is Nothing OrElse Not _host.Parts.Has(grp.Part)) Then Continue For
                Dim grpAvail As Availability = Availability.Ready
                If grp.Availability IsNot Nothing Then
                    Try
                        Dim a = grp.Availability.Invoke()
                        If a IsNot Nothing Then grpAvail = a
                    Catch
                    End Try
                End If
                If grpAvail.State = PartState.Absent Then Continue For

                Dim grpCaption As String = If(ShellRules.PlainCaption(grp.Caption), "")
                Dim grpReason As String = If(grpAvail.State = PartState.Off OrElse grpAvail.State = PartState.Restricted, grpAvail.Reason, pageReason)

                If grp.Rows Is Nothing Then Continue For
                For Each row As SettingBase In grp.Rows
                    If row Is Nothing Then Continue For
                    If Not String.IsNullOrEmpty(row.Part) AndAlso (_host.Parts Is Nothing OrElse Not _host.Parts.Has(row.Part)) Then Continue For
                    Dim rowAvail As Availability = Availability.Ready
                    If row.Availability IsNot Nothing Then
                        Try
                            Dim a = row.Availability.Invoke()
                            If a IsNot Nothing Then rowAvail = a
                        Catch
                        End Try
                    End If
                    If rowAvail.State = PartState.Absent Then Continue For

                    Dim rowReason As String = If(rowAvail.State = PartState.Off OrElse rowAvail.State = PartState.Restricted, rowAvail.Reason, grpReason)
                    _entries.Add(New SearchHit(page.Id, grp.Id, row.Id) With {
                        .Caption = If(ShellRules.PlainCaption(row.Caption), ""),
                        .PageCaption = pageCaption,
                        .GroupCaption = grpCaption,
                        .Glyph = page.Glyph,
                        .Hint = row.Description,
                        .Options = row.Keywords,
                        .Reason = rowReason
                    })
                Next
            Next
        End Sub

    End Class

End Namespace
