#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Xunit

''' <summary>FMSWIN-0479 / 21-G2: one-shot PendingResourceDraft handoff from the viewer path bar to res_Edit.</summary>
Public NotInheritable Class PendingResourceDraftTests

    <Fact>
    Public Sub Hold_sets_HasDraft_and_Take_returns_it_once()
        Dim draft As New ResourceDescriptor With {
            .Id = "draft-1",
            .Kind = ResourceKind.Sftp,
            .Host = "host.invalid",
            .Port = 22,
            .UserName = "user",
            .RootPath = "/"}
        PendingResourceDraft.Hold(draft)
        Try
            Assert.True(PendingResourceDraft.HasDraft)
            Dim first As ResourceDescriptor = PendingResourceDraft.Take()
            Assert.Same(draft, first)
            Assert.False(PendingResourceDraft.HasDraft)
            Assert.Null(PendingResourceDraft.Take())
        Finally
            PendingResourceDraft.Hold(Nothing)
        End Try
    End Sub

    <Fact>
    Public Sub Hold_Nothing_clears_HasDraft()
        PendingResourceDraft.Hold(New ResourceDescriptor With {.Host = "a.invalid"})
        PendingResourceDraft.Hold(Nothing)
        Assert.False(PendingResourceDraft.HasDraft)
        Assert.Null(PendingResourceDraft.Take())
    End Sub

End Class
#End If
