Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Windows.Forms
Imports Sza.UiKit.About
Imports Sza.UiKit.Help
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures
Imports Xunit

Namespace Foundation

    ''' <summary>
    ''' FMSWIN-1415: verifies KitHost adopts Sza.UiKit.Help.KitHelpMap (exact parity with ContextHelp.HasTarget
    ''' across the shipped help map, plus local HTML extraction and online fallback via ContextHelp.Launch),
    ''' embeds and loads PRODUCT-IDENTITY manifests via KitProductIdentity.LoadFromStream in both programs,
    ''' and normalizes About version strings through KitAboutVersion.Normalize.
    ''' </summary>
    <Trait("Kind", "UiKit")>
    <Collection("UiSerial")>
    Public NotInheritable Class KitHostHelpAndAboutFacts

        <Fact>
        Public Sub KitHost_help_map_loads_and_matches_ContextHelp_HasTarget_across_all_surfaces()
            Dim viewerMap As KitHelpMap = Global.fmsl.KitHost.HelpMap
            Dim managerMap As KitHelpMap = Global.FastMediaSorterCompanion.KitHost.HelpMap
            Assert.True(viewerMap.IsLoaded)
            Assert.True(managerMap.IsLoaded)
            Assert.True(viewerMap.Surfaces.Count > 0)
            Assert.Equal(viewerMap.Surfaces.Count, managerMap.Surfaces.Count)

            Dim host As New ScratchViewerKitHost()
            Dim legacyMap As Global.fmsl.ContextHelp.HelpMap = Global.fmsl.ContextHelp.Inventory
            Assert.Equal(legacyMap.surfaces.Count, viewerMap.Surfaces.Count)

            For Each surface As Global.fmsl.ContextHelp.SurfaceEntry In legacyMap.surfaces
                Assert.Equal(Global.fmsl.ContextHelp.HasTarget(legacyMap, surface.id),
                             host.HelpExists(surface.id, Nothing))
                Assert.Equal(Global.fmsl.ContextHelp.HasTarget(legacyMap, surface.id, "no-such-anchor-zz"),
                             host.HelpExists(surface.id, "no-such-anchor-zz"))
                Assert.False(host.HelpExists(surface.id, "../../outside"))

                If surface.pages IsNot Nothing Then
                    For Each p As Global.fmsl.ContextHelp.SubordinatePage In surface.pages
                        Assert.Equal(Global.fmsl.ContextHelp.HasTarget(legacyMap, p.id),
                                     host.HelpExists(p.id, Nothing))
                        If Not String.IsNullOrEmpty(p.anchor) Then
                            Assert.Equal(Global.fmsl.ContextHelp.HasTarget(legacyMap, surface.id, p.anchor),
                                         host.HelpExists(surface.id, p.anchor))
                        End If
                    Next
                End If

                If surface.elements IsNot Nothing Then
                    For Each el As Global.fmsl.ContextHelp.ElementEntry In surface.elements
                        If Not String.IsNullOrEmpty(el.control) Then
                            Assert.Equal(Global.fmsl.ContextHelp.HasTarget(legacyMap, surface.id, el.control),
                                         host.HelpExists(surface.id, el.control))
                        End If
                        If Not String.IsNullOrEmpty(el.anchor) Then
                            Assert.Equal(Global.fmsl.ContextHelp.HasTarget(legacyMap, surface.id, el.anchor),
                                         host.HelpExists(surface.id, el.anchor))
                        End If
                    Next
                End If
            Next

            Assert.False(host.HelpExists("", Nothing))
            Assert.False(host.HelpExists("does-not-exist-zz", Nothing))
            Assert.False(host.HelpExists("installer", Nothing))
            Assert.True(viewerMap.IsAskDisabled("qr-zoom"))
        End Sub

        <Fact>
        Public Sub KitHost_OpenHelp_resolves_via_KitHelpMap_with_local_and_online_fallback()
            Dim root As String = Path.Combine(Path.GetTempPath(), "fms-1415-help-" & Guid.NewGuid().ToString("N"))
            Dim oldBase As String = Global.fmsl.ContextHelp.BaseDirectoryOverride
            Dim oldLaunch As Action(Of String) = Global.fmsl.ContextHelp.Launch
            Dim launched As New List(Of String)()
            Try
                Directory.CreateDirectory(root)
                Global.fmsl.ContextHelp.BaseDirectoryOverride = root
                Global.fmsl.ContextHelp.Launch = Sub(target) launched.Add(target)

                Using SceneLanguage.Apply("ru")
                    Dim host As New ScratchViewerKitHost()

                    ' Online fallback when no local help file exists next to BaseDirectoryOverride.
                    host.OpenHelp("exchange-connection-string", Nothing)
                    Assert.Equal("https://serzhyale.github.io/FastMediaSorter_Lite/docs/help/ru/exchange-connection-string.html",
                                 Assert.Single(launched))

                    ' Local HTML extraction preserves page and element anchors.
                    Dim settingsHtml As String = Path.Combine(root, "help", "ru", "settings.html")
                    Directory.CreateDirectory(Path.GetDirectoryName(settingsHtml))
                    File.WriteAllText(settingsHtml, "<html lang=""ru""><body>ok</body></html>")

                    launched.Clear()
                    host.OpenHelp("settings.about", Nothing)
                    Dim aboutUri As New Uri(Assert.Single(launched))
                    Assert.Equal(Path.GetFullPath(settingsHtml), aboutUri.LocalPath)
                    Assert.Equal("#about", aboutUri.Fragment)

                    launched.Clear()
                    host.OpenHelp("settings", "switch")
                    Dim switchUri As New Uri(Assert.Single(launched))
                    Assert.Equal(Path.GetFullPath(settingsHtml), switchUri.LocalPath)
                    Assert.Equal("#external-control", switchUri.Fragment)

                    ' form=none and blank ids launch nothing.
                    launched.Clear()
                    host.OpenHelp("installer", Nothing)
                    host.OpenHelp("", Nothing)
                    Assert.Empty(launched)
                End Using
            Finally
                Global.fmsl.ContextHelp.BaseDirectoryOverride = oldBase
                Global.fmsl.ContextHelp.Launch = oldLaunch
                If Directory.Exists(root) Then
                    Try
                        Directory.Delete(root, True)
                    Catch
                    End Try
                End If
            End Try
        End Sub

        <Fact>
        Public Sub KitHost_product_identity_loads_embedded_manifest_for_viewer_and_manager()
            Dim viewerId As KitProductIdentity = Global.fmsl.KitHost.ProductIdentity
            Dim managerId As KitProductIdentity = Global.FastMediaSorterCompanion.KitHost.ProductIdentity

            Assert.True(viewerId.IsLoaded)
            Assert.True(managerId.IsLoaded)
            Assert.Empty(viewerId.Problems)
            Assert.Empty(managerId.Problems)
            Assert.Equal(Global.fmsl.ProductNames.Full, viewerId.Product)
            Assert.Equal(Global.FastMediaSorterCompanion.ProductNames.Full, managerId.Product)
            Assert.Equal(Global.fmsl.ProductNames.Full, Global.fmsl.KitHost.ProductDisplayName())
            Assert.Equal(Global.FastMediaSorterCompanion.ProductNames.Full, Global.FastMediaSorterCompanion.KitHost.ProductDisplayName())
            ' Current manifest carries build/store renditions only (no app.about rendition or parts array).
            Assert.Null(viewerId.FindAboutRendition())
            Assert.Empty(viewerId.Parts)
        End Sub

        <Fact>
        Public Sub About_versions_and_product_names_use_kit_helpers()
            Dim expected As String = KitAboutVersion.Normalize(Application.ProductVersion)
            Assert.Equal("26.1228.1400", KitAboutVersion.Normalize("26.1228.1400+deadbeef"))
            Assert.Equal(expected, Global.fmsl.AboutPage.RunningVersion())
            Assert.Equal(expected, Global.FastMediaSorterCompanion.AboutText.Version())

            Dim viewerAbout As SettingsPage = CType(Global.fmsl.AboutPage.Node(New ViewerFixture().Context()).Content.Invoke(), SettingsPage)
            Dim aboutName As InfoSetting = DirectCast(FindRow(viewerAbout, "about_name"), InfoSetting)
            Assert.Equal(Global.fmsl.ProductNames.Full, aboutName.Value.Invoke())

            Dim managerHelp As SettingsPage = CType(Global.FastMediaSorterCompanion.HelpPage.Node(New Global.FastMediaSorterCompanion.ManagerPageContext()).Content.Invoke(), SettingsPage)
            Dim managerDesc As InfoSetting = DirectCast(FindRow(managerHelp, "managerDescription"), InfoSetting)
            Assert.Equal(Global.FastMediaSorterCompanion.ProductNames.Full, managerDesc.Caption)
        End Sub

        Private Shared Function FindRow(page As SettingsPage, rowId As String) As SettingBase
            For Each grp As SettingGroup In page.Groups
                For Each row As SettingBase In grp.Rows
                    If String.Equals(row.Id, rowId, StringComparison.Ordinal) Then Return row
                Next
            Next
            Throw New InvalidOperationException("Row not found: " & rowId)
        End Function

        Private NotInheritable Class ScratchViewerKitHost
            Inherits Global.fmsl.KitHost

            Public Overrides ReadOnly Property Profile As KitProfile
                Get
                    Return KitProfile.Compact
                End Get
            End Property

            Public Overrides ReadOnly Property Parts As IInstalledParts
                Get
                    Return Nothing
                End Get
            End Property

            Public Overrides Function OpenAsset(logicalName As String) As Stream
                Return Nothing
            End Function

            Public Overrides Sub PrepareDialog(dialogHwnd As IntPtr, ownerHwnd As IntPtr)
            End Sub

            Protected Overrides Function InterfaceFactor() As Double
                Return 1.0
            End Function

            Protected Overrides Function ReadStoredText(name As String) As String
                Return Nothing
            End Function

            Protected Overrides Sub WriteStoredText(name As String, value As String)
            End Sub

        End Class

    End Class

End Namespace
