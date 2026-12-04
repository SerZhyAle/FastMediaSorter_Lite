Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Windows
Imports System.Windows.Media
Imports Sza.UiKit.Host
Imports Sza.UiKit.Theme

''' <summary>The gallery's own host (FMSWIN-0576 P3): the way a second project consumes the kit, no
''' product code of this repository. Owns the live state the kit asks for through IKitHost - the
''' named theme, the display scale, the reading direction - and raises the four host events when
''' the gallery pages change them, so the open windows switch live through the kit's LiveSwitch.
''' The nav, list and placement stores are in memory: a reference gallery keeps nothing on disk.</summary>
Public NotInheritable Class GalleryHost
    Implements IKitHost

    Private ReadOnly _strings As New GalleryStrings()
    Private ReadOnly _navStates As New Dictionary(Of String, NavState)(StringComparer.Ordinal)
    Private ReadOnly _listStates As New Dictionary(Of String, ListState)(StringComparer.Ordinal)
    Private ReadOnly _placements As New Dictionary(Of String, KitPlacement)(StringComparer.Ordinal)
    Private _theme As String = "dark"
    Private _factor As Double = 1.0
    Private _rightToLeft As Boolean = False

    Public Sub New()
    End Sub

    ''' <summary>The named theme the gallery shows: light, dark or contrast.</summary>
    Public Property ThemeName As String
        Get
            Return _theme
        End Get
        Set(value As String)
            If value Is Nothing Then value = "dark"
            If String.Equals(_theme, value, StringComparison.Ordinal) Then Return
            _theme = value
            RaiseEvent ThemeChanged(Me, EventArgs.Empty)
        End Set
    End Property

    ''' <summary>The display scale as a factor (1.0 = 100 %, up to 3.0 = 300 %).</summary>
    Public Property ScaleFactor As Double
        Get
            Return _factor
        End Get
        Set(value As Double)
            Dim clamped As Double = Math.Max(0.5, Math.Min(3.0, value))
            If Math.Abs(_factor - clamped) < 0.0001 Then Return
            _factor = clamped
            RaiseEvent ScaleChanged(Me, EventArgs.Empty)
        End Set
    End Property

    ''' <summary>The reading direction of the gallery: False = left to right, True = right to left.
    ''' The gallery's own strings stay English; the kit mirrors the whole layout logically.</summary>
    Public Property RightToLeft As Boolean
        Get
            Return _rightToLeft
        End Get
        Set(value As Boolean)
            If _rightToLeft = value Then Return
            _rightToLeft = value
            RaiseEvent LanguageChanged(Me, EventArgs.Empty)
        End Set
    End Property

    Public ReadOnly Property Strings As IKitStrings Implements IKitHost.Strings
        Get
            Return _strings
        End Get
    End Property

    Public ReadOnly Property LanguageCode As String Implements IKitHost.LanguageCode
        Get
            Return If(_rightToLeft, "ar", "en")
        End Get
    End Property

    Public ReadOnly Property UiCulture As CultureInfo Implements IKitHost.UiCulture
        Get
            Try
                Return CultureInfo.GetCultureInfo(LanguageCode)
            Catch
                Return CultureInfo.InvariantCulture
            End Try
        End Get
    End Property

    Public ReadOnly Property IsRightToLeft As Boolean Implements IKitHost.IsRightToLeft
        Get
            Return _rightToLeft
        End Get
    End Property

    Public ReadOnly Property FontFamilyName As String Implements IKitHost.FontFamilyName
        Get
            Return ""
        End Get
    End Property

    Public Event LanguageChanged As EventHandler Implements IKitHost.LanguageChanged

    Public Function Palette() As KitPalette Implements IKitHost.Palette
        Return KitThemes.For(_theme)
    End Function

    Public ReadOnly Property IsHighContrast As Boolean Implements IKitHost.IsHighContrast
        Get
            Return String.Equals(_theme, "contrast", StringComparison.Ordinal)
        End Get
    End Property

    Public Event ThemeChanged As EventHandler Implements IKitHost.ThemeChanged

    Public Function Metrics() As KitMetrics Implements IKitHost.Metrics
        Return KitMetrics.ForProfile(KitProfile.Compact, _factor)
    End Function

    Public ReadOnly Property Profile As KitProfile Implements IKitHost.Profile
        Get
            Return KitProfile.Compact
        End Get
    End Property

    Public Event ScaleChanged As EventHandler Implements IKitHost.ScaleChanged
    Public Event PartsChanged As EventHandler Implements IKitHost.PartsChanged

    Public ReadOnly Property Parts As IInstalledParts Implements IKitHost.Parts
        Get
            Return GalleryParts.Instance
        End Get
    End Property

    ''' <summary>Opens one kit asset. The gallery ships the glyph set beside its exe (a glyphs folder
    ''' written by the pack step); when it runs straight from the repository tree the checkout's own
    ''' assets folder is found by walking up, so the source folder stays the single source.</summary>
    Public Function OpenAsset(logicalName As String) As Stream Implements IKitHost.OpenAsset
        If String.IsNullOrEmpty(logicalName) Then Return Nothing
        Dim relative As String = logicalName.Replace("/"c, Path.DirectorySeparatorChar)

        Dim candidates As New List(Of String)()
        Dim baseDir As String = AppContext.BaseDirectory
        candidates.Add(Path.Combine(baseDir, relative))

        Dim dir As String = baseDir
        For i As Integer = 1 To 6
            dir = Path.GetDirectoryName(dir)
            If dir Is Nothing OrElse String.IsNullOrEmpty(dir) Then Exit For
            candidates.Add(Path.Combine(dir, "assets", relative))
        Next

        For Each candidate As String In candidates
            If File.Exists(candidate) Then Return File.OpenRead(candidate)
        Next
        Return Nothing
    End Function

    ''' <summary>The glyph ids the gallery can load, read from the glyph folder it found. Used by the
    ''' glyph set page; an empty result means no glyph folder sits beside the exe or above it.</summary>
    Public Function GlyphIds() As IReadOnlyList(Of String)
        Dim folder As String = FindGlyphFolder()
        Dim found As New List(Of String)()
        If folder IsNot Nothing Then
            For Each file As String In Directory.EnumerateFiles(folder, "*.svg")
                found.Add(Path.GetFileNameWithoutExtension(file))
            Next
            found.Sort(StringComparer.Ordinal)
        End If
        Return found
    End Function

    Private Function FindGlyphFolder() As String
        Dim baseDir As String = AppContext.BaseDirectory
        Dim first As String = Path.Combine(baseDir, "glyphs")
        If Directory.Exists(first) Then Return first

        Dim dir As String = baseDir
        For i As Integer = 1 To 6
            dir = Path.GetDirectoryName(dir)
            If dir Is Nothing OrElse String.IsNullOrEmpty(dir) Then Exit For
            Dim candidate As String = Path.Combine(dir, "assets", "glyphs")
            If Directory.Exists(candidate) Then Return candidate
        Next
        Return Nothing
    End Function

    Public Function HelpExists(surfaceId As String, anchor As String) As Boolean Implements IKitHost.HelpExists
        Return False
    End Function

    Public Sub OpenHelp(surfaceId As String, anchor As String) Implements IKitHost.OpenHelp
    End Sub

    Public Function LoadNavState(contextKey As String) As NavState Implements IKitHost.LoadNavState
        Dim state As NavState = Nothing
        If contextKey IsNot Nothing AndAlso _navStates.TryGetValue(contextKey, state) Then Return state
        Return New NavState With {.Pages = New Dictionary(Of String, PageState)(StringComparer.Ordinal)}
    End Function

    Public Sub SaveNavState(contextKey As String, state As NavState) Implements IKitHost.SaveNavState
        If contextKey IsNot Nothing AndAlso state IsNot Nothing Then
            _navStates(contextKey) = state
        End If
    End Sub

    Public Function LoadListState(contextKey As String, listId As String) As ListState Implements IKitHost.LoadListState
        Dim state As ListState = Nothing
        If _listStates.TryGetValue(contextKey & "|" & listId, state) Then Return state
        Return Nothing
    End Function

    Public Sub SaveListState(contextKey As String, listId As String, state As ListState) Implements IKitHost.SaveListState
        If contextKey IsNot Nothing AndAlso state IsNot Nothing Then
            _listStates(contextKey & "|" & listId) = state
        End If
    End Sub

    Public Function LoadPlacement(placementKey As String) As KitPlacement Implements IKitHost.LoadPlacement
        Dim placement As KitPlacement = Nothing
        If placementKey IsNot Nothing AndAlso _placements.TryGetValue(placementKey, placement) Then Return placement
        Return New KitPlacement With {.IsEmpty = True}
    End Function

    Public Sub SavePlacement(placementKey As String, placement As KitPlacement) Implements IKitHost.SavePlacement
        If placementKey IsNot Nothing AndAlso placement IsNot Nothing Then
            _placements(placementKey) = placement
        End If
    End Sub

    Public Function SearchMatches(query As String, caption As String, hint As String,
                                   options As IEnumerable(Of String)) As Boolean Implements IKitHost.SearchMatches
        If String.IsNullOrWhiteSpace(query) Then Return False
        Dim q As String = query.Trim()
        Dim compare As CompareInfo = CultureInfo.InvariantCulture.CompareInfo
        If caption IsNot Nothing AndAlso compare.IndexOf(caption, q, CompareOptions.IgnoreCase) >= 0 Then Return True
        If hint IsNot Nothing AndAlso compare.IndexOf(hint, q, CompareOptions.IgnoreCase) >= 0 Then Return True
        If options IsNot Nothing Then
            For Each opt As String In options
                If opt IsNot Nothing AndAlso compare.IndexOf(opt, q, CompareOptions.IgnoreCase) >= 0 Then Return True
            Next
        End If
        Return False
    End Function

    Public Function TimingBegin() As Long Implements IKitHost.TimingBegin
        Return System.Diagnostics.Stopwatch.GetTimestamp()
    End Function

    Public Sub TimingComplete(name As String, kind As KitTimingKind, startTicks As Long) Implements IKitHost.TimingComplete
    End Sub

    Public Sub ApplyTitleBar(hwnd As IntPtr) Implements IKitHost.ApplyTitleBar
    End Sub

    Public Sub EnableModelessKeyboard(window As Window) Implements IKitHost.EnableModelessKeyboard
    End Sub

    Public Sub PrepareDialog(dialogHwnd As IntPtr, ownerHwnd As IntPtr) Implements IKitHost.PrepareDialog
    End Sub

    Public Function IdentityInk(name As String) As Color? Implements IKitHost.IdentityInk
        Return Nothing
    End Function

    ''' <summary>The gallery installs every part: no tree row is hidden by a part gate. The one
    ''' reserved id "demo.absent" answers False, so a row gated on it demonstrates the absent state
    ''' by not being drawn at all.</summary>
    Private NotInheritable Class GalleryParts
        Implements IInstalledParts

        Public Shared ReadOnly Property Instance As New GalleryParts()

        Public ReadOnly Property SetId As String Implements IInstalledParts.SetId
            Get
                Return "gallery"
            End Get
        End Property

        Public Function Has(partId As String) As Boolean Implements IInstalledParts.Has
            Return Not String.Equals(partId, "demo.absent", StringComparison.Ordinal)
        End Function
    End Class

End Class
