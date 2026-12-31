#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Linq
Imports Xunit

Public Class ViewerPeerFoldersTests

    Private Shared Function Row(id As String, Optional isProtected As Boolean = False, Optional attached As Boolean = False,
                                Optional supported As Boolean = True) As ViewerPeerFolderRow
        Return New ViewerPeerFolderRow(id, id, isProtected, supported, True, attached)
    End Function

    <Fact>
    Public Sub One_open_folder_opens_directly()
        Dim d = ViewerPeerFolderPolicy.Decide(True, True, False, {Row("a")})
        Assert.Equal(ViewerPeerFolderAction.OpenDirect, d.Action)
    End Sub

    <Fact>
    Public Sub Four_folders_are_all_offered()
        Dim d = ViewerPeerFolderPolicy.Decide(True, True, False, {Row("a", attached:=True), Row("b"), Row("c"), Row("d")})
        Assert.Equal(ViewerPeerFolderAction.Choose, d.Action)
        Assert.Equal({"a", "b", "c", "d"}, d.Rows.Select(Function(r) r.ResourceId).ToArray())
    End Sub

    <Fact>
    Public Sub Two_protected_folders_are_offered_locked()
        Dim d = ViewerPeerFolderPolicy.Decide(True, True, False, {Row("a", True), Row("b", True)})
        Assert.Equal(ViewerPeerFolderAction.Choose, d.Action)
        Assert.All(d.Rows, Sub(r) Assert.True(r.IsProtected))
    End Sub

    <Fact>
    Public Sub One_protected_folder_is_offered_unless_attached()
        Assert.Equal(ViewerPeerFolderAction.Choose, ViewerPeerFolderPolicy.Decide(True, True, False, {Row("a", True)}).Action)
        Assert.Equal(ViewerPeerFolderAction.OpenDirect, ViewerPeerFolderPolicy.Decide(True, True, False, {Row("a", True, True)}).Action)
    End Sub

    <Fact>
    Public Sub Nothing_to_open_names_its_reason()
        Assert.Equal(ViewerPeerFolderReason.NoFolders, ViewerPeerFolderPolicy.Decide(True, True, False, Nothing).Reason)
        Assert.Equal(ViewerPeerFolderReason.Unsupported, ViewerPeerFolderPolicy.Decide(True, True, False, {Row("a", supported:=False)}).Reason)
        Assert.Equal(ViewerPeerFolderReason.Offline, ViewerPeerFolderPolicy.Decide(True, False, False, {Row("a")}).Reason)
        Assert.Equal(ViewerPeerFolderReason.SharePaused, ViewerPeerFolderPolicy.Decide(True, False, True, {Row("a")}).Reason)
        Assert.Equal(ViewerPeerFolderReason.NoServer, ViewerPeerFolderPolicy.Decide(False, False, False, Nothing).Reason)
    End Sub

    <Fact>
    Public Sub An_offline_computer_keeps_its_attached_folder()
        Dim d = ViewerPeerFolderPolicy.Decide(True, False, False, {Row("a", attached:=True), Row("b")})
        Assert.Equal(ViewerPeerFolderAction.OpenDirect, d.Action)
        Assert.Equal("a", d.Rows(0).ResourceId)
    End Sub

    ' FMSWIN-1453: "Open files" holds the first file until the person asks for it.
    <Fact>
    Public Sub Holding_a_folder_shows_and_fetches_nothing()
        Dim source As String = ReadSource("Main_Form.HeldFolder.vb")
        Dim hold As Integer = source.IndexOf("Private Sub EnterHeldFolder(", StringComparison.Ordinal)
        Dim body As String = source.Substring(hold, source.IndexOf("End Sub", hold, StringComparison.Ordinal) - hold)
        Assert.DoesNotContain("ReadShowMediaFile", body)
        Assert.DoesNotContain("EnsureLocal", body)
        Assert.Contains("holdFirstFile:=True", ReadSource(IO.Path.Combine("Ui", "Viewer", "Dialogs", "ViewerPeerFilesDialog.vb")))
    End Sub

    Private Shared Function ReadSource(relativePath As String) As String
        Dim dir As New IO.DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            Dim candidate As String = IO.Path.Combine(dir.FullName, "src", relativePath)
            If IO.File.Exists(candidate) Then Return IO.File.ReadAllText(candidate)
            dir = dir.Parent
        End While
        Throw New IO.FileNotFoundException(relativePath)
    End Function

End Class
#End If
