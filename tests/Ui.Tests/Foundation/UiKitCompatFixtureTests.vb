Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports System.Windows
Imports System.Windows.Media
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Theme
Imports Ui.Tests.Fixtures
Imports Xunit

''' <summary>
''' Shared-library backward compatibility fixture reader tests (rules/SHARED_LIBRARIES.md section 5,
''' FMSWIN-1392): proves the current Sza.UiKit reads committed earlier-release design-token files
''' (0.16.0, 0.18.1, 0.19.2) and persisted 0.19.2 settings, key-chord, list-state, nav-state, and
''' window-placement payloads unchanged.
''' </summary>
<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class UiKitCompatFixtureTests

    Private Const Producer As String = "uikit-compat-app"

    Private Shared ReadOnly JsonOptions As New JsonSerializerOptions With {
        .PropertyNameCaseInsensitive = True
    }

    Private Shared Function FixturesRoot() As String
        Return Path.Combine(AppContext.BaseDirectory, "TestData", "uikit-compat-fixtures")
    End Function

    Private Shared Function ReadFixture(releaseFolder As String, fileName As String) As String
        Dim fullPath As String = Path.Combine(FixturesRoot(), releaseFolder, fileName)
        Assert.True(File.Exists(fullPath), "Missing committed compat fixture: " & fullPath)
        Return File.ReadAllText(fullPath, Encoding.UTF8)
    End Function

    Private Shared Function HexOf(color As Color) As String
        Return "#" & color.R.ToString("X2", CultureInfo.InvariantCulture) &
                      color.G.ToString("X2", CultureInfo.InvariantCulture) &
                      color.B.ToString("X2", CultureInfo.InvariantCulture)
    End Function

    Private NotInheritable Class AllParts
        Implements IInstalledParts

        Public ReadOnly Property SetId As String Implements IInstalledParts.SetId
            Get
                Return "compat"
            End Get
        End Property

        Public Function Has(partId As String) As Boolean Implements IInstalledParts.Has
            Return String.Equals(partId, "viewer", StringComparison.Ordinal)
        End Function
    End Class

    Private NotInheritable Class CompatSettingsFixture
        Public Notice As Boolean = False
        Public Name As String = "mine"
        Public Level As Integer = 7
        Public Mode As String = "fast"
        Public Folder As String = "D:\private"
        Public Loose As Boolean = True
        Public Sound As Boolean = True
        Public Zoom As Integer = 150
        Public Ratio As Decimal = 1.5D

        Public Function Parts() As IReadOnlyList(Of TransferPart)
            Dim generalPage As New SettingsPage With {
                .Groups = New SettingGroup() {
                    New SettingGroup("main", "Main") With {
                        .Rows = New SettingBase() {
                            New BoolSetting("notice", "Notice") With {.Portable = True,
                                .Read = Function() Notice, .Write = Sub(v) Notice = v, .DefaultValue = Function() True},
                            New TextSetting("name", "Name") With {.Portable = True,
                                .Read = Function() Name, .Write = Sub(v) Name = v, .DefaultValue = Function() "factory"},
                            New SliderSetting("level", "Level") With {.Portable = True, .Minimum = 1, .Maximum = 10,
                                .Read = Function() Level, .Write = Sub(v) Level = v, .DefaultValue = Function() 3},
                            New ChoiceSetting("mode", "Mode") With {.Portable = True,
                                .Choices = Function() New ChoiceItem() {New ChoiceItem("safe", "Safe"), New ChoiceItem("fast", "Fast")},
                                .Read = Function() Mode, .Write = Sub(v) Mode = v, .DefaultValue = Function() "safe"},
                            New PathSetting("folder", "Folder") With {.Portable = True,
                                .Read = Function() Folder, .Write = Sub(v) Folder = v, .DefaultValue = Function() "D:\factory"},
                            New BoolSetting("loose", "Loose") With {
                                .Read = Function() Loose, .Write = Sub(v) Loose = v, .DefaultValue = Function() False},
                            New BoolSetting("sound", "Sound") With {.Portable = True,
                                .Read = Function() Sound, .Write = Sub(v) Sound = v, .DefaultValue = Function() False}
                        }
                    }
                }
            }
            Dim viewerPage As New SettingsPage With {
                .Groups = New SettingGroup() {
                    New SettingGroup("view", "View") With {
                        .Rows = New SettingBase() {
                            New NumberSetting("zoom", "Zoom") With {.Portable = True, .Minimum = 10, .Maximum = 400,
                                .Read = Function() Zoom, .Write = Sub(v) Zoom = v, .DefaultValue = Function() 100},
                            New DecimalSetting("ratio", "Ratio") With {.Portable = True, .Minimum = 0D, .Maximum = 4D,
                                .Read = Function() Ratio, .Write = Sub(v) Ratio = v}
                        }
                    }
                }
            }
            Return New List(Of TransferPart) From {
                New TransferPart("general", "General", generalPage),
                New TransferPart("viewer", "Viewer", viewerPage)
            }
        End Function
    End Class

    <Theory>
    <InlineData("0.16.0", 40, 94)>
    <InlineData("0.18.1", 40, 95)>
    <InlineData("0.19.2", 42, 95)>
    Public Sub Earlier_release_token_fixtures_match_current_themes_and_metrics(
        releaseVersion As String,
        expectedRoles As Integer,
        expectedOrdinaryMetrics As Integer)
        Dim jsonText As String = ReadFixture(releaseVersion, "uikit-tokens.json")
        Using doc As JsonDocument = JsonDocument.Parse(jsonText)
            Dim root As JsonElement = doc.RootElement
            Assert.Equal("Sza.UiKit", root.GetProperty("generator").GetString())

            Dim themes As JsonElement = root.GetProperty("themes")
            For Each themeName As String In KitThemes.Names
                Dim themeObj As JsonElement = themes.GetProperty(themeName)
                Dim palette As KitPalette = KitThemes.For(themeName)
                Assert.Equal(palette.IsDark, themeObj.GetProperty("isDark").GetBoolean())
                Assert.Equal(palette.IsHighContrast, themeObj.GetProperty("isHighContrast").GetBoolean())

                Dim roleCount As Integer = 0
                For Each roleProp As JsonProperty In themeObj.GetProperty("roles").EnumerateObject()
                    roleCount += 1
                    Assert.Equal(HexOf(palette.ColorOf(roleProp.Name)), roleProp.Value.GetString())
                Next
                Assert.Equal(expectedRoles, roleCount)
            Next

            Dim profiles As JsonElement = root.GetProperty("profiles")
            Sta.Run(
                Sub()
                    For Each profileName As String In New String() {"compact", "ordinary", "touch"}
                        Dim profileObj As JsonElement = profiles.GetProperty(profileName)
                        Assert.Equal(1.0, profileObj.GetProperty("factor").GetDouble())
                        Dim profile As KitProfile = DirectCast([Enum].Parse(GetType(KitProfile), profileName, ignoreCase:=True), KitProfile)
                        Dim resources As ResourceDictionary = MetricResources.Build(KitMetrics.ForProfile(profile, 1.0))

                        Dim metricCount As Integer = 0
                        For Each metricProp As JsonProperty In profileObj.GetProperty("metrics").EnumerateObject()
                            metricCount += 1
                            Assert.True(resources.Contains(metricProp.Name),
                                        $"Missing metric '{metricProp.Name}' from {releaseVersion}/{profileName}")
                            Dim currentValue As Object = resources(metricProp.Name)
                            If TypeOf currentValue Is Double Then
                                Assert.Equal(CDbl(currentValue), metricProp.Value.GetDouble(), 6)
                            ElseIf TypeOf currentValue Is CornerRadius Then
                                Assert.Equal(DirectCast(currentValue, CornerRadius).TopLeft, metricProp.Value.GetDouble(), 6)
                            ElseIf TypeOf currentValue Is Thickness Then
                                Dim t As Thickness = DirectCast(currentValue, Thickness)
                                Dim arr As JsonElement = metricProp.Value
                                Assert.Equal(JsonValueKind.Array, arr.ValueKind)
                                Assert.Equal(4, arr.GetArrayLength())
                                Assert.Equal(t.Left, arr(0).GetDouble(), 6)
                                Assert.Equal(t.Top, arr(1).GetDouble(), 6)
                                Assert.Equal(t.Right, arr(2).GetDouble(), 6)
                                Assert.Equal(t.Bottom, arr(3).GetDouble(), 6)
                            Else
                                Assert.Fail($"Unexpected metric type '{currentValue.GetType().Name}' for '{metricProp.Name}'")
                            End If
                        Next
                        If String.Equals(profileName, "ordinary", StringComparison.Ordinal) Then
                            Assert.Equal(expectedOrdinaryMetrics, metricCount)
                        End If
                    Next
                End Sub)
        End Using
    End Sub

    <Fact>
    Public Sub Settings_backup_v1_fixture_from_0192_parses_and_plans_unchanged()
        Dim rawBytes As Byte() = New UTF8Encoding(False).GetBytes(ReadFixture("0.19.2", "settings-backup-v1.json"))
        Dim document As SettingsDocument = SettingsDocument.Parse(rawBytes, Producer)
        Assert.Equal(Producer, document.Producer)
        Assert.Equal("2026-12-26T03:48:00Z", document.ExportedAt)
        Assert.Equal(0, document.Minor)

        Dim fixture As New CompatSettingsFixture()
        Dim plan As SettingsImportPlan = SettingsImportPlan.Build(fixture.Parts(), document, New AllParts())
        Dim mergeChanges As IReadOnlyList(Of TransferChange) = plan.Selected(TransferMode.Merge, Nothing)
        Dim replaceChanges As IReadOnlyList(Of TransferChange) = plan.Selected(TransferMode.Replace, Nothing)

        Assert.Equal(6, mergeChanges.Count)
        Assert.Equal(7, replaceChanges.Count)
        Assert.Contains(mergeChanges, Function(c) c.PartId = "general" AndAlso c.RowId = "notice")
        Assert.Contains(mergeChanges, Function(c) c.PartId = "general" AndAlso c.RowId = "name")
        Assert.Contains(mergeChanges, Function(c) c.PartId = "general" AndAlso c.RowId = "level")
        Assert.Contains(mergeChanges, Function(c) c.PartId = "general" AndAlso c.RowId = "mode")
        Assert.Contains(mergeChanges, Function(c) c.PartId = "viewer" AndAlso c.RowId = "zoom")
        Assert.Contains(mergeChanges, Function(c) c.PartId = "viewer" AndAlso c.RowId = "ratio")
        Assert.Contains(replaceChanges, Function(c) c.PartId = "general" AndAlso c.RowId = "sound" AndAlso c.ReplaceOnly)
        Assert.DoesNotContain(replaceChanges, Function(c) c.RowId = "folder" OrElse c.RowId = "loose")

        Assert.Contains(plan.Skipped, Function(s) s.Reason = SkipReason.UnknownSetting AndAlso s.Subject = "settings.shared.futureKey")
        Assert.Contains(plan.Skipped, Function(s) s.Reason = SkipReason.OtherProduct AndAlso s.Subject = "other-product")
        Assert.Contains(plan.Skipped, Function(s) s.Reason = SkipReason.UnknownPart AndAlso s.Subject.Contains("obsolete-page", StringComparison.Ordinal))
    End Sub

    <Fact>
    Public Sub Key_chord_fixture_from_0192_parses_normalizes_and_rejects_inert_tokens()
        Dim lines As String() = ReadFixture("0.19.2", "key-chords.jsonl").Split({vbCrLf, vbLf}, StringSplitOptions.RemoveEmptyEntries)
        Assert.Equal(17, lines.Length)

        For Each line As String In lines
            Using doc As JsonDocument = JsonDocument.Parse(line)
                Dim row As JsonElement = doc.RootElement
                Dim token As String = row.GetProperty("in").GetString()
                Dim inert As Boolean = row.GetProperty("inert").GetBoolean()
                Dim chord As KeyChord = Nothing
                Dim ok As Boolean = KeyChord.TryParseToken(token, chord)
                If inert Then
                    Assert.False(ok, $"Expected inert chord token '{token}' to be rejected.")
                Else
                    Assert.True(ok, $"Expected chord token '{token}' to parse.")
                    Assert.Equal(row.GetProperty("canonical").GetString(), chord.ToCanonicalToken())
                    Assert.Equal(row.GetProperty("keyData").GetInt32(), chord.ToKeyData())
                    Assert.Equal(row.GetProperty("extended").GetBoolean(), chord.Extended)
                    Dim expectWin As Boolean = False
                    Dim winProp As JsonElement
                    If row.TryGetProperty("windows", winProp) Then expectWin = winProp.GetBoolean()
                    Assert.Equal(expectWin, chord.Windows)
                End If
            End Using
        Next
    End Sub

    <Fact>
    Public Sub List_state_fixture_from_0192_reads_full_and_legacy_payloads()
        Using doc As JsonDocument = JsonDocument.Parse(ReadFixture("0.19.2", "list-state.json"))
            Dim fullState As ListState = JsonSerializer.Deserialize(Of ListState)(doc.RootElement.GetProperty("full").GetRawText(), JsonOptions)
            Assert.NotNull(fullState)
            Assert.Equal({"name", "source", "next", "result", "id"}, fullState.Visible)
            Assert.Equal("next", fullState.SortColumn)
            Assert.True(fullState.SortDescending)
            Assert.Equal({"id", "name", "source", "next", "result"}, fullState.Order)
            Assert.Equal(240.0, fullState.Widths("name"))
            Assert.Equal(180.0, fullState.Widths("source"))
            Assert.Equal("Details", fullState.Presentation)
            Assert.Equal("ready", fullState.Facets("state"))
            Assert.Equal(180.0, fullState.DetailsHeightUnits)
            Assert.Equal(320.0, fullState.DetailsWidthUnits)

            Dim hostFull As New ShellFixtureHost()
            hostFull.ListStates("ctx|fixture-operations") = fullState
            Dim spec = ListFixtures.Operations(ListFixtures.Rows(5), New List(Of String)())
            Dim storeFull As New ListStateStore(hostFull, "ctx", spec.CreateSource())
            Assert.Equal({"name", "source", "next", "result", "id"}, storeFull.VisibleColumns())
            Assert.Equal(180.0, storeFull.DetailsSizeUnits(beside:=False))
            Assert.Equal(320.0, storeFull.DetailsSizeUnits(beside:=True))
            Assert.Equal(ListPresentation.Details, storeFull.CurrentPresentation())

            Dim legacyState As ListState = JsonSerializer.Deserialize(Of ListState)(doc.RootElement.GetProperty("legacyMinimal").GetRawText(), JsonOptions)
            Assert.NotNull(legacyState)
            Assert.Equal(0.0, legacyState.DetailsHeightUnits)
            Assert.Equal(0.0, legacyState.DetailsWidthUnits)

            Dim hostLegacy As New ShellFixtureHost()
            hostLegacy.ListStates("ctx|fixture-operations") = legacyState
            Dim storeLegacy As New ListStateStore(hostLegacy, "ctx", spec.CreateSource())
            Assert.Equal({"name", "source"}, storeLegacy.VisibleColumns())
            Assert.Equal(0.0, storeLegacy.DetailsSizeUnits(beside:=False))
            Assert.Equal(0.0, storeLegacy.DetailsSizeUnits(beside:=True))
        End Using
    End Sub

    <Fact>
    Public Sub Nav_and_placement_fixture_from_0192_deserializes_unchanged()
        Using doc As JsonDocument = JsonDocument.Parse(ReadFixture("0.19.2", "nav-and-placement.json"))
            Dim nav As NavState = JsonSerializer.Deserialize(Of NavState)(doc.RootElement.GetProperty("nav").GetRawText(), JsonOptions)
            Assert.NotNull(nav)
            Assert.Equal("general", nav.LastPageId)
            Assert.Equal(240, nav.RailWidthUnits)
            Assert.True(nav.Sections("main"))
            Assert.False(nav.Sections("advanced"))
            Assert.Equal("theme", nav.Pages("general").AnchorId)
            Assert.Equal(12.5, nav.Pages("general").AnchorOffset)
            Assert.Equal("language", nav.Pages("general").FocusId)
            Assert.Equal("ordinary", nav.Pages("general").View)

            Dim navLegacy As NavState = JsonSerializer.Deserialize(Of NavState)(doc.RootElement.GetProperty("navLegacy").GetRawText(), JsonOptions)
            Assert.NotNull(navLegacy)
            Assert.Equal("viewer", navLegacy.LastPageId)
            Assert.Equal(0, navLegacy.RailWidthUnits)
            Assert.True(navLegacy.Pages("viewer").Groups("media"))

            Dim placement As KitPlacement = JsonSerializer.Deserialize(Of KitPlacement)(doc.RootElement.GetProperty("placement").GetRawText(), JsonOptions)
            Assert.NotNull(placement)
            Assert.False(placement.IsEmpty)
            Assert.Equal(120, placement.Left)
            Assert.Equal(80, placement.Top)
            Assert.Equal(1024, placement.Width)
            Assert.Equal(680, placement.Height)
            Assert.True(placement.Maximized)

            Dim emptyPlacement As KitPlacement = JsonSerializer.Deserialize(Of KitPlacement)(doc.RootElement.GetProperty("placementEmpty").GetRawText(), JsonOptions)
            Assert.NotNull(emptyPlacement)
            Assert.True(emptyPlacement.IsEmpty)
        End Using
    End Sub

End Class
