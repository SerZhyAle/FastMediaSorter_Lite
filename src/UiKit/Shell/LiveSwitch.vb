Imports System.Windows
Imports System.Windows.Threading
Imports Sza.UiKit.Host
Imports Sza.UiKit.Theme

Namespace Shell

    ''' <summary>Carries the four host events to the application's dictionaries and to every open window.</summary>
    Friend NotInheritable Class LiveSwitch

        Friend Const MetricIndex As Integer = 0
        Friend Const ThemeIndex As Integer = 1

        Private Shared ReadOnly _trackedSync As New Object()
        Private Shared ReadOnly _trackedElements As New List(Of WeakReference(Of FrameworkElement))()

        ''' <summary>Registers a styled element (such as ToolTip, which may live outside Application.Windows)
        ''' so live theme and scale dictionary swaps refresh its DynamicResource references.</summary>
        Public Shared ReadOnly TrackLiveResourcesProperty As DependencyProperty =
            DependencyProperty.RegisterAttached(
                "TrackLiveResources",
                GetType(Boolean),
                GetType(LiveSwitch),
                New PropertyMetadata(False, AddressOf OnTrackLiveResourcesChanged))

        Public Shared Function GetTrackLiveResources(element As DependencyObject) As Boolean
            If element Is Nothing Then Return False
            Return CBool(element.GetValue(TrackLiveResourcesProperty))
        End Function

        Public Shared Sub SetTrackLiveResources(element As DependencyObject, value As Boolean)
            If element Is Nothing Then Return
            element.SetValue(TrackLiveResourcesProperty, value)
        End Sub

        Private Shared Sub OnTrackLiveResourcesChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim fe As FrameworkElement = TryCast(d, FrameworkElement)
            If fe Is Nothing Then Return
            Dim track As Boolean = CBool(e.NewValue)
            SyncLock _trackedSync
                Dim found As Boolean = False
                For i As Integer = _trackedElements.Count - 1 To 0 Step -1
                    Dim target As FrameworkElement = Nothing
                    If Not _trackedElements(i).TryGetTarget(target) Then
                        _trackedElements.RemoveAt(i)
                    ElseIf Object.ReferenceEquals(target, fe) Then
                        If track Then
                            found = True
                        Else
                            _trackedElements.RemoveAt(i)
                        End If
                    End If
                Next
                If track AndAlso Not found Then
                    _trackedElements.Add(New WeakReference(Of FrameworkElement)(fe))
                End If
            End SyncLock
        End Sub

        Private Shared Sub RefreshTrackedElements(changedDictionary As ResourceDictionary)
            If changedDictionary Is Nothing Then Return
            Dim live As New List(Of FrameworkElement)()
            SyncLock _trackedSync
                For i As Integer = _trackedElements.Count - 1 To 0 Step -1
                    Dim target As FrameworkElement = Nothing
                    If _trackedElements(i).TryGetTarget(target) Then
                        live.Add(target)
                    Else
                        _trackedElements.RemoveAt(i)
                    End If
                Next
            End SyncLock

            For Each fe As FrameworkElement In live
                Dim disp As Dispatcher = fe.Dispatcher
                If disp IsNot Nothing Then
                    If disp.HasShutdownStarted OrElse disp.HasShutdownFinished OrElse Not disp.CheckAccess() Then
                        Continue For
                    End If
                End If
                fe.Resources.MergedDictionaries.Add(changedDictionary)
                fe.Resources.MergedDictionaries.Remove(changedDictionary)
            Next
        End Sub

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
                    Dim updatedTheme As ResourceDictionary = Nothing
                    If merged.Count > ThemeIndex Then
                        updatedTheme = ThemeResources.Build(_host.Palette())
                        merged(ThemeIndex) = updatedTheme
                    End If
                    RefreshTrackedElements(updatedTheme)
                    For Each w As KitWindow In KitApp.OpenWindows
                        w.ApplyTheme()
                    Next
                End Sub)
        End Sub

        Friend Sub OnScaleChanged()
            RunOnUi(
                Sub()
                    Dim merged = _resources.MergedDictionaries
                    Dim updatedMetrics As ResourceDictionary = Nothing
                    If merged.Count > MetricIndex Then
                        updatedMetrics = MetricResources.Build(_host.Metrics())
                        merged(MetricIndex) = updatedMetrics
                    End If
                    RefreshTrackedElements(updatedMetrics)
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
