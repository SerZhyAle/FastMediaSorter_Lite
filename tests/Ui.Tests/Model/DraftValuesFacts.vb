Option Strict On

Imports System.Security
Imports Sza.UiKit.Model
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class DraftValuesFacts

    Private Shared Function MakeSecret(text As String) As SecureString
        Dim s As New SecureString()
        For Each ch As Char In text
            s.AppendChar(ch)
        Next
        s.MakeReadOnly()
        Return s
    End Function

    <Fact>
    Public Sub Pending_values_override_bound_readers_and_clear_when_matching_stored()
        Dim storedPort As Integer = 8080
        Dim storedHost As String = "localhost"
        Dim draft As New DraftValues()
        Dim changeCount As Integer = 0
        AddHandler draft.Changed, Sub(s, e) changeCount += 1

        Assert.Equal(0, draft.Get(Of Integer)("unknown"))
        Assert.Null(draft.Get(Of String)("unknown"))

        draft.Bind("port", Function() storedPort)
        draft.Bind("host", Function() storedHost)
        Assert.Equal(8080, draft.Get(Of Integer)("port"))
        Assert.False(draft.IsChanged("port"))

        draft.SetPending("port", 9090)
        draft.SetPending("host", "127.0.0.1")
        Assert.Equal(9090, draft.Get(Of Integer)("port"))
        Assert.Equal("127.0.0.1", draft.Get(Of String)("host"))
        Assert.Equal(New String() {"port", "host"}, draft.ChangedIds)
        Assert.Equal(2, changeCount)

        draft.SetPending("port", 8080)
        Assert.False(draft.IsChanged("port"))
        Assert.Equal(New String() {"host"}, draft.ChangedIds)
        Assert.Equal(3, changeCount)

        draft.SetPending("port", 8080)
        Assert.Equal(3, changeCount)
    End Sub

    <Fact>
    Public Sub Secrets_are_hidden_from_get_returned_once_and_wiped()
        Dim draft As New DraftValues()
        draft.SetSecret("pin", MakeSecret("1234"))

        Assert.Null(draft.Get(Of String)("pin"))
        Assert.True(draft.IsChanged("pin"))
        Assert.Contains("pin", draft.ChangedIds)

        Dim taken As SecureString = draft.TakeSecret("pin")
        Assert.NotNull(taken)
        Assert.Equal(4, taken.Length)
        Assert.Null(draft.TakeSecret("pin"))

        draft.WipeSecrets()
        Assert.Throws(Of ObjectDisposedException)(Function() taken.Length)

        draft.SetPending("a", 1)
        draft.SetSecret("b", MakeSecret("abcd"))
        draft.Revert()
        Assert.Empty(draft.ChangedIds)
        Assert.False(draft.IsChanged("a"))
        Assert.False(draft.IsChanged("b"))
    End Sub

    <Fact>
    Public Sub DraftResult_refused_preserves_issue_order()
        Assert.True(DraftResult.Applied.IsApplied)
        Assert.Empty(DraftResult.Applied.Issues)

        Dim singleIssue As DraftResult = DraftResult.Refused("Bad port", "port")
        Assert.False(singleIssue.IsApplied)
        Assert.Single(singleIssue.Issues)
        Assert.Equal("port", singleIssue.Issues(0).RowId)
        Assert.Equal("Bad port", singleIssue.Issues(0).Message)

        Dim multi As DraftResult = DraftResult.Refused(New RowIssue() {
            New RowIssue("a", "first"),
            New RowIssue(Nothing, "set error"),
            New RowIssue("b", "second")
        })
        Assert.Equal(3, multi.Issues.Count)
        Assert.Equal("a", multi.Issues(0).RowId)
        Assert.Null(multi.Issues(1).RowId)
        Assert.Equal("b", multi.Issues(2).RowId)
    End Sub

End Class
