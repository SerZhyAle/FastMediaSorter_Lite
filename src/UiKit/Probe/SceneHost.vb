Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.IO
Imports System.Windows
Imports System.Windows.Media
Imports Sza.UiKit.Host

Namespace Probe

    ''' <summary>Wraps a program's host with the inputs of one layout scene.</summary>
    Public NotInheritable Class SceneHost
        Implements IKitHost
        Implements IKitPaletteBridge
        Implements IKitGlyphProvider
        Implements IKitErrorHandler

        Private ReadOnly SceneMetrics As KitMetrics

        Public Sub New(inner As IKitHost, scene As ProbeScene, parts As IInstalledParts)
            ArgumentNullException.ThrowIfNull(inner)
            ArgumentNullException.ThrowIfNull(scene)
            ArgumentNullException.ThrowIfNull(parts)
            If Not String.Equals(inner.LanguageCode, scene.Language, StringComparison.Ordinal) Then
                Throw New ArgumentException($"scene language {scene.Language}, host speaks {inner.LanguageCode}", NameOf(scene))
            End If

            Me.Inner = inner
            Me.Scene = scene
            Me.Parts = parts
            SceneMetrics = KitMetrics.ForProfile(scene.Profile, scene.Factor)
        End Sub

        Friend ReadOnly Property Inner As IKitHost
        Friend ReadOnly Property Scene As ProbeScene
        Friend Property NavOverride As NavState
        Friend Property Headless As Boolean = True

        Public ReadOnly Property Strings As IKitStrings Implements IKitHost.Strings
            Get
                Return Inner.Strings
            End Get
        End Property

        Public ReadOnly Property LanguageCode As String Implements IKitHost.LanguageCode
            Get
                Return Scene.Language
            End Get
        End Property

        Public ReadOnly Property UiCulture As CultureInfo Implements IKitHost.UiCulture
            Get
                Return Inner.UiCulture
            End Get
        End Property

        Public ReadOnly Property IsRightToLeft As Boolean Implements IKitHost.IsRightToLeft
            Get
                Return Inner.IsRightToLeft
            End Get
        End Property

        Public ReadOnly Property FontFamilyName As String Implements IKitHost.FontFamilyName
            Get
                Return Inner.FontFamilyName
            End Get
        End Property

        Public Event LanguageChanged As EventHandler Implements IKitHost.LanguageChanged
        Public Event ThemeChanged As EventHandler Implements IKitHost.ThemeChanged
        Public Event ScaleChanged As EventHandler Implements IKitHost.ScaleChanged
        Public Event PartsChanged As EventHandler Implements IKitHost.PartsChanged

        Public Function Palette() As KitPalette Implements IKitHost.Palette
            Return ScenePalettes.For(Scene.Theme)
        End Function

        Public ReadOnly Property IsHighContrast As Boolean Implements IKitHost.IsHighContrast
            Get
                Return Scene.Theme = "contrast"
            End Get
        End Property

        Public Function Metrics() As KitMetrics Implements IKitHost.Metrics
            Return SceneMetrics
        End Function

        Public ReadOnly Property Profile As KitProfile Implements IKitHost.Profile
            Get
                Return Scene.Profile
            End Get
        End Property

        Public ReadOnly Property Parts As IInstalledParts Implements IKitHost.Parts

        Public Function OpenAsset(logicalName As String) As Stream Implements IKitHost.OpenAsset
            Return Inner.OpenAsset(logicalName)
        End Function

        Public Function HelpExists(surfaceId As String, anchor As String) As Boolean Implements IKitHost.HelpExists
            Return Inner.HelpExists(surfaceId, anchor)
        End Function

        Public Sub OpenHelp(surfaceId As String, anchor As String) Implements IKitHost.OpenHelp
        End Sub

        Public Function LoadNavState(contextKey As String) As NavState Implements IKitHost.LoadNavState
            Return NavOverride
        End Function

        Public Sub SaveNavState(contextKey As String, state As NavState) Implements IKitHost.SaveNavState
        End Sub

        Public Function LoadListState(contextKey As String, listId As String) As ListState Implements IKitHost.LoadListState
            Return Nothing
        End Function

        Public Sub SaveListState(contextKey As String, listId As String, state As ListState) Implements IKitHost.SaveListState
        End Sub

        Public Function LoadPlacement(placementKey As String) As KitPlacement Implements IKitHost.LoadPlacement
            Return Nothing
        End Function

        Public Sub SavePlacement(placementKey As String, placement As KitPlacement) Implements IKitHost.SavePlacement
        End Sub

        Public Function SearchMatches(query As String, caption As String, hint As String,
                                      options As IEnumerable(Of String)) As Boolean Implements IKitHost.SearchMatches
            Return Inner.SearchMatches(query, caption, hint, options)
        End Function

        Public Function TimingBegin() As Long Implements IKitHost.TimingBegin
            Return 0
        End Function

        Public Sub TimingComplete(name As String, kind As KitTimingKind, startTicks As Long) Implements IKitHost.TimingComplete
        End Sub

        Public Sub ApplyTitleBar(hwnd As IntPtr) Implements IKitHost.ApplyTitleBar
            If Not Headless Then Inner.ApplyTitleBar(hwnd)
        End Sub

        Public Sub EnableModelessKeyboard(window As Window) Implements IKitHost.EnableModelessKeyboard
            If Not Headless Then Inner.EnableModelessKeyboard(window)
        End Sub

        Public Sub PrepareDialog(dialogHwnd As IntPtr, ownerHwnd As IntPtr) Implements IKitHost.PrepareDialog
            If Not Headless Then Inner.PrepareDialog(dialogHwnd, ownerHwnd)
        End Sub

        Public Function IdentityInk(name As String) As Color? Implements IKitHost.IdentityInk
            Return Inner.IdentityInk(name)
        End Function

        Public Function PaletteKeyMap() As IReadOnlyDictionary(Of String, String) Implements IKitPaletteBridge.PaletteKeyMap
            Dim bridge As IKitPaletteBridge = TryCast(Inner, IKitPaletteBridge)
            Return If(bridge IsNot Nothing, bridge.PaletteKeyMap(), Nothing)
        End Function

        Public Sub PopulateExtraResources(palette As KitPalette, target As ResourceDictionary) Implements IKitPaletteBridge.PopulateExtraResources
            Dim bridge As IKitPaletteBridge = TryCast(Inner, IKitPaletteBridge)
            If bridge IsNot Nothing Then bridge.PopulateExtraResources(palette, target)
        End Sub

        Public Function TryGetGlyphGeometry(glyphId As String) As Geometry Implements IKitGlyphProvider.TryGetGlyphGeometry
            Dim provider As IKitGlyphProvider = TryCast(Inner, IKitGlyphProvider)
            Return If(provider IsNot Nothing, provider.TryGetGlyphGeometry(glyphId), Nothing)
        End Function

        Public Function FormatCommandError(commandId As String, ex As Exception) As String Implements IKitErrorHandler.FormatCommandError
            Dim handler As IKitErrorHandler = TryCast(Inner, IKitErrorHandler)
            Return If(handler IsNot Nothing, handler.FormatCommandError(commandId, ex), Nothing)
        End Function
    End Class

End Namespace
