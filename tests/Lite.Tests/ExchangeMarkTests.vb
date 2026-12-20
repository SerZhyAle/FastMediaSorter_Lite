#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms
#If COMPANION_TESTS Then
Imports FastMediaSorterCompanion
#End If
Imports Xunit

Public Class ExchangeMarkTests
    Private Shared Function OpenAsset(name As String) As Stream
#If COMPANION_TESTS Then
        Return CompanionAssets.OpenBundledAsset(name)
#Else
        ' Lite.Tests embeds the exchange-mark files but carries the vocabulary glyphs as TestData\glyphs copies.
        Dim bundled As Stream = RuntimeBootstrap.OpenBundledAsset(name)
        If bundled IsNot Nothing Then Return bundled
        Dim glyphFile As String = Path.Combine(AppContext.BaseDirectory, "TestData", "glyphs", Path.GetFileName(name))
        Return If(File.Exists(glyphFile), CType(File.OpenRead(glyphFile), Stream), Nothing)
#End If
    End Function

    <Theory>
    <InlineData(16, 16)>
    <InlineData(20, 20)>
    <InlineData(21, 24)>
    <InlineData(24, 24)>
    <InlineData(28, 28)>
    <InlineData(30, 30)>
    <InlineData(32, 32)>
    <InlineData(33, 36)>
    <InlineData(36, 36)>
    <InlineData(40, 40)>
    <InlineData(42, 42)>
    <InlineData(48, 48)>
    <InlineData(56, 56)>
    <InlineData(64, 64)>
    Public Sub Dpi_slots_use_bundled_artwork_without_upscaling(size As Integer, rasterSize As Integer)
        Dim requested As String = ""
        Using picture = ExchangeMark.Render(size, SystemColors.WindowText,
            Function(name)
                requested = name
                Return OpenAsset(name)
            End Function)
            Assert.Equal(New Size(size, size), picture.Size)
            If Not SystemInformation.HighContrast Then
                Assert.Equal("exchange-mark/png/mark-" & rasterSize.ToString(Globalization.CultureInfo.InvariantCulture) & ".png", requested)
                Dim colours As New Collections.Generic.HashSet(Of Integer)()
                For x = 0 To size - 1
                    For y = 0 To size - 1
                        Dim pixel = picture.GetPixel(x, y)
                        If pixel.A = 255 Then colours.Add(pixel.ToArgb())
                    Next
                Next
                Assert.True(colours.Count >= 5, "The five coloured rays must survive rendering")
            End If
        End Using
    End Sub

    ''' <summary>EXCHANGE-MARK 0.4 rule 6: a held step is copied unchanged, so at 1:1 every pixel of the rendered mark equals
    ''' the vendored catalog PNG (a scaling draw call would blend the part-covered edge pixels).</summary>
    <Theory>
    <InlineData(16)>
    <InlineData(24)>
    <InlineData(32)>
    Public Sub Held_steps_are_copied_pixel_for_pixel(size As Integer)
        If SystemInformation.HighContrast Then Return
        Dim name As String = "exchange-mark/png/mark-" & size.ToString(Globalization.CultureInfo.InvariantCulture) & ".png"
        Using stream As Stream = OpenAsset(name), expected As New Bitmap(stream),
              picture = ExchangeMark.Render(size, SystemColors.WindowText, AddressOf OpenAsset)
            Assert.Equal(expected.Size, picture.Size)
            For x = 0 To size - 1
                For y = 0 To size - 1
                    Assert.Equal(expected.GetPixel(x, y).ToArgb(), picture.GetPixel(x, y).ToArgb())
                Next
            Next
        End Using
    End Sub

    <Fact>
    Public Sub Exchange_controls_draw_the_vocabulary_exchange_glyph()
        ' ICON-SET 0.37 accepted source.exchange-server as the exchange mark's one-tone glyph (ticket L0325).
        For Each name In {"res_DevicesAdd", "managerSettingsNav_exchange"}
            Dim meaning = IconMap.GetMeaning(name)
            Assert.Equal("source.exchange-server", meaning.GlyphId)
            Assert.True(meaning.IsVocabulary, name)
            Using picture = GlyphRenderer.Render(meaning.GlyphId, 32, Color.White, AddressOf OpenAsset)
                Assert.Equal(New Size(32, 32), picture.Size)
                Assert.True(Enumerable.Range(0, 32).Any(Function(x) Enumerable.Range(0, 32).Any(Function(y) picture.GetPixel(x, y).A > 128)))
            End Using
        Next
    End Sub

    <Fact>
    Public Sub Image_only_mark_uses_the_existing_localized_CW_term()
        Assert.Equal(Localization.T("Сервер обмена"), ExchangeMark.AccessibleName())
        Assert.True(Localization.All.Any(Function(row) row.Key = "Сервер обмена" AndAlso row.Value.Length = 12))
    End Sub

    <Fact>
    Public Sub Native_account_list_can_create_and_recreate_its_handle_after_the_temporary_bitmap_is_disposed()
        Dim failure As Exception = Nothing
        Dim thread As New Threading.Thread(
            Sub()
                Try
                    Using list As New ListView With {.View = View.Details, .Size = New Size(300, 100)}
                        list.Columns.Add("Account", 280)
                        list.Items.Add("alice")
                        ExchangeMark.ApplyAccounts(list, AddressOf OpenAsset)
                        Dim handle As IntPtr = list.Handle
                        Assert.NotEqual(IntPtr.Zero, handle)
                        list.ForeColor = Color.Blue
                        Using snapshot As New Bitmap(300, 100)
                            list.DrawToBitmap(snapshot, New Rectangle(0, 0, 300, 100))
                        End Using
                        Assert.Equal("exchange", list.Items(0).ImageKey)
                    End Using
                Catch ex As Exception
                    failure = ex
                End Try
            End Sub)
        thread.SetApartmentState(Threading.ApartmentState.STA)
        thread.Start()
        Assert.True(thread.Join(10000), "The native list handle must not recurse or hang")
        If failure IsNot Nothing Then Throw failure
    End Sub

#If Not COMPANION_TESTS Then
    ''' <summary>Spec 248 S1, S2 and S5: the server program's icon comes from the vendored catalog ICO through the version
    ''' resource at build time (not patched in afterwards), staging copies the built pair untouched, and the collector shortcut
    ''' of the Server installer takes its icon from the installed server program.</summary>
    <Fact>
    Public Sub Server_program_icon_is_built_in_and_the_server_shortcut_carries_it()
        Dim root As String = Nothing
        Dim dir As New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing AndAlso root Is Nothing
            If File.Exists(Path.Combine(dir.FullName, "FastMediaSorter.sln")) Then root = dir.FullName
            dir = dir.Parent
        End While
        Assert.NotNull(root)

        Dim ico As String = Path.Combine(root, "assets", "exchange-mark", "ico", "exchange-server.ico")
        Dim header As Byte() = File.ReadAllBytes(ico).Take(4).ToArray()
        Assert.Equal(New Byte() {0, 0, 1, 0}, header)

        Dim versionInfo As String = File.ReadAllText(Path.Combine(root, "exchange-server", "versioninfo.json"))
        Assert.Contains("""IconPath"": ""../assets/exchange-mark/ico/exchange-server.ico""", versionInfo, StringComparison.Ordinal)

        Dim build As String = File.ReadAllText(Path.Combine(root, "exchange-server", "build.ps1"))
        ' goversioninfo resolves a relative IconPath against the folder it runs in (a temp folder), so the build passes an absolute path
        ' once, in the one argument list that both the online and the offline-proxy attempts use.
        Assert.Contains("'-icon', (Join-Path (Split-Path $ModuleDir -Parent) 'assets/exchange-mark/ico/exchange-server.ico')", build, StringComparison.Ordinal)
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(build, "'-icon'").Count)

        Dim staging As String = File.ReadAllText(Path.Combine(root, "scripts", "Stage-ExchangePayload.ps1"))
        Assert.Contains("Copy-FileDoItem -Source $exe -Destination $dest -Replace -Permanent", staging, StringComparison.Ordinal)
        Assert.Contains("Copy-FileDoItem -Source $sha -Destination $dest -Replace -Permanent", staging, StringComparison.Ordinal)

        Dim serverSetup As String = File.ReadAllText(Path.Combine(root, "publishing", "installer", "FastMediaSorterServer.iss"))
        Dim collector As String = serverSetup.Split({vbLf}, StringSplitOptions.None).Single(Function(l) l.Contains("{cm:CollectStateIcon}", StringComparison.Ordinal) AndAlso l.StartsWith("Name:", StringComparison.Ordinal))
        Assert.Contains("IconFilename: ""{app}\exchange\fms-exchange-server.exe""", collector, StringComparison.Ordinal)
    End Sub
#End If
End Class
#End If
