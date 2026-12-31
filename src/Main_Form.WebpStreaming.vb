#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms

''' <summary>
''' Drives bounded-memory, frame-by-frame streaming playback for animated WEBP files
''' when the FFmpeg video route is unavailable, disabled, or falls back.
''' Preserves zoom/pan viewport, perspective bars (from a first-frame snapshot),
''' rotation/flip hold, "Replace with video" metadata, and immediate stop on navigation.
''' </summary>
Partial Public Class Main_Form

    Private webp_Stream_Session As WebpAnimationSession
    Private webp_Stream_Info As StagedInfo
    Private webp_Stream_Path As String = ""
    Private webp_Stream_Generation As Integer = 0
    Private webp_Stream_Box_Index As Integer = 0
    Private webp_Stream_Preview_Ref As Image = Nothing
    Private webp_Stream_First_Frame_Snapshot As Bitmap = Nothing
    Private webp_Stream_Presented_Bitmap As Bitmap = Nothing
    Private WithEvents webp_Stream_Timer As New System.Windows.Forms.Timer() With {.Interval = WebpAnimationSession.Default_Waiting_Poll_Ms}

    ''' <summary>True while a streaming WEBP session is active (playing or completed and holding its final frame).</summary>
    Friend Function IsWebpStreamingActive() As Boolean
        Return webp_Stream_Session IsNot Nothing
    End Function

    ''' <summary>The staged animation metadata for the active streaming WEBP session, or Nothing.</summary>
    Friend Function WebpStreamingStagedInfo() As StagedInfo
        Return webp_Stream_Info
    End Function

    ''' <summary>True when <paramref name="picture"/> is either the initial preview or the current presented frame of the active session.</summary>
    Friend Function IsWebpStreamingImage(picture As Image) As Boolean
        Return webp_Stream_Session IsNot Nothing AndAlso
               picture IsNot Nothing AndAlso
               (Object.ReferenceEquals(picture, webp_Stream_Presented_Bitmap) OrElse
                Object.ReferenceEquals(picture, webp_Stream_Preview_Ref))
    End Function

    ''' <summary>Returns the detached first-frame snapshot for perspective bar sampling while streaming, or Nothing.</summary>
    Friend Function WebpStreamingFirstFrameSnapshot(picture As Image) As Bitmap
        If webp_Stream_First_Frame_Snapshot IsNot Nothing AndAlso IsWebpStreamingImage(picture) Then
            Return webp_Stream_First_Frame_Snapshot
        End If
        Return Nothing
    End Function

    ''' <summary>True when the active streaming WEBP session owns <paramref name="boxIndex"/>.</summary>
    Friend Function IsWebpStreamingBox(boxIndex As Integer) As Boolean
        Return webp_Stream_Session IsNot Nothing AndAlso webp_Stream_Box_Index = boxIndex
    End Function

    Private Function WebpStreamingBox() As HqPictureBox
        If webp_Stream_Box_Index = 1 Then Return Picture_Box_1
        If webp_Stream_Box_Index = 2 Then Return Picture_Box_2
        Return Nothing
    End Function

    Private Function IsWebpStreamingBoxVisible() As Boolean
        If webp_Stream_Box_Index = 1 Then Return is_PictureBox1_Visible
        If webp_Stream_Box_Index = 2 Then Return is_PictureBox2_Visible
        Return False
    End Function

    ''' <summary>
    ''' Attempts to start frame-by-frame streaming playback for an animated WEBP file in the active picture box.
    ''' Returns True if the streaming session took over playback.
    ''' </summary>
    Private Function TryStartWebpStreaming(picture As Image, info As StagedInfo, filePath As String, generation As Integer) As Boolean
        If IsDisposed OrElse Disposing Then Return False
        If picture Is Nothing OrElse info Is Nothing OrElse String.IsNullOrEmpty(filePath) Then Return False
        If generation <> media_Generation Then Return False
        If IsSecureContentOnScreen() Then Return False
        If AnimationVideoPolicy.KindOfExtension(Path.GetExtension(filePath)) <> AnimationVideoKind.Webp Then Return False
        If DecodeBudget.Classify(info.Width, info.Height, 1L) = BudgetVerdict.FrameTooLarge Then Return False

        Dim boxIndex As Integer = BoxShowing(picture)
        If boxIndex = 0 Then Return False

        StopWebpStreaming(keepCurrentFrame:=False)

        Dim session As WebpAnimationSession = WebpAnimationSession.TryOpenFile(filePath)
        If session Is Nothing Then Return False

        Dim snapshot As Bitmap = CaptureFirstFrameBitmap(picture)
        ForgetBoxOrigin(boxIndex)

        If animation_Upgrade.Phase <> AnimationUpgradePhase.None Then
            animation_Upgrade.Leave()
        End If
        animation_Preview_Info = Nothing
        RestoreAnimationStatus()

        webp_Stream_Session = session
        webp_Stream_Info = New StagedInfo(
            session.CanvasWidth,
            session.CanvasHeight,
            session.FrameCount,
            session.TotalDurationMs,
            session.HasAlpha OrElse info.HasAlpha,
            info.IsTooLong)
        webp_Stream_Path = filePath
        webp_Stream_Generation = generation
        webp_Stream_Box_Index = boxIndex
        webp_Stream_Preview_Ref = picture
        webp_Stream_First_Frame_Snapshot = snapshot
        webp_Stream_Presented_Bitmap = Nothing

        Try
            session.Start()
        Catch ex As Exception
            AppFileLogger.LogException("WebP streaming failed to start: " & filePath, ex)
            StopWebpStreaming(keepCurrentFrame:=False)
            Return False
        End Try

        webp_Stream_Timer.Interval = WebpAnimationSession.Default_Waiting_Poll_Ms
        webp_Stream_Timer.Start()
        ApplyTranslateButtonsVisibility()
        AppFileLogger.WriteLine("WebP streaming started: " &
                                session.CanvasWidth.ToString() & "x" & session.CanvasHeight.ToString() &
                                " x " & session.FrameCount.ToString() & " frames, queue " &
                                session.QueueCapacity.ToString() & ": " & filePath)
        Return True
    End Function

    Private Sub Webp_Stream_Timer_Tick(sender As Object, e As EventArgs) Handles webp_Stream_Timer.Tick
        Dim session As WebpAnimationSession = webp_Stream_Session
        If session Is Nothing OrElse IsDisposed OrElse Disposing OrElse webp_Stream_Generation <> media_Generation Then
            StopWebpStreaming(keepCurrentFrame:=False)
            Return
        End If

        Dim box As HqPictureBox = WebpStreamingBox()
        If box Is Nothing OrElse Not IsWebpStreamingBoxVisible() Then
            StopWebpStreaming(keepCurrentFrame:=False)
            Return
        End If

        Dim currentBoxImage As Image = box.Image
        If Not Object.ReferenceEquals(currentBoxImage, webp_Stream_Presented_Bitmap) AndAlso
           Not Object.ReferenceEquals(currentBoxImage, webp_Stream_Preview_Ref) Then
            StopWebpStreaming(keepCurrentFrame:=False)
            Return
        End If

        Dim advance As WebpAdvanceResult = session.TryAdvance()
        If advance.IsStopped Then
            StopWebpStreaming(keepCurrentFrame:=False)
            Return
        End If

        If advance.FrameChanged AndAlso advance.Frame IsNot Nothing AndAlso advance.Frame.Bitmap IsNot Nothing Then
            PresentWebpStreamFrame(box, session, advance.Frame.Bitmap)
        End If

        If advance.IsCompleted Then
            webp_Stream_Timer.Stop()
            Return
        End If

        Dim nextInterval As Integer = Math.Max(1, Math.Min(advance.NextDelayMs, 60000))
        If webp_Stream_Timer.Interval <> nextInterval Then
            webp_Stream_Timer.Interval = nextInterval
        End If
    End Sub

    Private Sub PresentWebpStreamFrame(box As HqPictureBox, session As WebpAnimationSession, nextBitmap As Bitmap)
        Dim previousImage As Image = box.Image
        Dim wasPreview As Boolean = (webp_Stream_Preview_Ref IsNot Nothing AndAlso
                                     Object.ReferenceEquals(previousImage, webp_Stream_Preview_Ref))
        Dim sizeChanged As Boolean = (previousImage IsNot Nothing AndAlso previousImage.Size <> nextBitmap.Size)

        box.Image = nextBitmap
        webp_Stream_Presented_Bitmap = nextBitmap
        ForgetBoxOrigin(webp_Stream_Box_Index)

        If wasPreview AndAlso sizeChanged Then
            Dim oldSnapshot As Bitmap = webp_Stream_First_Frame_Snapshot
            webp_Stream_First_Frame_Snapshot = CaptureFirstFrameBitmap(nextBitmap)
            If oldSnapshot IsNot Nothing Then
                Try
                    oldSnapshot.Dispose()
                Catch
                End Try
            End If
            If Is_Pespective Then Draw_Perspective()
        End If

        If sizeChanged AndAlso zoom_Mode_Free Then
            PreserveZoomViewportForImage(nextBitmap)
        End If

        If wasPreview Then
            Dim previewToDispose As Image = webp_Stream_Preview_Ref
            webp_Stream_Preview_Ref = Nothing
            Try
                AnimationStaging.Unmark(previewToDispose)
                previewToDispose.Dispose()
            Catch
            End Try
            If webp_Stream_Box_Index = 2 Then
                pictureBox2_Stream?.Dispose()
                pictureBox2_Stream = Nothing
            ElseIf webp_Stream_Box_Index = 1 Then
                pictureBox1_Stream?.Dispose()
                pictureBox1_Stream = Nothing
            End If
        End If

        session.ReleaseRetired()
    End Sub

    ''' <summary>
    ''' Stops the active streaming WEBP session immediately and disposes its resources.
    ''' When <paramref name="keepCurrentFrame"/> is True, a detached clone of the presented frame
    ''' stays in the picture box (used by R rotation and horizontal flip).
    ''' </summary>
    Friend Sub StopWebpStreaming(Optional keepCurrentFrame As Boolean = False)
        If webp_Stream_Timer IsNot Nothing Then
            webp_Stream_Timer.Stop()
        End If

        Dim session As WebpAnimationSession = webp_Stream_Session
        Dim snapshot As Bitmap = webp_Stream_First_Frame_Snapshot
        Dim presented As Bitmap = webp_Stream_Presented_Bitmap
        Dim boxIndex As Integer = webp_Stream_Box_Index

        webp_Stream_Session = Nothing
        webp_Stream_Info = Nothing
        webp_Stream_Path = ""
        webp_Stream_Generation = 0
        webp_Stream_Box_Index = 0
        webp_Stream_Preview_Ref = Nothing
        webp_Stream_First_Frame_Snapshot = Nothing
        webp_Stream_Presented_Bitmap = Nothing

        If session Is Nothing AndAlso snapshot Is Nothing Then Return

        Dim box As PictureBox = If(boxIndex = 2, Picture_Box_2, If(boxIndex = 1, Picture_Box_1, Nothing))
        If box IsNot Nothing AndAlso presented IsNot Nothing AndAlso Object.ReferenceEquals(box.Image, presented) Then
            If keepCurrentFrame AndAlso Not IsDisposed AndAlso Not Disposing Then
                box.Image = CaptureFirstFrameBitmap(presented)
                ForgetBoxOrigin(boxIndex)
            Else
                box.Image = Nothing
            End If
        End If

        If snapshot IsNot Nothing Then
            Try
                snapshot.Dispose()
            Catch
            End Try
        End If

        If session IsNot Nothing Then
            Try
                session.Dispose()
            Catch
            End Try
        End If
    End Sub

    ''' <summary>Stops the active streaming WEBP session if it owns <paramref name="boxIndex"/>.</summary>
    Friend Sub StopWebpStreamingOnBox(boxIndex As Integer)
        If IsWebpStreamingBox(boxIndex) Then
            StopWebpStreaming(keepCurrentFrame:=False)
        End If
    End Sub

    ''' <summary>Stops and disposes the streaming WEBP session and its UI timer on form shutdown.</summary>
    Friend Sub DisposeWebpStreaming()
        StopWebpStreaming(keepCurrentFrame:=False)
        If webp_Stream_Timer IsNot Nothing Then
            Try
                webp_Stream_Timer.Dispose()
            Catch
            End Try
        End If
    End Sub

End Class
#End If
