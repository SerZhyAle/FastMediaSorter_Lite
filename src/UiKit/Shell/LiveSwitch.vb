Imports System.Windows
Imports System.Windows.Threading
Imports Fms.UiKit.Host
Imports Fms.UiKit.Theme

Namespace Shell

    ''' <summary>Carries the four host events to the application's dictionaries and to every open window.</summary>
    Friend NotInheritable Class LiveSwitch

        Friend Const MetricIndex As Integer = 0
        Friend Const ThemeIndex As Integer = 1

        Private ReadOnly _host As IKitHost
        Private ReadOnly _resources As ResourceDictionary
        Private _attached As Boolean

        Friend Sub New(host As IKitHost, resources As ResourceDictionary)
            If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))
            If resources Is Nothing Then Throw New ArgumentNullException(NameOf(resources))
            _host = host
            _resources = resources
        End Sub

        Friend Sub Attach()
            If _attached Then Return
            _attached = True
            AddHandler _host.ThemeChanged, AddressOf HandleHostThemeChanged
            AddHandler _host.ScaleChanged, AddressOf HandleHostScaleChanged
            AddHandler _host.LanguageChanged, AddressOf HandleHostLanguageChanged
            AddHandler _host.PartsChanged, AddressOf HandleHostPartsChanged
        End Sub

        Friend Sub Detach()
            If Not _attached Then Return
            _attached = False
            RemoveHandler _host.ThemeChanged, AddressOf HandleHostThemeChanged
            RemoveHandler _host.ScaleChanged, AddressOf HandleHostScaleChanged
            RemoveHandler _host.LanguageChanged, AddressOf HandleHostLanguageChanged
            RemoveHandler _host.PartsChanged, AddressOf HandleHostPartsChanged
        End Sub

        Friend Sub OnThemeChanged()
            RunOnUi(
                Sub()
                    Dim merged = _resources.MergedDictionaries
                    If merged.Count > ThemeIndex Then
                        merged(ThemeIndex) = ThemeResources.Build(_host.Palette())
                    End If
                    For Each w As KitWindow In KitApp.OpenWindows
                        w.ApplyTheme()
                    Next
                End Sub)
        End Sub

        Friend Sub OnScaleChanged()
            RunOnUi(
                Sub()
                    Dim merged = _resources.MergedDictionaries
                    If merged.Count > MetricIndex Then
                        merged(MetricIndex) = MetricResources.Build(_host.Metrics())
                    End If
                    For Each w As KitWindow In KitApp.OpenWindows
                        w.ApplyScale()
                    Next
                End Sub)
        End Sub

        Friend Sub OnLanguageChanged()
            RunOnUi(
                Sub()
                    For Each w As KitWindow In KitApp.OpenWindows
                        w.ApplyLanguage()
                    Next
                End Sub)
        End Sub

        Friend Sub OnPartsChanged()
            RunOnUi(
                Sub()
                    For Each w As KitWindow In KitApp.OpenWindows
                        w.ApplyParts()
                    Next
                End Sub)
        End Sub

        Private Sub HandleHostThemeChanged(sender As Object, e As EventArgs)
            OnThemeChanged()
        End Sub

        Private Sub HandleHostScaleChanged(sender As Object, e As EventArgs)
            OnScaleChanged()
        End Sub

        Private Sub HandleHostLanguageChanged(sender As Object, e As EventArgs)
            OnLanguageChanged()
        End Sub

        Private Sub HandleHostPartsChanged(sender As Object, e As EventArgs)
            OnPartsChanged()
        End Sub

        Private Shared Sub RunOnUi(action As Action)
            Dim app As Application = Application.Current
            If app Is Nothing Then
                action()
                Return
            End If
            Dim disp As Dispatcher = app.Dispatcher
            If disp Is Nothing OrElse disp.CheckAccess() Then
                action()
            Else
                disp.BeginInvoke(action)
            End If
        End Sub

    End Class

End Namespace
