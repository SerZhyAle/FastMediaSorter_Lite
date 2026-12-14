Option Strict On

Imports System.Collections.Generic
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Ticket FMSWIN-0400, slice 11-D1: the mapping between the stored resource parameters and the editor's draft
''' (structure sm-folders 5.1, DS-2). Pure values: no fact reads or writes the registry and none builds a form.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class ResourceParamsDraftTests

    Private Shared Function Save(p As ShareRootParams, access As String, Optional soft As Boolean = False) As ShareRootParams
        Return ResourceParamsDraft.Apply(p, access, soft, "", "Photos", "none", New String() {},
                                         True, False, False, False, "", "", 10)
    End Function

    <Fact>
    Public Sub Load_mapping_destination_wins_then_readonly_then_readwrite()
        Assert.Equal("readwrite", ResourceParamsDraft.AccessChoice(New ShareRootParams()))
        Assert.Equal("readonly", ResourceParamsDraft.AccessChoice(New ShareRootParams With {.IsReadOnly = True}))
        Assert.Equal("destination", ResourceParamsDraft.AccessChoice(New ShareRootParams With {.IsDestination = True}))
        ' stored together (an old record): the destination wins, as IsWritable defines it
        Assert.Equal("destination", ResourceParamsDraft.AccessChoice(New ShareRootParams With {.IsDestination = True, .IsReadOnly = True}))
    End Sub

    <Fact>
    Public Sub Save_mapping_sets_the_two_stored_flags_from_the_choice()
        Dim ro As ShareRootParams = Save(New ShareRootParams With {.IsDestination = True}, "readonly")
        Assert.True(ro.IsReadOnly)
        Assert.False(ro.IsDestination)

        Dim dest As ShareRootParams = Save(New ShareRootParams With {.IsReadOnly = True}, "destination")
        Assert.True(dest.IsDestination)
        Assert.False(dest.IsReadOnly)

        Dim rw As ShareRootParams = Save(New ShareRootParams With {.IsReadOnly = True, .IsDestination = True}, "readwrite")
        Assert.False(rw.IsReadOnly)
        Assert.False(rw.IsDestination)
        Assert.True(rw.IsWritable())
    End Sub

    <Theory>
    <InlineData("readwrite")>
    <InlineData("readonly")>
    <InlineData("destination")>
    Public Sub Access_round_trips_through_save_and_load(access As String)
        Dim saved As ShareRootParams = Save(New ShareRootParams(), access)
        Assert.Equal(access, ResourceParamsDraft.AccessChoice(saved))
    End Sub

    <Fact>
    Public Sub Unknown_access_is_saved_as_readwrite()
        Dim p As ShareRootParams = Save(New ShareRootParams With {.IsReadOnly = True}, "bogus")
        Assert.Equal("readwrite", ResourceParamsDraft.AccessChoice(p))
    End Sub

    <Fact>
    Public Sub Soft_hint_is_stored_as_given_even_for_a_destination()
        Dim p As ShareRootParams = Save(New ShareRootParams(), "destination", True)
        Assert.True(p.SoftReadOnly)
        Assert.True(p.SoftReadOnlyInEffect() = False)   ' greyed, never cleared; the destination ignores it
    End Sub

    <Theory>
    <InlineData("readwrite")>
    <InlineData("readonly")>
    <InlineData("destination")>
    Public Sub HasDestinationColor_stays_false(access As String)
        Dim p As ShareRootParams = Save(New ShareRootParams With {.HasDestinationColor = True}, access)
        Assert.False(p.HasDestinationColor)
    End Sub

    <Fact>
    Public Sub Label_is_stored_empty_when_empty_or_equal_to_the_folder_name()
        Dim p As New ShareRootParams With {.Label = "old"}
        Assert.Equal("", ResourceParamsDraft.Apply(p, "readwrite", False, "  Photos ", "Photos", "none", Nothing, True, False, False, False, "", "", 10).Label)
        Assert.Equal("", ResourceParamsDraft.Apply(p, "readwrite", False, "   ", "Photos", "none", Nothing, True, False, False, False, "", "", 10).Label)
        Assert.Equal("Holiday", ResourceParamsDraft.Apply(p, "readwrite", False, " Holiday ", "Photos", "none", Nothing, True, False, False, False, "", "", 10).Label)
    End Sub

    <Fact>
    Public Sub Display_label_falls_back_to_the_folder_name()
        Assert.Equal("Photos", ResourceParamsDraft.DisplayLabel(New ShareRootParams(), "Photos"))
        Assert.Equal("Holiday", ResourceParamsDraft.DisplayLabel(New ShareRootParams With {.Label = "Holiday"}, "Photos"))
    End Sub

    <Fact>
    Public Sub Profile_index_and_save_use_the_token_list()
        Assert.Equal(0, ResourceParamsDraft.ProfileIndex(New ShareRootParams()))
        Assert.Equal(0, ResourceParamsDraft.ProfileIndex(New ShareRootParams With {.Profile = "unknown"}))
        Assert.Equal(2, ResourceParamsDraft.ProfileIndex(New ShareRootParams With {.Profile = "video_library"}))
        Assert.Equal("all_files", ResourceParamsDraft.Apply(New ShareRootParams(), "readwrite", False, "", "F", "all_files", Nothing, True, False, False, False, "", "", 10).Profile)
        Assert.Equal("none", ResourceParamsDraft.Apply(New ShareRootParams(), "readwrite", False, "", "F", "unknown", Nothing, True, False, False, False, "", "", 10).Profile)
    End Sub

    <Fact>
    Public Sub Media_types_load_by_token_and_save_in_given_order()
        Dim p As New ShareRootParams With {.MediaTypes = New List(Of String) From {"pdf", "bogus", "image"}}
        Dim idx As IReadOnlyList(Of Integer) = ResourceParamsDraft.MediaIndexes(p)
        Assert.Equal(New Integer() {5, 0}, idx)

        Dim saved As ShareRootParams = ResourceParamsDraft.Apply(p, "readwrite", False, "", "F", "none",
                                                                 New String() {"image", "video"}, True, False, False, False, "", "", 10)
        Assert.Equal(New String() {"image", "video"}, saved.MediaTypes)
    End Sub

    <Fact>
    Public Sub Plain_fields_comment_pin_and_slideshow_are_stored()
        Dim saved As ShareRootParams = ResourceParamsDraft.Apply(New ShareRootParams(), "readwrite", False, "", "F", "none", Nothing,
                                                                 False, True, True, True, " note ", " 1234 ", 45)
        Assert.False(saved.ScanSubdirectories)
        Assert.True(saved.ShowSubfoldersAsItems)
        Assert.True(saved.ShowHiddenFiles)
        Assert.True(saved.AllFiles)
        Assert.Equal("note", saved.Comment)
        Assert.Equal("1234", saved.AccessPin)
        Assert.Equal(45, saved.SlideshowInterval)
    End Sub

    <Fact>
    Public Sub Apply_returns_a_copy_of_the_edited_record()
        Dim p As New ShareRootParams()
        Dim saved As ShareRootParams = Save(p, "readonly")
        Assert.NotSame(p, saved)
        Assert.True(p.IsReadOnly)
        saved.IsReadOnly = False
        Assert.True(p.IsReadOnly)
    End Sub

    <Theory>
    <InlineData(0, False)>
    <InlineData(1, True)>
    <InlineData(3600, True)>
    <InlineData(3601, False)>
    Public Sub Slideshow_range_is_one_to_3600(seconds As Integer, expected As Boolean)
        Assert.Equal(expected, ResourceParamsDraft.SlideshowInRange(seconds))
    End Sub

    <Fact>
    Public Sub Pin_description_explains_other_devices_without_file_name_or_code_wording()
        Dim saved As String = Localization.CurrentCode
        Try
            For Each code As String In Localization.Codes
                Localization.CurrentCode = code
                Dim text As String = ResourceParamsDialog.PinDescription()
                Assert.False(String.IsNullOrWhiteSpace(text))
                Assert.Contains("PIN", text, StringComparison.OrdinalIgnoreCase)
                Assert.DoesNotContain(".fmscfg", text, StringComparison.OrdinalIgnoreCase)
                Assert.DoesNotContain("fmscfg", text, StringComparison.OrdinalIgnoreCase)
                Assert.DoesNotContain("code", text, StringComparison.OrdinalIgnoreCase)
                Assert.DoesNotContain("код", text, StringComparison.OrdinalIgnoreCase)
            Next
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

End Class
