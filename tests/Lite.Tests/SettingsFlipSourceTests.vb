Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions
Imports Xunit

''' <summary>FMSWIN-0480 / FMSWIN-0485 (spec 20 slices 20-Z1a/Z1e/Z1g, spec 21 slice 21-Z): every mainline Settings
''' entry point opens the kit Settings window unconditionally without FMS_UI_KIT, no mainline code references Table_Form,
''' and the net48 fallback keeps its old Table_Form branches.</summary>
Public Class SettingsFlipSourceTests

    Private Shared Function SrcDir() As String
        Dim root As New DirectoryInfo(AppContext.BaseDirectory)
        While root IsNot Nothing AndAlso Not File.Exists(Path.Combine(root.FullName, "src", "Main_Form.vb"))
            root = root.Parent
        End While
        Assert.NotNull(root)
        Return Path.Combine(root.FullName, "src")
    End Function

    Private Shared Function Source(name As String) As String
        Dim fullPath As String = Path.Combine(SrcDir(), name)
        Assert.True(File.Exists(fullPath), "missing source: " & name)
        Return File.ReadAllText(fullPath).Replace(vbCrLf, vbLf).Replace(vbLf, vbCrLf)
    End Function

    <Fact>
    Public Sub NoSettingsSwitchLeft()
        Dim files As String() = {
            "Main_Form.KeyboardInput.vb",
            "Main_Form.OcrTranslate.vb",
            "Main_Form.vb",
            "Main_Form.Lifecycle.vb",
            "Main_Form.ResourceOpen.vb",
            "Main_Form.AppCommands.vb"
        }
        For Each name As String In files
            Dim text As String = Source(name)
            Assert.DoesNotContain("KitSwitch.UseKit(""settings"")", text)
            Assert.DoesNotContain("KitSwitch.UseKit(SettingsWindow.Id)", text)
        Next
        Dim hostText As String = Source("Main_Form.SettingsHost.vb")
        Assert.DoesNotContain("ShowOldSettingsWindowAt", hostText)
    End Sub

    <Fact>
    Public Sub Net48FallbackStaysIntact()
        Assert.Contains("ShowOldSettingsWindow()", Source("Main_Form.KeyboardInput.vb"))
        Assert.Contains("Table_Form.SelectOcrTab()", Source("Main_Form.OcrTranslate.vb"))
        Assert.Contains("Table_Form.Show(Me)", Source("Main_Form.vb"))
        Assert.Contains("Table_Form.Show(Me)", Source("Main_Form.Lifecycle.vb"))
        Assert.Contains("If(SettingsWindowOpener.IsOpen, ""1"", ""0"")", Source("Main_Form.Lifecycle.vb"))
    End Sub

    <Fact>
    Public Sub MainlineNamesNoOldWindow()
        Dim files As String() = {
            "Main_Form.vb",
            "Main_Form.KeyboardInput.vb",
            "Main_Form.Lifecycle.vb",
            "Main_Form.Localization.vb",
            "Main_Form.ModernPreferences.vb",
            "Main_Form.Welcome.vb"
        }
        Dim hits As New List(Of String)()
        For Each name As String In files
            Dim stack As New List(Of Boolean)()
            Dim lines As String() = Source(name).Split({vbCrLf}, StringSplitOptions.None)
            For i As Integer = 0 To lines.Length - 1
                Dim trimmed As String = lines(i).Trim()
                If trimmed.StartsWith("'", StringComparison.Ordinal) Then Continue For
                Dim directive As Match = Regex.Match(trimmed, "^#If\s+(Not\s+)?NETFRAMEWORK\s+Then\b")
                If directive.Success Then
                    stack.Add(directive.Groups(1).Success)
                    Continue For
                End If
                If trimmed.StartsWith("#If ", StringComparison.Ordinal) Then
                    stack.Add(True)
                    Continue For
                End If
                If trimmed.StartsWith("#Else", StringComparison.Ordinal) Then
                    If stack.Count > 0 Then stack(stack.Count - 1) = Not stack(stack.Count - 1)
                    Continue For
                End If
                If trimmed.StartsWith("#End If", StringComparison.Ordinal) Then
                    If stack.Count > 0 Then stack.RemoveAt(stack.Count - 1)
                    Continue For
                End If
                Dim inMainline As Boolean = stack.All(Function(b) b)
                If inMainline AndAlso Regex.IsMatch(trimmed, "\bTable_Form\b") Then
                    hits.Add(name & ":" & (i + 1).ToString() & " " & trimmed)
                End If
            Next
        Next
        Assert.True(hits.Count = 0, "Mainline code still names Table_Form: " & String.Join("; ", hits))
    End Sub

    <Fact>
    Public Sub OldWindowNotOnMainline()
        Dim src As String = SrcDir()
        For Each wrapped As String In {"Table_Form.vb", "Table_Form.Designer.vb", "Table_Form.Ocr.vb", "File_Details_Form.vb", "Image_Panel_Form.vb"}
            Dim firstLine As String = File.ReadAllLines(Path.Combine(src, wrapped)).
                Select(Function(l) l.TrimStart(ChrW(&HFEFF)).Trim()).
                First(Function(l) l.Length > 0)
            Assert.Equal("#If NETFRAMEWORK Then", firstLine)
        Next
        For Each emptied As String In {"Table_Form.LazyPages.vb", "Table_Form.Documents.vb", "Table_Form.ShareLauncher.vb",
                                       "Table_Form.SendLogs.vb", "Table_Form.SettingsGroups.vb", "Table_Form.SettingsDiscovery.vb",
                                       "Table_Form.ProfileReset.vb"}
            Assert.DoesNotContain("Class ", File.ReadAllText(Path.Combine(src, emptied)))
        Next
        For Each deleted As String In {"Table_Form.ModernLayout.vb", "Table_Form.ExpandedSettings.vb", "Table_Form.RemoteControl.vb",
                                       "Exchange_Devices_Panel.vb", "Resource_List_Panel.vb", "Image_Editor_Form.vb", "NotifyToast.vb"}
            Assert.False(File.Exists(Path.Combine(src, deleted)), deleted & " must not exist")
        Next
        Dim modernProj As String = File.ReadAllText(Path.Combine(src, "Modern", "FastMediaSorter.Modern.vbproj"))
        Assert.DoesNotContain("Table_Form.resx", modernProj)
    End Sub

End Class
