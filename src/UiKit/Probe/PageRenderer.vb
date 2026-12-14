Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Windows.Media
Imports System.Windows.Media.Imaging
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Probe

    Public NotInheritable Class BlankRenderException
        Inherits InvalidOperationException

        Public Sub New(message As String)
            MyBase.New(message)
        End Sub
    End Class

    ''' <summary>The asked page did not render: building it threw, it has no body, or the window shows another page.</summary>
    Public NotInheritable Class PageRenderException
        Inherits Exception

        Public Sub New(message As String, Optional inner As Exception = Nothing)
            MyBase.New(message, inner)
        End Sub
    End Class

    ''' <summary>Renders the headless layout of ProbeStage to a PNG (RenderTargetBitmap) with blank-render refusal.</summary>
    Public NotInheritable Class PageRenderer

        Private Sub New()
        End Sub

        Public Shared Sub SavePng(spec As WindowSpec, pageId As String, scene As ProbeScene,
                                  host As IKitHost, path As String)
            SavePng(spec, pageId, scene, host, path, ProbeOptions.Default)
        End Sub

        Friend Shared Sub SavePng(spec As WindowSpec, pageId As String, scene As ProbeScene,
                                  host As IKitHost, path As String, options As ProbeOptions)
            If String.IsNullOrWhiteSpace(path) Then Throw New ArgumentException("Path is required.", NameOf(path))
            Dim rendered As RenderedPage = RenderPage(spec, pageId, scene, host, options)
            Save(rendered.Image, path)
        End Sub

        Public Shared Function RenderPage(spec As WindowSpec, pageId As String, scene As ProbeScene,
                                          host As IKitHost) As RenderedPage
            Return RenderPage(spec, pageId, scene, host, ProbeOptions.Default)
        End Function

        Friend Shared Function RenderPage(spec As WindowSpec, pageId As String, scene As ProbeScene,
                                          host As IKitHost, options As ProbeOptions) As RenderedPage
            ArgumentNullException.ThrowIfNull(spec)
            ArgumentNullException.ThrowIfNull(scene)
            ArgumentNullException.ThrowIfNull(host)

            Dim opts As ProbeOptions = If(options, ProbeOptions.Default)
            Dim sh As SceneHost = LayoutProbe.WrapHost(host, scene)

            Dim tree As NavTree = If(spec.Tree IsNot Nothing, spec.Tree.Invoke(), Nothing)
            If tree IsNot Nothing Then
                Dim drawn As Boolean = False
                For Each entry As NavEntry In ModelWalk.Entries(tree, sh.Parts)
                    If String.Equals(entry.Id, pageId, StringComparison.Ordinal) Then
                        drawn = True
                        Exit For
                    End If
                Next
                If Not drawn Then
                    Dim setName As String = If(String.IsNullOrEmpty(scene.SetId), sh.Parts.SetId, scene.SetId)
                    Throw New InvalidOperationException($"Page '{pageId}' does not apply in set '{setName}'.")
                End If
            End If

            Using stage As ProbeStage = ProbeStage.ForPage(spec, pageId, scene, sh, opts)
                If Not stage.StateApplied Then
                    Throw New InvalidOperationException($"State '{scene.State}' does not apply to page '{pageId}'.")
                End If
                stage.SettleForRender()
                Dim bmp As BitmapSource = Render(stage)
                Dim refusal As String = RenderCheck.Refusal(bmp, stage.PixelWidth, stage.PixelHeight)
                If refusal IsNot Nothing Then
                    Throw New BlankRenderException(refusal)
                End If
                Return RenderedPage.FromStage(stage, bmp)
            End Using
        End Function

        Public Shared Sub SaveDialogPng(spec As DialogSpec, scene As ProbeScene, host As IKitHost, path As String)
            SaveDialogPng(spec, scene, host, path, ProbeOptions.Default)
        End Sub

        Friend Shared Sub SaveDialogPng(spec As DialogSpec, scene As ProbeScene, host As IKitHost,
                                        path As String, options As ProbeOptions)
            If String.IsNullOrWhiteSpace(path) Then Throw New ArgumentException("Path is required.", NameOf(path))
            Dim rendered As RenderedPage = RenderDialog(spec, scene, host, options)
            Save(rendered.Image, path)
        End Sub

        Public Shared Function RenderDialog(spec As DialogSpec, scene As ProbeScene,
                                            host As IKitHost) As RenderedPage
            Return RenderDialog(spec, scene, host, ProbeOptions.Default)
        End Function

        Friend Shared Function RenderDialog(spec As DialogSpec, scene As ProbeScene, host As IKitHost,
                                            options As ProbeOptions) As RenderedPage
            ArgumentNullException.ThrowIfNull(spec)
            ArgumentNullException.ThrowIfNull(scene)
            ArgumentNullException.ThrowIfNull(host)

            Dim opts As ProbeOptions = If(options, ProbeOptions.Default)
            Dim sh As SceneHost = LayoutProbe.WrapHost(host, scene)

            Using stage As ProbeStage = ProbeStage.ForDialog(spec, scene, sh, opts)
                If Not stage.StateApplied Then
                    Throw New InvalidOperationException($"State '{scene.State}' does not apply to dialog '{spec.Id}'.")
                End If
                stage.SettleForRender()
                Dim bmp As BitmapSource = Render(stage)
                Dim refusal As String = RenderCheck.Refusal(bmp, stage.PixelWidth, stage.PixelHeight)
                If refusal IsNot Nothing Then
                    Throw New BlankRenderException(refusal)
                End If
                Return RenderedPage.FromStage(stage, bmp)
            End Using
        End Function

        Friend Shared Function Render(stage As ProbeStage) As BitmapSource
            ArgumentNullException.ThrowIfNull(stage)
            stage.SettleForRender()
            Dim dpi As Double = 96.0 * stage.Scene.Dpi
            Dim rtb As New RenderTargetBitmap(stage.PixelWidth, stage.PixelHeight, dpi, dpi, PixelFormats.Pbgra32)
            rtb.Render(stage.Root)
            rtb.Freeze()
            Return rtb
        End Function

        Friend Shared Sub Save(bitmap As BitmapSource, path As String)
            ArgumentNullException.ThrowIfNull(bitmap)
            If String.IsNullOrWhiteSpace(path) Then Throw New ArgumentException("Path is required.", NameOf(path))
            Dim dir As String = IO.Path.GetDirectoryName(path)
            If Not String.IsNullOrEmpty(dir) Then Directory.CreateDirectory(dir)
            Dim tmp As String = path & ".tmp"
            Dim enc As New PngBitmapEncoder()
            enc.Frames.Add(BitmapFrame.Create(bitmap))
            Using fs As New FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)
                enc.Save(fs)
            End Using
            File.Move(tmp, path, overwrite:=True)
        End Sub

    End Class

End Namespace
