#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports Xunit

''' <summary>
''' The file-type and history decisions moved out of <c>File_Types_Form</c> and <c>History_Form</c> into
''' <c>ExtensionListModel</c>, <c>FileTypeRules</c> and <c>RecentHistoryModel</c> (FMSWIN-0393 specs/21 slice 21-A1).
''' Modern-only like the classes: on the net48 leg this file compiles to nothing.
''' </summary>
Public Class SettingsLogicFileTypeHistoryTests

    Private Shared Function Sample() As ExtensionListModel
        Return New ExtensionListModel(New List(Of KeyValuePair(Of String, String())) From {
            New KeyValuePair(Of String, String())("Images", {".jpg", ".png"}),
            New KeyValuePair(Of String, String())("Video", {".mp4"}),
            New KeyValuePair(Of String, String())("Empty", New String() {})})
    End Function

    <Fact>
    Public Sub The_rows_keep_the_group_order_and_skip_an_empty_group()
        Dim model As ExtensionListModel = Sample()
        Assert.Equal({".jpg", ".png", ".mp4"}, model.Rows().Select(Function(row) row.Extension).ToArray())
        Assert.Equal({"Images", "Video"}, model.KindIds().ToArray())
        Assert.Equal("Video", model.Rows()(2).Kind)
    End Sub

    <Fact>
    Public Sub All_ticked_stores_the_empty_list()
        Dim model As ExtensionListModel = Sample()
        Assert.True(model.Verdict({".jpg", ".png", ".mp4"}).CanAccept)
        Assert.Equal("", model.StoredValue({".jpg", ".png", ".mp4"}))
        Assert.Equal(".jpg;.mp4", model.StoredValue({".jpg", ".mp4"}))
    End Sub

    <Fact>
    Public Sub Nothing_ticked_is_refused()
        Dim model As ExtensionListModel = Sample()
        Assert.False(model.Verdict(New String() {}).CanAccept)
    End Sub

    <Fact>
    Public Sub The_stored_empty_filter_ticks_every_extension()
        Dim model As ExtensionListModel = Sample()
        Assert.Equal(3, model.TickedOnOpen(New String() {}).Count)
        Dim subset As HashSet(Of String) = model.TickedOnOpen({".PNG"})
        Assert.Single(subset)
        Assert.Contains(".png", subset)
    End Sub

    <Theory>
    <InlineData("")>
    <InlineData("   ")>
    <InlineData(".jpg")>
    <InlineData(".jpg;.png")>
    <InlineData(".jpg .png")>
    <InlineData("jpg")>
    <InlineData(".jpg;png")>
    <InlineData("..jpg")>
    <InlineData(".tar-gz")>
    <InlineData("картинки")>
    Public Sub Is_extension_list_agrees_with_the_search_rules(text As String)
        Assert.Equal(SettingsSearchRules.IsExtensionList(text), FileTypeRules.IsExtensionList(text))
    End Sub

    <Fact>
    Public Sub Rows_are_newest_first_whichever_way_a_list_is_stored()
        ' Files are stored newest LAST, folders newest FIRST.
        Dim history As New RecentHistoryModel({"C:\a\old.jpg", "C:\a\new.jpg"}, {"D:\newest", "D:\older"})
        Assert.Equal({"C:\a\new.jpg", "C:\a\old.jpg"}, history.Rows(False).Select(Function(row) row.Path).ToArray())
        Assert.Equal({"D:\newest", "D:\older"}, history.Rows(True).Select(Function(row) row.Path).ToArray())
        Dim first As HistoryRow = history.Rows(False)(0)
        Assert.Equal("new.jpg", first.Name)
        Assert.Equal("C:\a", first.Folder)
        Assert.False(first.IsFolder)
        Assert.True(history.Rows(True)(0).IsFolder)
    End Sub

    <Fact>
    Public Sub Remove_and_clear_change_only_their_list()
        Dim history As New RecentHistoryModel({"C:\same", "C:\file.jpg"}, {"C:\same", "D:\folder"})
        history.Remove({"C:\same"}, folders:=False)
        Assert.Equal({"C:\file.jpg"}, history.Files().ToArray())
        Assert.Equal({"C:\same", "D:\folder"}, history.Folders().ToArray())

        history.Clear(folders:=True)
        Assert.Empty(history.Folders())
        Assert.Equal({"C:\file.jpg"}, history.Files().ToArray())
    End Sub

    <Fact>
    Public Sub The_model_works_on_copies_of_the_lists()
        Dim files As New List(Of String) From {"C:\x.jpg"}
        Dim history As New RecentHistoryModel(files, Nothing)
        history.Clear(folders:=False)
        Assert.Single(files)
        Assert.Empty(history.Folders())
    End Sub

End Class
#End If
