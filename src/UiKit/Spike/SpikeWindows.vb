Imports System.Runtime.CompilerServices
Imports System.Windows
Imports System.Windows.Interop
Imports System.Windows.Media

Namespace Spike

    Public NotInheritable Class SpikeWindows

        Private NotInheritable Class Registration
            Public ReadOnly Nodes As Func(Of IReadOnlyList(Of SpikeNode))
            Public ReadOnly Status As Func(Of String)

            Public Sub New(nodes As Func(Of IReadOnlyList(Of SpikeNode)), status As Func(Of String))
                Me.Nodes = nodes
                Me.Status = status
            End Sub
        End Class

        Private Shared ReadOnly Registry As New Dictionary(Of String, Registration)(StringComparer.Ordinal)
        Private Shared ReadOnly Shells As New ConditionalWeakTable(Of Global.Fms.UiKit.Shell.KitWindow, SpikeShell)()
        Private Shared _spikeDictMerged As Boolean

        Private Sub New()
        End Sub

        ''' <summary>Declares the body of a window id. Called by a program's spike declaration file.</summary>
        Public Shared Sub Register(windowId As String, nodes As Func(Of IReadOnlyList(Of SpikeNode)),
                                   Optional status As Func(Of String) = Nothing)
            If String.IsNullOrWhiteSpace(windowId) Then Throw New ArgumentException("Window id is required.", NameOf(windowId))
            Registry(windowId) = New Registration(nodes, status)
        End Sub

        ''' <summary>Called by the KitWindow constructor: when the id is registered, merges Spike.xaml once,
        ''' applies SpikeOptions (render mode, text mode) and sets a SpikeShell as the window body.</summary>
        Friend Shared Sub Attach(window As Global.Fms.UiKit.Shell.KitWindow, host As Global.Fms.UiKit.Host.IKitHost)
            If window Is Nothing OrElse window.Spec Is Nothing Then Return
            Dim reg As Registration = Nothing
            If Not Registry.TryGetValue(window.Spec.Id, reg) Then Return

            SpikeOptions.Parse(Environment.GetEnvironmentVariable("FMS_UI_SPIKE"))
            EnsureSpikeResources()

            If SpikeOptions.SoftwareRendering Then
                RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly
            End If
            If SpikeOptions.IdealText Then
                TextOptions.SetTextFormattingMode(window, TextFormattingMode.Ideal)
            End If

            Dim nodes = If(reg.Nodes IsNot Nothing, reg.Nodes.Invoke(), Array.Empty(Of SpikeNode)())
            Dim shell As New SpikeShell(window, host, nodes, reg.Status)
            Shells.Remove(window)
            Shells.Add(window, shell)
            window.SetBody(shell)
        End Sub

        Friend Shared Sub EnsureSpikeResources()
            Dim app As Application = Application.Current
            If app Is Nothing Then Return
            Dim targetUri As New Uri("/Fms.UiKit;component/Spike/Spike.xaml", UriKind.Relative)
            For Each d As ResourceDictionary In app.Resources.MergedDictionaries
                If d.Source IsNot Nothing AndAlso String.Equals(d.Source.OriginalString, targetUri.OriginalString, StringComparison.OrdinalIgnoreCase) Then
                    _spikeDictMerged = True
                    Return
                End If
            Next
            app.Resources.MergedDictionaries.Add(New ResourceDictionary With {.Source = targetUri})
            _spikeDictMerged = True
        End Sub

        Public Shared Function ShellOf(window As Global.Fms.UiKit.Shell.KitWindow) As SpikeShell
            If window Is Nothing Then Return Nothing
            Dim shell As SpikeShell = Nothing
            If Shells.TryGetValue(window, shell) Then Return shell
            Return Nothing
        End Function

    End Class

End Namespace
