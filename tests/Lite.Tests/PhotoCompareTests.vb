#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports Xunit

Public Class PhotoCompareTests

    Private Const Tolerance As Double = 0.0001

    ' --- PhotoComparePolicy --------------------------------------------------

    <Fact>
    Public Sub Policy_RequiresExactlyTwoLocalStillImages()
        Dim valid = New List(Of PhotoCompareCandidate) From {
            New PhotoCompareCandidate("D:\Photos\a.jpg", False, False, True),
            New PhotoCompareCandidate("C:\Trips\b.webp", False, False, True)
        }
        Assert.Equal(PhotoCompareEligibility.Eligible, PhotoComparePolicy.Evaluate(valid))
        Assert.Null(PhotoComparePolicy.RefusalText(PhotoCompareEligibility.Eligible))
    End Sub

    <Theory>
    <InlineData(0)>
    <InlineData(1)>
    <InlineData(3)>
    Public Sub Policy_RejectsSelectionCountOtherThanTwo(count As Integer)
        Dim list As New List(Of PhotoCompareCandidate)()
        For i As Integer = 1 To count
            list.Add(New PhotoCompareCandidate($"D:\Photos\img{i}.jpg", False, False, True))
        Next
        Assert.Equal(PhotoCompareEligibility.WrongCount, PhotoComparePolicy.Evaluate(list))
        Assert.False(String.IsNullOrWhiteSpace(PhotoComparePolicy.RefusalText(PhotoCompareEligibility.WrongCount)))
    End Sub

    <Fact>
    Public Sub Policy_RejectsVideoDirectoryLinkRemoteAndEncryptedFiles()
        Assert.Equal(PhotoCompareEligibility.NotStillImage, PhotoComparePolicy.Evaluate(New List(Of PhotoCompareCandidate) From {
            New PhotoCompareCandidate("D:\Photos\a.jpg", False, False, True),
            New PhotoCompareCandidate("D:\Photos\clip.mp4", False, False, True)
        }))
        Assert.Equal(PhotoCompareEligibility.NotStillImage, PhotoComparePolicy.Evaluate(New List(Of PhotoCompareCandidate) From {
            New PhotoCompareCandidate("D:\Photos\a.jpg", False, False, True),
            New PhotoCompareCandidate("D:\Photos\Subfolder", True, False, True)
        }))
        Assert.Equal(PhotoCompareEligibility.NotStillImage, PhotoComparePolicy.Evaluate(New List(Of PhotoCompareCandidate) From {
            New PhotoCompareCandidate("D:\Photos\a.jpg", False, False, True),
            New PhotoCompareCandidate("D:\Photos\link.jpg", False, True, True)
        }))
        Assert.Equal(PhotoCompareEligibility.NotLocalDisk, PhotoComparePolicy.Evaluate(New List(Of PhotoCompareCandidate) From {
            New PhotoCompareCandidate("D:\Photos\a.jpg", False, False, True),
            New PhotoCompareCandidate("\\nas\share\b.jpg", False, False, True)
        }))
        Assert.Equal(PhotoCompareEligibility.NotLocalDisk, PhotoComparePolicy.Evaluate(New List(Of PhotoCompareCandidate) From {
            New PhotoCompareCandidate("D:\Photos\a.jpg", False, False, True),
            New PhotoCompareCandidate("D:\Photos\secret.fd-sec", False, False, True)
        }))
        Assert.Equal(PhotoCompareEligibility.NotLocalDisk, PhotoComparePolicy.Evaluate(New List(Of PhotoCompareCandidate) From {
            New PhotoCompareCandidate("D:\Photos\a.jpg", False, False, True),
            New PhotoCompareCandidate("D:\Photos\archive_entry.jpg", False, False, False)
        }))
    End Sub

    ' --- PhotoCompareMath ----------------------------------------------------

    <Fact>
    Public Sub Math_FitBoundsCenterImageAndHandleDifferentAspectRatios()
        Dim wide As CompareRect = PhotoCompareMath.DisplayedBounds(ComparePaneState.Fit, 4000, 1000, 800.0, 600.0)
        Assert.Equal(0.0, wide.X, 4)
        Assert.Equal(200.0, wide.Y, 4)
        Assert.Equal(800.0, wide.Width, 4)
        Assert.Equal(200.0, wide.Height, 4)

        Dim tall As CompareRect = PhotoCompareMath.DisplayedBounds(ComparePaneState.Fit, 1000, 4000, 800.0, 600.0)
        Assert.Equal(325.0, tall.X, 4)
        Assert.Equal(0.0, tall.Y, 4)
        Assert.Equal(150.0, tall.Width, 4)
        Assert.Equal(600.0, tall.Height, 4)
    End Sub

    <Fact>
    Public Sub Math_ZoomAtPointKeepsCursorPixelPinnedAndClampsToFitAndMax()
        Dim state As ComparePaneState = ComparePaneState.Fit
        Dim anchorX As Double = 240.0
        Dim anchorY As Double = 180.0
        Dim beforeBounds As CompareRect = PhotoCompareMath.DisplayedBounds(state, 1600, 1200, 800.0, 600.0)
        Dim beforeFracX As Double = (anchorX - beforeBounds.X) / beforeBounds.Width
        Dim beforeFracY As Double = (anchorY - beforeBounds.Y) / beforeBounds.Height

        Dim zoomed As ComparePaneState = PhotoCompareMath.ZoomAtPointWithRatio(state, 1600, 1200, 800.0, 600.0, anchorX, anchorY, 2.5)
        Assert.Equal(2.5, zoomed.RelativeZoom, 4)
        Dim afterBounds As CompareRect = PhotoCompareMath.DisplayedBounds(zoomed, 1600, 1200, 800.0, 600.0)
        Dim afterFracX As Double = (anchorX - afterBounds.X) / afterBounds.Width
        Dim afterFracY As Double = (anchorY - afterBounds.Y) / afterBounds.Height
        Assert.True(Math.Abs(beforeFracX - afterFracX) < Tolerance)
        Assert.True(Math.Abs(beforeFracY - afterFracY) < Tolerance)

        Dim overMax As ComparePaneState = PhotoCompareMath.ZoomAtPointWithRatio(zoomed, 1600, 1200, 800.0, 600.0, anchorX, anchorY, 100.0)
        Assert.Equal(PhotoCompareMath.Max_Relative_Zoom, overMax.RelativeZoom, 4)

        Dim belowFit As ComparePaneState = PhotoCompareMath.ZoomAtPointWithRatio(state, 1600, 1200, 800.0, 600.0, anchorX, anchorY, 0.5)
        Assert.True(belowFit.IsAtFit)
    End Sub

    <Fact>
    Public Sub Math_LinkedPanMovesDifferentSizedPhotosByNormalizedFractionAndClampsEdges()
        Dim leftZoomed As New ComparePaneState(3.0, 0.5, 0.5)
        Dim rightZoomed As New ComparePaneState(3.0, 0.5, 0.5)
        Dim normDx As Double = 0.0
        Dim normDy As Double = 0.0

        Dim nextLeft As ComparePaneState = PhotoCompareMath.PanByDelta(leftZoomed, 4000, 3000, 600.0, 450.0, -90.0, -45.0, normDx, normDy)
        Dim nextRight As ComparePaneState = PhotoCompareMath.PanByFraction(rightZoomed, 2000, 1500, 600.0, 450.0, normDx, normDy)

        Assert.Equal(nextLeft.CenterX, nextRight.CenterX, 4)
        Assert.Equal(nextLeft.CenterY, nextRight.CenterY, 4)

        ' Extreme pan clamps inside image bounds rather than drifting off-screen.
        Dim farPan As ComparePaneState = PhotoCompareMath.PanByFraction(nextRight, 2000, 1500, 600.0, 450.0, 10.0, 10.0)
        Dim farBounds As CompareRect = PhotoCompareMath.DisplayedBounds(farPan, 2000, 1500, 600.0, 450.0)
        Assert.True(farBounds.X + farBounds.Width >= 599.5)
        Assert.True(farBounds.Y + farBounds.Height >= 449.5)
    End Sub

    <Fact>
    Public Sub Math_ComputeViewportProjectsVisibleStripWithoutExceedingImageBounds()
        Dim state As New ComparePaneState(4.0, 0.5, 0.5)
        Dim bounds As CompareRect = PhotoCompareMath.DisplayedBounds(state, 4000, 3000, 800.0, 600.0)
        Dim destRect As CompareRect = CompareRect.Empty
        Dim srcPixels As Rectangle = Rectangle.Empty

        PhotoCompareMath.ComputeViewport(bounds, 4000, 3000, 800.0, 600.0, destRect, srcPixels)
        Assert.False(destRect.IsEmpty)
        Assert.True(srcPixels.X >= 0 AndAlso srcPixels.Y >= 0)
        Assert.True(srcPixels.Right <= 4000 AndAlso srcPixels.Bottom <= 3000)
        Assert.True(srcPixels.Width < 1200 AndAlso srcPixels.Height < 900)
    End Sub

End Class

Public Class PhotoCompareDocumentTests

    <Fact>
    Public Sub Document_OpensValidPhotoAndGracefullyReportsMissingSibling()
        Dim folder As String = Path.Combine(Path.GetTempPath(), "fms-cmp-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Dim existingPath As String = Path.Combine(folder, "present.png")
        Dim missingPath As String = Path.Combine(folder, "gone.jpg")
        Try
            Using bmp As New Bitmap(320, 200, PixelFormat.Format32bppArgb)
                bmp.Save(existingPath, ImageFormat.Png)
            End Using

            Using doc As PhotoCompareDocument = PhotoCompareDocument.Open(existingPath, missingPath)
                Assert.True(doc.Left.IsLoaded)
                Assert.Equal(320, doc.Left.PixelWidth)
                Assert.Equal(200, doc.Left.PixelHeight)
                Assert.Contains("present.png", doc.Left.HeaderLine(), StringComparison.Ordinal)
                Assert.Contains("320 x 200", doc.Left.HeaderLine(), StringComparison.Ordinal)

                Assert.False(doc.Right.IsLoaded)
                Assert.Equal(PathFailureKind.Missing, doc.Right.FailureKind)
                Assert.Contains("gone.jpg", doc.Right.FailureTitle(), StringComparison.Ordinal)
                Assert.False(String.IsNullOrWhiteSpace(doc.Right.FailureDetail()))
            End Using

            ' File handle must not be locked after PhotoCompareDocument.Open returns.
            File.Delete(existingPath)
            Assert.False(File.Exists(existingPath))
        Finally
            If Directory.Exists(folder) Then Directory.Delete(folder, True)
        End Try
    End Sub

End Class
#End If
