Option Strict On

Imports System.Text
Imports System.Text.Json
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell
Imports Xunit

''' <summary>FMSWIN-0896: "Export all settings" and "Import settings" - the envelope, the allowlist, the refusals of the
''' contract (SETTINGS-BACKUP 0.2 rule 3), Merge and Replace, ticked pages, the all-or-nothing apply and the undo.</summary>
<Trait("Kind", "UiKit")>
Public NotInheritable Class SettingsTransferFacts

    Private Const Producer As String = "demo-app"

    Private NotInheritable Class AllParts
        Implements IInstalledParts

        Public ReadOnly Property SetId As String Implements IInstalledParts.SetId
            Get
                Return "test"
            End Get
        End Property

        Public Function Has(partId As String) As Boolean Implements IInstalledParts.Has
            Return partId = "viewer"
        End Function
    End Class

    ''' <summary>Two pages with the rows an export must tell apart; the state lives in the fields.</summary>
    Private NotInheritable Class Fixture
        Public Notice As Boolean = False               ' default True, portable
        Public Name As String = "mine"                 ' default "factory", portable
        Public Level As Integer = 7                    ' default 3, 1..10, portable
        Public Mode As String = "fast"                 ' default "safe", portable
        Public Folder As String = "D:\private"         ' a path row declared portable: still never written
        Public Pending As String = "draft"             ' a draft row declared portable: still never written
        Public Loose As Boolean = True                 ' not declared
        Public Zoom As Integer = 150                   ' default 100, portable, page two
        Public Ratio As Decimal = 1.5D                 ' no default, portable, page two
        Public Remote As Boolean = True                ' needs a part that is not installed
        Public Committed As New List(Of String)()
        Public FailOn As String = ""

        Private Sub SetLevel(v As Integer)
            If String.Equals(FailOn, "level", StringComparison.Ordinal) Then Throw New InvalidOperationException("level")
            Level = v
        End Sub

        Public Function General() As SettingsPage
            Return New SettingsPage With {
                .AfterCommit = Sub(id) Committed.Add(id),
                .Groups = New SettingGroup() {
                    New SettingGroup("main", "Main") With {
                        .Rows = New SettingBase() {
                            New BoolSetting("notice", "Notice") With {.Portable = True,
                                .Read = Function() Notice, .Write = Sub(v) Notice = v, .DefaultValue = Function() True},
                            New TextSetting("name", "Name") With {.Portable = True,
                                .Read = Function() Name, .Write = Sub(v) Name = v, .DefaultValue = Function() "factory"},
                            New SliderSetting("level", "Level") With {.Portable = True, .Minimum = 1, .Maximum = 10,
                                .Read = Function() Level, .Write = AddressOf SetLevel, .DefaultValue = Function() 3},
                            New ChoiceSetting("mode", "Mode") With {.Portable = True,
                                .Choices = Function() New ChoiceItem() {New ChoiceItem("safe", "Safe"), New ChoiceItem("fast", "Fast")},
                                .Read = Function() Mode, .Write = Sub(v) Mode = v, .DefaultValue = Function() "safe"},
                            New PathSetting("folder", "Folder") With {.Portable = True,
                                .Read = Function() Folder, .Write = Sub(v) Folder = v, .DefaultValue = Function() "D:\factory"},
                            New TextSetting("pending", "Pending") With {.Portable = True, .Apply = ApplyMode.Draft, .DraftSet = "set",
                                .Read = Function() Pending, .Write = Sub(v) Pending = v},
                            New BoolSetting("loose", "Loose") With {
                                .Read = Function() Loose, .Write = Sub(v) Loose = v, .DefaultValue = Function() False},
                            New SecretSetting("secret", "Secret") With {.Portable = True, .Write = Sub(v) Name = v},
                            New BoolSetting("remote", "Remote") With {.Portable = True, .Part = "sharing",
                                .Read = Function() Remote, .Write = Sub(v) Remote = v, .DefaultValue = Function() False}
                        }
                    }
                }
            }
        End Function

        Public Function Viewer() As SettingsPage
            Return New SettingsPage With {
                .AfterCommit = Sub(id) Committed.Add(id),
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
        End Function

        Public Function Parts() As IReadOnlyList(Of TransferPart)
            Return New List(Of TransferPart) From {
                New TransferPart("general", "General", General()),
                New TransferPart("viewer", "Viewer", Viewer())}
        End Function
    End Class

    Private Shared ReadOnly Installed As IInstalledParts = New AllParts()

    ''' <summary>A file of the shared envelope whose own subtree is <paramref name="own"/> (JSON text of an object).</summary>
    Private Shared Function Envelope(own As String, Optional product As String = Producer,
                                     Optional extra As String = "", Optional major As Integer = 1,
                                     Optional settings As String = "{}") As String
        Return "{""format"":""sza-settings-backup"",""version"":{""major"":" & major & ",""minor"":0}," &
               """producer"":""" & product & """,""exportedAt"":""2026-12-17T10:00:00Z""," &
               """settings"":" & settings & ",""extensions"":{""" & Producer & """:" & own & extra & "}}"
    End Function

    Private Shared Function Bytes(text As String) As Byte()
        Return New UTF8Encoding(False).GetBytes(text)
    End Function

    Private Shared Function Plan(f As Fixture, text As String) As SettingsImportPlan
        Return SettingsImportPlan.Build(f.Parts(), SettingsDocument.Parse(Bytes(text), Producer), Installed)
    End Function

    Private Shared Function Fault(text As Byte()) As SettingsDocumentFault
        Dim ex As SettingsDocumentException = Assert.Throws(Of SettingsDocumentException)(
            Sub() SettingsDocument.Parse(text, Producer))
        Return ex.Fault
    End Function

    ' ---- the export -------------------------------------------------------------------------------------------------

    <Fact>
    Public Sub Export_writes_the_shared_envelope_with_the_declared_rows_page_by_page()
        Dim f As New Fixture()
        Dim stamp As New DateTime(2026, 12, 17, 10, 30, 0, DateTimeKind.Utc)
        Dim text As String = SettingsExport.Write(f.Parts(), Producer, Installed, stamp)

        Using doc As JsonDocument = JsonDocument.Parse(text)
            Dim root As JsonElement = doc.RootElement
            Assert.Equal("sza-settings-backup", root.GetProperty("format").GetString())
            Assert.Equal(1, root.GetProperty("version").GetProperty("major").GetInt32())
            Assert.Equal(0, root.GetProperty("version").GetProperty("minor").GetInt32())
            Assert.Equal(Producer, root.GetProperty("producer").GetString())
            Assert.Equal("2026-12-17T10:30:00Z", root.GetProperty("exportedAt").GetString())
            Assert.Equal(JsonValueKind.Object, root.GetProperty("settings").ValueKind)
            Assert.Equal(0, root.GetProperty("settings").EnumerateObject().Count())

            Dim excluded As String() = root.GetProperty("excludedCategories").EnumerateArray().Select(Function(e) e.GetString()).ToArray()
            Assert.Contains("passwords", excluded)
            Assert.Contains("history", excluded)
            Assert.Contains("windowPlacement", excluded)
            Assert.Contains("caches", excluded)

            Dim own As JsonElement = root.GetProperty("extensions").GetProperty(Producer)
            Dim general As JsonElement = own.GetProperty("general")
            Assert.False(general.GetProperty("notice").GetBoolean())
            Assert.Equal("mine", general.GetProperty("name").GetString())
            Assert.Equal(7, general.GetProperty("level").GetInt32())
            Assert.Equal("fast", general.GetProperty("mode").GetString())
            Assert.Equal(150, own.GetProperty("viewer").GetProperty("zoom").GetInt32())
            Assert.Equal(1.5D, own.GetProperty("viewer").GetProperty("ratio").GetDecimal())
        End Using
    End Sub

    <Fact>
    Public Sub Export_never_writes_a_path_a_secret_a_draft_row_an_undeclared_row_or_a_row_of_a_missing_part()
        Dim f As New Fixture()
        Dim text As String = SettingsExport.Write(f.Parts(), Producer, Installed)

        Using doc As JsonDocument = JsonDocument.Parse(text)
            Dim general As JsonElement = doc.RootElement.GetProperty("extensions").GetProperty(Producer).GetProperty("general")
            Dim names As String() = general.EnumerateObject().Select(Function(p) p.Name).ToArray()
            Assert.Equal(New String() {"notice", "name", "level", "mode"}, names)
        End Using
        Assert.DoesNotContain("D:\\private", text)
        Assert.Equal(6, SettingsExport.Count(f.Parts(), Installed))
    End Sub

    <Fact>
    Public Sub Export_bytes_are_utf8_without_a_bom()
        Dim data As Byte() = SettingsExport.Bytes("{}")
        Assert.Equal(2, data.Length)
        Assert.Equal(AscW("{"c), CInt(data(0)))
    End Sub

    ' ---- the refusals of the contract --------------------------------------------------------------------------------

    <Fact>
    Public Sub A_file_over_one_mebibyte_is_refused()
        Dim big As Byte() = Bytes(Envelope("{""general"":{""name"":""" & New String("x"c, 1048576) & """}}"))
        Assert.Equal(SettingsDocumentFault.TooLarge, Fault(big))
    End Sub

    <Fact>
    Public Sub Nesting_over_eight_levels_is_refused_and_eight_is_taken()
        ' root 1, extensions 2, producer 3, part 4, row object 5, then three more objects (8)
        Dim eight As String = Envelope("{""general"":{""name"":{""a"":{""b"":{""c"":{""d"":1}}}}}}")
        Assert.NotNull(SettingsDocument.Parse(Bytes(eight), Producer))
        Dim nine As String = Envelope("{""general"":{""name"":{""a"":{""b"":{""c"":{""d"":{""e"":1}}}}}}}")
        Assert.Equal(SettingsDocumentFault.TooDeep, Fault(Bytes(nine)))
    End Sub

    <Fact>
    Public Sub A_name_twice_in_one_object_is_refused_at_any_level()
        Assert.Equal(SettingsDocumentFault.DuplicateKey,
                     Fault(Bytes("{""format"":""sza-settings-backup"",""format"":""x""}")))
        Assert.Equal(SettingsDocumentFault.DuplicateKey,
                     Fault(Bytes(Envelope("{""general"":{""name"":""a"",""name"":""b""}}"))))
    End Sub

    <Fact>
    Public Sub Malformed_json_a_non_object_root_and_a_wrong_format_are_refused()
        Assert.Equal(SettingsDocumentFault.Malformed, Fault(Bytes("{""format"":")))
        Assert.Equal(SettingsDocumentFault.Malformed, Fault(Bytes("{} trailing")))
        Assert.Equal(SettingsDocumentFault.NotObject, Fault(Bytes("[1,2]")))
        Assert.Equal(SettingsDocumentFault.WrongFormat, Fault(Bytes("{""format"":""other"",""version"":{""major"":1}}")))
        Assert.Equal(SettingsDocumentFault.WrongFormat, Fault(Bytes("{""version"":{""major"":1}}")))
    End Sub

    <Fact>
    Public Sub Invalid_utf8_is_refused()
        Dim data As Byte() = Bytes(Envelope("{}"))
        data(20) = &HFF
        Assert.Equal(SettingsDocumentFault.NotUtf8, Fault(data))
    End Sub

    <Fact>
    Public Sub A_newer_major_version_and_a_missing_required_field_are_refused()
        Assert.Equal(SettingsDocumentFault.NewerVersion, Fault(Bytes(Envelope("{}", major:=2))))
        Assert.Equal(SettingsDocumentFault.Incomplete,
                     Fault(Bytes("{""format"":""sza-settings-backup"",""version"":{""major"":1,""minor"":0}}")))
        Assert.Equal(SettingsDocumentFault.Incomplete,
                     Fault(Bytes("{""format"":""sza-settings-backup"",""settings"":{}}")))
        Assert.Equal(SettingsDocumentFault.Incomplete, Fault(Bytes(Envelope("{}", settings:="[]"))))
    End Sub

    <Fact>
    Public Sub A_refused_file_changes_nothing()
        Dim f As New Fixture()
        Dim before As String = f.Name & f.Level & f.Mode
        Assert.Throws(Of SettingsDocumentException)(Sub() SettingsDocument.Parse(Bytes("{""name"":""x"""), Producer))
        Assert.Equal(before, f.Name & f.Level & f.Mode)
        Assert.Empty(f.Committed)
    End Sub

    <Fact>
    Public Sub A_bom_a_minor_version_above_zero_and_an_unknown_producer_are_accepted()
        Dim body As String = Envelope("{""general"":{""name"":""x""}}", product:="a-future-program").Replace("""minor"":0", """minor"":7")
        Dim withBom As Byte() = New Byte() {&HEF, &HBB, &HBF}.Concat(Bytes(body)).ToArray()

        Dim document As SettingsDocument = SettingsDocument.Parse(withBom, Producer)

        Assert.Equal("a-future-program", document.Producer)
        Assert.Equal(7, document.Minor)
        Assert.Equal("2026-12-17T10:00:00Z", document.ExportedAt)
    End Sub

    <Fact>
    Public Sub Other_products_and_unknown_keys_are_skipped_and_told()
        Dim text As String = Envelope("{""general"":{""name"":""x"",""ghost"":1}}",
                                      extra:=",""other-app"":{""x"":{""y"":1}}",
                                      settings:="{""ui.theme"":""dark""}").Replace("""general"":{""name"":""x"",""ghost"":1}", """general"":{""name"":""x"",""ghost"":1},""nowhere"":{""a"":1}")
        Dim f As New Fixture()
        Dim p As SettingsImportPlan = Plan(f, text)

        Dim told As String() = p.Skipped.Select(Function(s) s.Reason.ToString() & ":" & s.Subject).ToArray()
        Assert.Contains("OtherProduct:other-app", told)
        Assert.Contains("UnknownSetting:settings.ui.theme", told)
        Assert.Contains("UnknownRow:general/ghost", told)
        Assert.Contains("UnknownPart:nowhere", told)
        Assert.Equal(1, p.Selected(TransferMode.Merge, Nothing).Count)
    End Sub

    <Fact>
    Public Sub Control_characters_of_a_file_never_reach_the_shown_names()
        Dim text As String = Envelope("{""general"":{""bad" & ChrW(&H202E) & "name"":1}}")
        Dim p As SettingsImportPlan = Plan(New Fixture(), text)

        Assert.DoesNotContain(p.Skipped, Function(s) s.Subject.IndexOf(ChrW(&H202E)) >= 0)
    End Sub

    ' ---- the preview and Merge / Replace ------------------------------------------------------------------------------

    <Fact>
    Public Sub A_round_trip_gives_the_same_values_and_the_preview_of_the_own_file_is_empty()
        Dim f As New Fixture()
        Dim text As String = SettingsExport.Write(f.Parts(), Producer, Installed)

        Assert.Empty(Plan(f, text).Changes)

        f.Notice = True : f.Name = "other" : f.Level = 2 : f.Mode = "safe" : f.Zoom = 20 : f.Ratio = 3D
        Dim p As SettingsImportPlan = Plan(f, text)
        Assert.Equal(6, p.Changes.Count)
        Dim undo As SettingsImportUndo = SettingsImportUndo.Apply(p, TransferMode.Merge, Nothing)

        Assert.False(undo.Failed)
        Assert.Equal(6, undo.Count)
        Assert.False(f.Notice)
        Assert.Equal("mine", f.Name)
        Assert.Equal(7, f.Level)
        Assert.Equal("fast", f.Mode)
        Assert.Equal(150, f.Zoom)
        Assert.Equal(1.5D, f.Ratio)
    End Sub

    <Fact>
    Public Sub The_preview_lists_each_change_in_the_words_of_its_row_and_writes_nothing()
        Dim f As New Fixture()
        Dim p As SettingsImportPlan = Plan(f, Envelope("{""general"":{""notice"":true,""level"":9,""mode"":""safe""}}"))

        Dim lines As String() = p.Selected(TransferMode.Merge, Nothing).Select(Function(c) c.Caption & "|" & c.CurrentText & "|" & c.NewText).ToArray()
        Assert.Equal(New String() {"Notice|Off|On", "Level|7|9", "Mode|Fast|Safe"}, lines)
        Assert.False(f.Notice)
        Assert.Equal(7, f.Level)
        Assert.Empty(f.Committed)
    End Sub

    <Fact>
    Public Sub Merge_keeps_what_the_file_does_not_mention_and_Replace_returns_it_to_its_default()
        Dim f As New Fixture()
        Dim text As String = Envelope("{""general"":{""notice"":true}}")
        Dim p As SettingsImportPlan = Plan(f, text)

        Assert.Equal(1, p.Selected(TransferMode.Merge, Nothing).Count)
        ' name, level and mode are away from their defaults and the file is silent on them
        Assert.Equal(New String() {"notice", "name", "level", "mode"},
                     p.Selected(TransferMode.Replace, Nothing).Select(Function(c) c.RowId).ToArray())

        SettingsImportUndo.Apply(p, TransferMode.Merge, Nothing)
        Assert.True(f.Notice)
        Assert.Equal("mine", f.Name)

        SettingsImportUndo.Apply(p, TransferMode.Replace, Nothing)
        Assert.Equal("factory", f.Name)
        Assert.Equal(3, f.Level)
        Assert.Equal("safe", f.Mode)
        Assert.Equal(1.5D, f.Ratio)       ' the page the file does not mention is left alone, and a row with no default stays
        Assert.Equal(150, f.Zoom)
    End Sub

    <Fact>
    Public Sub A_page_the_file_does_not_mention_is_never_reset_by_Replace()
        Dim f As New Fixture()
        Dim p As SettingsImportPlan = Plan(f, Envelope("{""viewer"":{""zoom"":100}}"))

        Assert.Equal(New String() {"viewer"}, p.Parts.Select(Function(i) i.Id).ToArray())
        Assert.DoesNotContain(p.Changes, Function(c) c.PartId = "general")
    End Sub

    <Fact>
    Public Sub A_value_of_the_wrong_type_or_an_unknown_token_keeps_the_local_value_in_Merge_and_takes_the_default_in_Replace()
        Dim f As New Fixture()
        Dim p As SettingsImportPlan = Plan(f, Envelope("{""general"":{""notice"":""yes"",""mode"":""turbo"",""level"":""high"",""name"":5}}"))

        Dim told As String() = p.Skipped.Select(Function(s) s.Reason.ToString() & ":" & s.Subject).ToArray()
        Assert.Contains("BadValue:general/notice", told)
        Assert.Contains("BadValue:general/mode", told)
        Assert.Contains("BadValue:general/level", told)
        Assert.Contains("BadValue:general/name", told)
        Assert.Empty(p.Selected(TransferMode.Merge, Nothing))
        Assert.Equal(New String() {"notice", "name", "level", "mode"},
                     p.Selected(TransferMode.Replace, Nothing).Select(Function(c) c.RowId).ToArray())
        Assert.Equal("fast", f.Mode)
    End Sub

    <Fact>
    Public Sub A_number_out_of_range_is_taken_at_the_nearest_end_and_told()
        Dim f As New Fixture()
        Dim p As SettingsImportPlan = Plan(f, Envelope("{""general"":{""level"":99},""viewer"":{""zoom"":5,""ratio"":9.5}}"))

        SettingsImportUndo.Apply(p, TransferMode.Merge, Nothing)

        Assert.Equal(10, f.Level)
        Assert.Equal(10, f.Zoom)
        Assert.Equal(4D, f.Ratio)
        Assert.Equal(3, p.Skipped.Where(Function(s) s.Reason = SkipReason.Clamped).Count())
    End Sub

    <Fact>
    Public Sub A_row_declared_a_path_a_secret_or_a_draft_is_never_read_from_a_file()
        Dim f As New Fixture()
        Dim p As SettingsImportPlan = Plan(f, Envelope("{""general"":{""folder"":""E:\\evil"",""secret"":""s"",""pending"":""p""}}"))

        Assert.Empty(p.Selected(TransferMode.Merge, Nothing))
        Assert.Equal("D:\private", f.Folder)
        Assert.Equal("draft", f.Pending)
        Assert.Equal(3, p.Skipped.Where(Function(s) s.Reason = SkipReason.UnknownRow).Count())
    End Sub

    ' ---- the ticked pages, the apply and the undo -----------------------------------------------------------------------

    <Fact>
    Public Sub Only_the_ticked_pages_are_written()
        Dim f As New Fixture()
        Dim p As SettingsImportPlan = Plan(f, Envelope("{""general"":{""notice"":true},""viewer"":{""zoom"":100}}"))

        Dim undo As SettingsImportUndo = SettingsImportUndo.Apply(p, TransferMode.Merge, New String() {"viewer"})

        Assert.Equal(1, undo.Count)
        Assert.Equal(100, f.Zoom)
        Assert.False(f.Notice)
        Assert.Equal(New String() {"zoom"}, f.Committed.ToArray())
    End Sub

    <Fact>
    Public Sub A_refused_write_puts_everything_back_and_reports_the_failure()
        Dim f As New Fixture()
        Dim p As SettingsImportPlan = Plan(f, Envelope("{""general"":{""notice"":true,""name"":""n"",""level"":2,""mode"":""safe""}}"))
        f.FailOn = "level"

        Dim undo As SettingsImportUndo = SettingsImportUndo.Apply(p, TransferMode.Merge, Nothing)

        Assert.True(undo.Failed)
        Assert.Equal(0, undo.Count)
        Assert.False(f.Notice)
        Assert.Equal("mine", f.Name)
        Assert.Equal(7, f.Level)
        Assert.Equal("fast", f.Mode)
    End Sub

    <Fact>
    Public Sub Undo_puts_every_written_row_back_once_and_tells_each_page()
        Dim f As New Fixture()
        Dim p As SettingsImportPlan = Plan(f, Envelope("{""general"":{""notice"":true,""name"":""n""},""viewer"":{""zoom"":100}}"))
        Dim undo As SettingsImportUndo = SettingsImportUndo.Apply(p, TransferMode.Merge, Nothing)
        Assert.Equal(3, undo.Count)
        f.Committed.Clear()
        f.Name = "changed since"

        Assert.Equal(3, undo.Undo())
        Assert.False(f.Notice)
        Assert.Equal("mine", f.Name)
        Assert.Equal(150, f.Zoom)
        Assert.Equal(3, f.Committed.Count)
        Assert.True(undo.IsUsed)
        Assert.Equal(0, undo.Undo())
    End Sub

    <Fact>
    Public Sub An_import_tells_each_written_page_through_its_after_commit()
        Dim f As New Fixture()
        Dim p As SettingsImportPlan = Plan(f, Envelope("{""general"":{""notice"":true,""name"":""n""}}"))

        SettingsImportUndo.Apply(p, TransferMode.Merge, Nothing)

        Assert.Equal(New String() {"notice", "name"}, f.Committed.ToArray())
    End Sub

    ' ---- the commands --------------------------------------------------------------------------------------------------

    <Fact>
    Public Sub The_controller_offers_export_import_and_an_undo_that_shows_only_after_an_import()
        Dim f As New Fixture()
        Dim controller As New SettingsTransferController(f.Parts(), Producer, Function() Nothing, Function() Installed)

        Assert.Equal(New String() {"settings-export", "settings-import", "settings-import-undo"},
                     controller.Commands.Select(Function(c) c.Id).ToArray())
        Assert.Equal("Export all settings", controller.Commands(0).Caption)
        Assert.Equal("Import settings", controller.Commands(1).Caption)
        Assert.False(controller.Commands(2).Visible.Invoke())
        Assert.True(controller.Commands(0).CanRun.Invoke(Nothing))
    End Sub

    <Fact>
    Public Sub Export_and_import_are_off_while_no_row_is_declared()
        Dim page As New SettingsPage With {.Groups = New SettingGroup() {New SettingGroup("g", "G") With {
            .Rows = New SettingBase() {New BoolSetting("b", "B") With {.Read = Function() True, .Write = Sub(v) Exit Sub}}}}}
        Dim controller As New SettingsTransferController(
            New List(Of TransferPart) From {New TransferPart("p", "P", page)}, Producer, Function() Nothing, Function() Installed)

        Assert.False(controller.Commands(0).CanRun.Invoke(Nothing))
        Assert.False(controller.Commands(1).CanRun.Invoke(Nothing))
        Assert.Equal("No setting of this program can be exported.", controller.Commands(0).DisabledReason.Invoke(Nothing))
    End Sub

    <Fact>
    Public Sub The_preview_dialog_has_a_tick_per_page_a_mode_and_a_button_that_counts_the_choice()
        Dim f As New Fixture()
        Dim p As SettingsImportPlan = Plan(f, Envelope("{""general"":{""notice"":true,""ghost"":1},""viewer"":{""zoom"":100}}"))
        Dim dialog As EditorDialog = SettingsTransferController.BuildPreview(p, KitTransferWords.Instance, Sub(r) Exit Sub)

        Dim rows As String() = dialog.Groups.SelectMany(Function(g) g.Rows).Select(Function(r) r.Id).ToArray()
        Assert.Contains("transfer-mode", rows)
        Assert.Contains("transfer-part-general", rows)
        Assert.Contains("transfer-part-viewer", rows)
        Assert.Equal("Import 2 settings", dialog.SaveCaption)

        Dim values As New DraftValues()
        Assert.Equal("Import 2 settings", dialog.SaveCaptionFor.Invoke(values))
        values.SetValue("transfer-part-viewer", False)
        Assert.Equal("Import 1 setting", dialog.SaveCaptionFor.Invoke(values))
    End Sub

    <Fact>
    Public Sub The_preview_save_writes_the_ticked_pages_and_hands_the_undo_back()
        Dim f As New Fixture()
        Dim p As SettingsImportPlan = Plan(f, Envelope("{""general"":{""notice"":true},""viewer"":{""zoom"":100}}"))
        Dim handed As SettingsImportUndo = Nothing
        Dim dialog As EditorDialog = SettingsTransferController.BuildPreview(p, KitTransferWords.Instance, Sub(r) handed = r)
        Dim values As New DraftValues()
        values.SetValue("transfer-part-viewer", False)

        Dim result As DraftResult = dialog.Save.Invoke(values, Nothing).GetAwaiter().GetResult()

        Assert.True(result.IsApplied)
        Assert.NotNull(handed)
        Assert.True(f.Notice)
        Assert.Equal(150, f.Zoom)
    End Sub

    Private NotInheritable Class CapturingTraceListener
        Inherits Diagnostics.TraceListener

        Public ReadOnly Messages As New List(Of String)()

        Public Overrides Sub Write(message As String)
            Messages.Add(message)
        End Sub

        Public Overrides Sub WriteLine(message As String)
            Messages.Add(message)
        End Sub
    End Class

    <Fact>
    Public Sub WriteFile_leaves_no_temporary_file_and_replaces_an_existing_one()
        Dim folder As String = IO.Path.Combine(IO.Path.GetTempPath(), "fms0896-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(folder)
        Try
            Dim target As String = IO.Path.Combine(folder, "settings.json")
            IO.File.WriteAllText(target, "old")
            Assert.True(SettingsTransferController.WriteFile(target, Bytes("{}")))
            Assert.Equal("{}", IO.File.ReadAllText(target))
            Assert.Equal(New String() {target}, IO.Directory.GetFiles(folder))
            Assert.False(SettingsTransferController.WriteFile(IO.Path.Combine(folder, "missing", "x.json"), Bytes("{}")))
            Assert.Equal(New String() {target}, IO.Directory.GetFiles(folder))
        Finally
            IO.Directory.Delete(folder, True)
        End Try
    End Sub

    <Fact>
    Public Sub WriteFile_creates_byte_identical_utf8_json_without_bom_or_temp_leaks()
        Dim folder As String = IO.Path.Combine(IO.Path.GetTempPath(), "fms1409-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(folder)
        Try
            Dim f As New Fixture()
            Dim stamp As New DateTime(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc)
            Dim expected As Byte() = SettingsExport.Bytes(SettingsExport.Write(f.Parts(), Producer, Installed, stamp))
            Dim target As String = IO.Path.Combine(folder, "created.json")

            Assert.True(SettingsTransferController.WriteFile(target, expected))
            Assert.Equal(expected, IO.File.ReadAllBytes(target))
            Assert.Equal(AscW("{"c), CInt(IO.File.ReadAllBytes(target)(0)))
            Assert.Equal(New String() {target}, IO.Directory.GetFiles(folder))
        Finally
            IO.Directory.Delete(folder, True)
        End Try
    End Sub

    <Fact>
    Public Sub WriteFile_replaces_existing_file_with_byte_identical_utf8_json_and_no_temp_leaks()
        Dim folder As String = IO.Path.Combine(IO.Path.GetTempPath(), "fms1409-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(folder)
        Try
            Dim f As New Fixture()
            Dim stamp As New DateTime(2026, 12, 27, 12, 5, 0, DateTimeKind.Utc)
            Dim expected As Byte() = SettingsExport.Bytes(SettingsExport.Write(f.Parts(), Producer, Installed, stamp))
            Dim target As String = IO.Path.Combine(folder, "replace.json")
            IO.File.WriteAllText(target, New String("x"c, expected.Length + 256))

            Assert.True(SettingsTransferController.WriteFile(target, expected))
            Assert.Equal(expected, IO.File.ReadAllBytes(target))
            Assert.Equal(New String() {target}, IO.Directory.GetFiles(folder))
        Finally
            IO.Directory.Delete(folder, True)
        End Try
    End Sub

    <Fact>
    Public Sub WriteFile_failure_logs_returns_false_preserves_target_and_leaks_no_temp_file()
        Dim folder As String = IO.Path.Combine(IO.Path.GetTempPath(), "fms1409-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(folder)
        Dim listener As New CapturingTraceListener()
        Diagnostics.Trace.Listeners.Add(listener)
        Try
            Dim missingTarget As String = IO.Path.Combine(folder, "missing", "settings.json")
            Assert.False(SettingsTransferController.WriteFile(missingTarget, Bytes("{}")))
            Assert.Empty(IO.Directory.GetFiles(folder))

            Dim lockedTarget As String = IO.Path.Combine(folder, "locked.json")
            IO.File.WriteAllText(lockedTarget, "keep-me")
            Using guard As New IO.FileStream(lockedTarget, IO.FileMode.Open, IO.FileAccess.ReadWrite, IO.FileShare.None)
                Assert.False(SettingsTransferController.WriteFile(lockedTarget, Bytes("{""new"":1}")))
            End Using

            Assert.Equal("keep-me", IO.File.ReadAllText(lockedTarget))
            Assert.Equal(New String() {lockedTarget}, IO.Directory.GetFiles(folder))
            Assert.Contains(listener.Messages, Function(m) m.Contains("Settings export ", StringComparison.Ordinal))
        Finally
            Diagnostics.Trace.Listeners.Remove(listener)
            IO.Directory.Delete(folder, True)
        End Try
    End Sub

    <Fact>
    Public Sub ReadFile_refuses_a_missing_and_an_oversized_file()
        Dim folder As String = IO.Path.Combine(IO.Path.GetTempPath(), "fms0896-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(folder)
        Try
            Dim missing As SettingsDocumentException = Assert.Throws(Of SettingsDocumentException)(
                Sub() SettingsDocument.ReadFile(IO.Path.Combine(folder, "none.json"), Producer))
            Assert.Equal(SettingsDocumentFault.Unreadable, missing.Fault)

            Dim big As String = IO.Path.Combine(folder, "big.json")
            IO.File.WriteAllBytes(big, New Byte(1048577) {})
            Dim tooLarge As SettingsDocumentException = Assert.Throws(Of SettingsDocumentException)(
                Sub() SettingsDocument.ReadFile(big, Producer))
            Assert.Equal(SettingsDocumentFault.TooLarge, tooLarge.Fault)
        Finally
            IO.Directory.Delete(folder, True)
        End Try
    End Sub

    <Fact>
    Public Sub The_english_words_name_every_refusal()
        For Each fault As SettingsDocumentFault In [Enum].GetValues(Of SettingsDocumentFault)()
            Assert.False(String.IsNullOrWhiteSpace(KitTransferWords.Instance.Refused(fault, "x")))
        Next
        For Each reason As SkipReason In [Enum].GetValues(Of SkipReason)()
            Assert.Contains("subject", KitTransferWords.Instance.SkipText(reason, "subject"))
        Next
    End Sub

End Class
