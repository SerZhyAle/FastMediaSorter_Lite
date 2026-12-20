Imports System.Collections.ObjectModel
Imports Sza.UiKit.Host

Namespace Model

    ''' <summary>One row a page reset would change: what it holds now and the default it would hold. The texts are for
    ''' the confirmation list, in the person's words; the entry also carries the writes that apply and take back.</summary>
    Public NotInheritable Class PageResetEntry

        Private ReadOnly _apply As Action
        Private ReadOnly _restore As Action
        Private ReadOnly _holdsDefault As Func(Of Boolean)

        Friend Sub New(rowId As String, caption As String, currentText As String, defaultText As String,
                       apply As Action, restore As Action, holdsDefault As Func(Of Boolean))
            Me.RowId = rowId
            Me.Caption = caption
            Me.CurrentText = currentText
            Me.DefaultText = defaultText
            _apply = apply
            _restore = restore
            _holdsDefault = holdsDefault
        End Sub

        Public ReadOnly Property RowId As String
        Public ReadOnly Property Caption As String
        Public ReadOnly Property CurrentText As String
        Public ReadOnly Property DefaultText As String

        Friend Sub WriteDefault()
            _apply.Invoke()
        End Sub

        Friend Sub WriteBack()
            _restore.Invoke()
        End Sub

        ''' <summary>True while the row still holds the default this entry wrote (nothing edited it since).</summary>
        Friend Function HoldsDefault() As Boolean
            Try
                Return _holdsDefault.Invoke()
            Catch
                Return False
            End Try
        End Function
    End Class

    ''' <summary>What a page reset changed, and the way back. Undo writes every row back that still holds the default the
    ''' reset gave it; a row the person changed since is left as they set it.</summary>
    Public NotInheritable Class PageResetUndo

        Private ReadOnly _page As SettingsPage
        Private ReadOnly _written As IReadOnlyList(Of PageResetEntry)
        Private _used As Boolean

        Friend Sub New(page As SettingsPage, written As IReadOnlyList(Of PageResetEntry), failed As Integer)
            _page = page
            _written = written
            Me.FailedCount = failed
        End Sub

        ''' <summary>The rows the reset wrote.</summary>
        Public ReadOnly Property Entries As IReadOnlyList(Of PageResetEntry)
            Get
                Return _written
            End Get
        End Property

        ''' <summary>The rows whose write was refused (a Write that threw); they were left as they were.</summary>
        Public ReadOnly Property FailedCount As Integer

        Public ReadOnly Property IsUsed As Boolean
            Get
                Return _used
            End Get
        End Property

        ''' <summary>Takes the reset back, newest write first. Returns how many rows came back; once only.</summary>
        Public Function Undo() As Integer
            If _used Then Return 0
            _used = True
            Dim restored As Integer = 0
            For i As Integer = _written.Count - 1 To 0 Step -1
                Dim entry As PageResetEntry = _written(i)
                If Not entry.HoldsDefault() Then Continue For
                Try
                    entry.WriteBack()
                    restored += 1
                    PageReset.NotifyCommitted(_page, entry.RowId)
                Catch ex As Exception
                    Diagnostics.Trace.TraceError("Page reset undo {0}: {1}: {2}", entry.RowId, ex.GetType().Name, ex.Message)
                End Try
            Next
            Return restored
        End Function
    End Class

    ''' <summary>"Reset this page": returns every row of a settings page that states a default to that default, in one
    ''' step that can be taken back. A row takes part when it is an at-once value row with a default, a read and a write,
    ''' it is shown and enabled now, and it does not already hold its default. A draft row waits for its own Apply and a
    ''' row with no stated default has nothing to return to, so neither is touched.</summary>
    Public NotInheritable Class PageReset

        Private Sub New()
        End Sub

        ''' <summary>The rows a reset of <paramref name="page"/> would change, in the drawn order.</summary>
        Public Shared Function Plan(page As SettingsPage, parts As IInstalledParts,
                                    Optional words As IKitResetStrings = Nothing) As IReadOnlyList(Of PageResetEntry)
            Dim result As New List(Of PageResetEntry)()
            If page Is Nothing Then Return New ReadOnlyCollection(Of PageResetEntry)(result)
            Dim w As IKitResetStrings = If(words, KitResetWords.Instance)

            If page.State IsNot Nothing Then
                Dim pageState As Availability = Nothing
                Try
                    pageState = page.State.Invoke()
                Catch
                End Try
                If pageState IsNot Nothing AndAlso pageState.State <> PartState.Ready Then
                    Return New ReadOnlyCollection(Of PageResetEntry)(result)
                End If
            End If

            For Each group As SettingGroup In ModelWalk.Groups(page)
                If Not IsShown(group, parts) Then Continue For
                For Each row As SettingBase In ModelWalk.Rows(group)
                    If Not IsOffered(row, parts) Then Continue For
                    Dim entry As PageResetEntry = Nothing
                    Try
                        entry = row.PlanReset(w)
                    Catch ex As Exception
                        Diagnostics.Trace.TraceError("Page reset plan {0}: {1}: {2}", row.Id, ex.GetType().Name, ex.Message)
                    End Try
                    If entry IsNot Nothing Then result.Add(entry)
                Next
            Next
            Return New ReadOnlyCollection(Of PageResetEntry)(result)
        End Function

        ''' <summary>Writes the default of every entry. A Write that throws leaves its row as it was and is counted in
        ''' <see cref="PageResetUndo.FailedCount"/>; the rest go on.</summary>
        Public Shared Function Apply(page As SettingsPage, entries As IReadOnlyList(Of PageResetEntry)) As PageResetUndo
            Dim written As New List(Of PageResetEntry)()
            Dim failed As Integer = 0
            If entries IsNot Nothing Then
                For Each entry As PageResetEntry In entries
                    If entry Is Nothing Then Continue For
                    Try
                        entry.WriteDefault()
                        written.Add(entry)
                        NotifyCommitted(page, entry.RowId)
                    Catch ex As Exception
                        failed += 1
                        Diagnostics.Trace.TraceError("Page reset {0}: {1}: {2}", entry.RowId, ex.GetType().Name, ex.Message)
                    End Try
                Next
            End If
            Return New PageResetUndo(page, New ReadOnlyCollection(Of PageResetEntry)(written), failed)
        End Function

        Friend Shared Sub NotifyCommitted(page As SettingsPage, rowId As String)
            If page Is Nothing OrElse page.AfterCommit Is Nothing Then Return
            Try
                page.AfterCommit.Invoke(rowId)
            Catch ex As Exception
                Diagnostics.Trace.TraceError("Page reset after-commit {0}: {1}: {2}", rowId, ex.GetType().Name, ex.Message)
            End Try
        End Sub

        Private Shared Function IsShown(group As SettingGroup, parts As IInstalledParts) As Boolean
            If group Is Nothing Then Return False
            If ModelWalk.StateOf(group, parts).State <> PartState.Ready Then Return False
            Return group.VisibleWhen Is Nothing OrElse group.VisibleWhen.Invoke()
        End Function

        Private Shared Function IsOffered(row As SettingBase, parts As IInstalledParts) As Boolean
            If row Is Nothing OrElse row.Apply <> ApplyMode.AtOnce Then Return False
            If ModelWalk.StateOf(row, parts).State <> PartState.Ready Then Return False
            If row.VisibleWhen IsNot Nothing AndAlso Not row.VisibleWhen.Invoke() Then Return False
            Return row.EnabledWhen Is Nothing OrElse row.EnabledWhen.Invoke()
        End Function
    End Class

End Namespace
