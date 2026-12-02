#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Fms.UiKit.Model
Imports fmsl
Imports Ui.Tests.Fixtures
Imports Xunit
Imports Gdi = System.Drawing
Imports GdiImaging = System.Drawing.Imaging

Namespace FilePanel

    ''' <summary>Slice 23-R: the thumbnails mode of window <c>files</c> and its pictures.</summary>
    <Collection("UiSerial")>
    <Trait("Kind", "UiModel")>
    <Trait("Window", "files")>
    Public Class FilePanelThumbnailFacts

        <Fact>
        Public Sub Choosing_thumbnails_writes_the_pane_value_and_the_grid_value()
            InPanel(False,
                Sub(ctx, panel)
                    Dim prefs = ctx.Files.Preferences()
                    Dim mode = Row(Of ChoiceSetting)(ctx, panel.PaneA, "view.mode")
                    Assert.Equal(New String() {"details", "list", "thumbs"},
                                 mode.Choices.Invoke().Select(Function(item) item.Id).ToArray())

                    mode.Write.Invoke("thumbs")

                    Assert.Equal("thumbs", prefs.FilesPaneModeA)
                    Assert.Equal("grid", prefs.PanelViewMode)
                    Assert.Equal("grid", prefs.FileManagerViewMode)
                    Assert.Equal("thumbs", mode.Read.Invoke())
                    Assert.Equal("details", prefs.FilesPaneModeB)
                    Assert.Equal(ListPresentation.Tiles, FilePanelWindow.PaneList(ctx, panel.PaneA).DefaultPresentation)
                End Sub)
        End Sub

        <Fact>
        Public Sub The_cycle_command_walks_the_three_modes()
            InPanel(False,
                Sub(ctx, panel)
                    Dim prefs = ctx.Files.Preferences()
                    For Each expected As String In {"list", "thumbs", "details"}
                        Dim run As Task = panel.InvokeAsync("view.cycle")
                        Assert.Equal(expected, prefs.FilesPaneModeA)
                    Next
                End Sub)
        End Sub

        <Fact>
        Public Sub The_size_row_stores_one_of_the_four_tiers()
            InPanel(False,
                Sub(ctx, panel)
                    Dim prefs = ctx.Files.Preferences()
                    Dim size = Row(Of ChoiceSetting)(ctx, panel.PaneA, "view.thumb_size")
                    Assert.Equal(New String() {"96", "128", "192", "256"},
                                 size.Choices.Invoke().Select(Function(item) item.Id).ToArray())
                    Assert.Equal(FilePanelThumbnails.ResolveSize(prefs).ToString(), size.Read.Invoke())

                    size.Write.Invoke("192")

                    Assert.Equal(192, prefs.PanelThumbnailSize)
                    Assert.Equal("192", size.Read.Invoke())
                End Sub)
        End Sub

        <Fact>
        Public Sub The_size_in_force_is_always_a_tier()
            For Each stored As Integer In {0, 96, 128, 192, 256}
                Dim size As Integer = FilePanelThumbnails.ResolveSize(New ModernViewerPreferences With {.PanelThumbnailSize = stored})
                Assert.Contains(size, ModernViewerPreferences.PanelThumbnailTiers)
                If stored > 0 Then Assert.Equal(stored, size)
            Next
        End Sub

        <Fact>
        Public Sub A_row_without_a_thumbnail_is_asked_for_nothing()
            InPanel(True,
                Sub(ctx, panel)
                    Dim spec = FilePanelWindow.PaneList(ctx, panel.PaneA)
                    Dim refused As New PanelFileRow With {.Path = "D:\Photos\2026\TRACK_0007.mp3", .AllowThumbnail = False}

                    Dim none = spec.Image.Invoke(refused, 96, CancellationToken.None)

                    Assert.True(none.IsCompletedSuccessfully)
                    Assert.Null(none.Result)
                    Assert.Equal(0, panel.Thumbnails.WaitingCount)
                    Assert.Equal("TRACK_0007.mp3", spec.TileCaption.Invoke(refused))

                    Dim shown = spec.Image.Invoke(New PanelFileRow With {.Path = "D:\Photos\2026\IMG_0001.jpg"},
                                                  96, CancellationToken.None)
                    Assert.True(shown.IsCompletedSuccessfully)
                    Assert.True(shown.Result.IsFrozen)
                End Sub)
        End Sub

        <Theory>
        <InlineData(GdiImaging.PixelFormat.Format32bppPArgb)>
        <InlineData(GdiImaging.PixelFormat.Format24bppRgb)>
        Public Sub A_bitmap_becomes_a_frozen_source_of_its_pixel_size(format As GdiImaging.PixelFormat)
            Using bitmap As New Gdi.Bitmap(37, 21, format)
                bitmap.SetPixel(0, 0, Gdi.Color.FromArgb(255, 10, 20, 30))

                Dim source = DirectCast(FilePanelThumbnails.ToImageSource(bitmap), BitmapSource)

                Assert.True(source.IsFrozen)
                Assert.Equal(37, source.PixelWidth)
                Assert.Equal(21, source.PixelHeight)
                Dim first(3) As Byte
                source.CopyPixels(New System.Windows.Int32Rect(0, 0, 1, 1), first, 4, 0)
                Assert.Equal(New Byte() {30, 20, 10, 255}, first)
            End Using
        End Sub

        <Fact>
        Public Sub A_withdrawn_request_leaves_the_queue_and_the_end_of_the_session_releases_the_rest()
            ' A row whose file does not exist: the worker finds nothing, whichever side of the withdrawal it runs on.
            InPanel(False,
                Sub(ctx, panel)
                    Dim pictures = panel.Thumbnails
                    Using cancel As New CancellationTokenSource()
                        Dim missing As New PanelFileRow With {.Path = "Q:\fms-no-such-folder\a.jpg"}
                        Dim asked = pictures.ImageAsync(missing, 96, cancel.Token)
                        cancel.Cancel()
                        Assert.True(asked.IsCompleted)
                        Assert.True(asked.IsCanceled OrElse asked.Result Is Nothing)
                        Assert.Equal(0, pictures.WaitingCount)
                    End Using

                    panel.EndSession()

                    Assert.True(pictures.IsDisposed)
                    Dim late = pictures.ImageAsync(New PanelFileRow With {.Path = "Q:\fms-no-such-folder\b.jpg"},
                                                   96, CancellationToken.None)
                    Assert.True(late.IsCompletedSuccessfully)
                    Assert.Null(late.Result)
                End Sub)
        End Sub

        Private Shared Function Row(Of T As SettingBase)(ctx As ViewerPageContext, pane As PaneModel, id As String) As T
            Return DirectCast(FilePanelView.Rows(ctx, pane).Single(Function(item) item.Id = id), T)
        End Function

        Private Shared Sub InPanel(isProbe As Boolean, body As Action(Of ViewerPageContext, FilePanelController))
            Dim ctx = ViewerFixture.Context("default")
            Dim panel As New FilePanelController(ctx, isProbe:=isProbe)
            ctx.Panel = panel
            Try
                body.Invoke(ctx, panel)
            Finally
                panel.EndSession()
            End Try
        End Sub

    End Class

End Namespace
#End If
