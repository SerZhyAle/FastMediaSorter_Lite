Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>
''' APP-SETTINGS rule 11 for the Share Manager (tickets L0333, FMSWIN-0671): the Manager keeps ONE list of its
''' settings - page, group, row, editor kind, caption, stored value name, apply mode, part and default - and
''' that list is generated from the windows themselves, never typed. The two searchable kit windows of the
''' shipped program, share-main and exchange-server (the successors of the two old settings-window
''' destinations, Manager and ExchangeServer, deleted by FMSWIN-0475), are built the way the program builds
''' them, over the Ui.Tests fixtures - no worker, no server, no profile read or written - and every declared
''' row of every page is walked with the kit ModelInventory in model order, with English captions. The text is
''' compared with docs/guides/SHARE_MANAGER_SETTINGS_INVENTORY.md: a setting added, renamed, moved to another
''' page or group, or given another default without regenerating the document fails here.
''' Regenerate with scripts/Export-ManagerSettingsInventory.ps1 (it sets <see cref="WriteVariable"/> and runs
''' this fact); -Check runs the comparison alone. The fact is tagged Kind=UiModel: it judges the model, not a
''' shown window, so the release suite runs it (Run-AllTests keeps Kind=UiModel) and no desktop is needed.
''' The rows of the shut remote administration surface are not settings of the shipped program and stay out.
''' </summary>
<Collection("UiSerial"), Trait("Kind", "UiModel")>
Public Class ManagerSettingsInventoryTests

    ''' <summary>Set to "1" by the generator script: the fact writes the document instead of comparing with it.</summary>
    Friend Const WriteVariable As String = "FMS_SETTINGS_INVENTORY_WRITE"

    Private Const DocumentRelative As String = "docs/guides/SHARE_MANAGER_SETTINGS_INVENTORY.md"
    Private Const NotGeneratedMarker As String = "<!-- inventory:not-generated -->"

    ''' <summary>The two searchable windows of the shipped Share Manager, in the order the document lists them.
    ''' The scheduled windows hold no settings rows.</summary>
    Private Shared ReadOnly WindowIds As String() = {"share-main", "exchange-server"}

    ''' <summary>The part of the shut remote administration gate: its rows are not settings of the shipped
    ''' program, so the inventory leaves them out (as the old window-based fact did, L0333).</summary>
    Private Const ExcludedPart As String = "remote-admin"

    <Fact>
    Public Sub Inventory_document_matches_the_built_windows()
        Dim text As String = BuildDocument()
        Assert.False(String.IsNullOrEmpty(text), "the inventory came out empty")

        Dim target As String = RepoRoot.Combine(DocumentRelative.Replace("/"c, IO.Path.DirectorySeparatorChar))
        If Environment.GetEnvironmentVariable(WriteVariable) = "1" Then
            File.WriteAllText(target, ToCrLf(text), New UTF8Encoding(False))
            Return
        End If

        Assert.True(File.Exists(target), DocumentRelative & " is missing: run scripts/Export-ManagerSettingsInventory.ps1")
        Dim committed As String = File.ReadAllText(target, Encoding.UTF8)
        Assert.False(committed.Contains(NotGeneratedMarker),
                     DocumentRelative & " has not been generated yet: run scripts/Export-ManagerSettingsInventory.ps1 once and keep the result")
        Dim expected As String = ToLf(text)
        Dim actual As String = ToLf(committed)
        Assert.True(String.Equals(expected, actual, StringComparison.Ordinal),
                    DocumentRelative & " differs from the built windows (" & FirstDifference(expected, actual) &
                    "): regenerate it with scripts/Export-ManagerSettingsInventory.ps1")
    End Sub

    ' --- harness ---------------------------------------------------------------------------------------

    ''' <summary>Builds the Manager catalog in English over the Ui.Tests fixtures (nothing is started, nothing is
    ''' asked of a live service, no profile is read) and renders the inventory of the two windows.</summary>
    Private Shared Function BuildDocument() As String
        Using SceneLanguage.Apply("en")
            Dim ctx As ManagerPageContext = ManagerFixture.Context("default", "sharing-exchange")
            Dim catalog As KitCatalog = ManagerUiCatalog.Catalog(ctx)
            Dim blocks As New List(Of String)()
            For Each windowId As String In WindowIds
                blocks.Add(RenderWindow(catalog, windowId))
            Next
            Return Compose(blocks)
        End Using
    End Function

    ''' <summary>The table of one window: one line per declared row, in model order.</summary>
    Private Shared Function RenderWindow(catalog As KitCatalog, windowId As String) As String
        Dim window As WindowSpec = catalog.Find(windowId)
        Assert.True(window IsNot Nothing, "the Manager catalog has no window " & windowId)
        Dim lines As New List(Of String)()
        For Each line As InventoryLine In ModelInventory.Lines(window)
            If String.Equals(line.Part, ExcludedPart, StringComparison.Ordinal) Then Continue For
            lines.Add("| " & String.Join(" | ", New String() {
                          Cell(line.PageId), Cell(line.GroupId), Cell(line.RowId), Cell(line.Kind), Cell(line.Caption),
                          If(String.IsNullOrEmpty(line.Key), "-", Cell(line.Key)),
                          line.Apply.ToString(),
                          If(String.IsNullOrEmpty(line.Part), "-", Cell(line.Part)),
                          If(String.IsNullOrEmpty(line.DefaultText), "not stated", Cell(Stable(line.DefaultText)))}) & " |")
        Next
        Return String.Join(vbLf, lines)
    End Function

    Private Shared Function Compose(blocks As IList(Of String)) As String
        Dim builder As New StringBuilder()
        builder.Append("# Share Manager settings inventory").Append(vbLf).Append(vbLf)
        builder.Append("This document is generated from the kit model of the Share Manager windows by `scripts/Export-ManagerSettingsInventory.ps1`; ").
            Append("do not edit it by hand. It holds no profile value and no secret.").Append(vbLf).Append(vbLf)
        builder.Append("Every line is a row the two searchable windows of the Share Manager declare: its page, its group, its row, ").
            Append("the kind of editor, its caption as written in the English interface, the stored value name, whether the value ").
            Append("applies at once or waits in its draft set, the installed part that gates it, and the default the model ").
            Append("declares. A row with no stored value shows `-` in Key; a default the model does not state shows ").
            Append("`not stated`; a secret field never shows a value: a secret is not loaded into a visual, so no default is ").
            Append("stated for it. A change to a page, a group, a row, a caption or a default moves a line here, and the check ").
            Append("that compares this file with the windows fails until it is regenerated. The window layout is described in ").
            Append("[Sharing settings windows](SHARING_SETTINGS_WINDOWS.md).").Append(vbLf).Append(vbLf)
        Dim titles As String() = {"Share Manager window (share-main)", "Local exchange server window (exchange-server)"}
        For index As Integer = 0 To blocks.Count - 1
            builder.Append("## ").Append(titles(index)).Append(vbLf).Append(vbLf)
            builder.Append("| Page | Group | Row | Kind | Caption | Key | Apply | Part | Default |").Append(vbLf)
            builder.Append("| --- | --- | --- | --- | --- | --- | --- | --- | --- |").Append(vbLf)
            builder.Append(blocks(index)).Append(vbLf).Append(vbLf)
        Next
        Return builder.ToString().TrimEnd() & vbLf
    End Function

    ' --- one cell ---------------------------------------------------------------------------------------

    ''' <summary>The computer, the account and the profile folder are not part of a default.</summary>
    Private Shared Function Stable(text As String) As String
        Dim result As String = text
        Dim replacements As New List(Of KeyValuePair(Of String, String)) From {
            New KeyValuePair(Of String, String)(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "<user profile>"),
            New KeyValuePair(Of String, String)(Environment.MachineName, "<computer name>"),
            New KeyValuePair(Of String, String)(Environment.UserName, "<user name>")}
        For Each pair As KeyValuePair(Of String, String) In replacements
            If pair.Key.Length > 2 Then result = result.Replace(pair.Key, pair.Value, StringComparison.OrdinalIgnoreCase)
        Next
        Return result
    End Function

    ''' <summary>A table cell in the document's house style: one line, the typographic dash, ellipsis and quote
    ''' characters written as plain ones, the pipe escaped.</summary>
    Private Shared Function Cell(text As String) As String
        Dim result As String = If(text, "")
        result = result.Replace(ChrW(&H2026), "..").Replace("...", "..")
        result = result.Replace(ChrW(&H2013), "-").Replace(ChrW(&H2014), "-")
        result = result.Replace(ChrW(&H2018), "'").Replace(ChrW(&H2019), "'")
        result = result.Replace(ChrW(&H201C), """").Replace(ChrW(&H201D), """")
        result = Regex.Replace(result, "\s+", " ").Trim()
        Return result.Replace("|", "\|")
    End Function

    ' --- comparison -------------------------------------------------------------------------------------

    Private Shared Function ToLf(text As String) As String
        Return text.Replace(vbCrLf, vbLf)
    End Function

    Private Shared Function ToCrLf(text As String) As String
        Return ToLf(text).Replace(vbLf, vbCrLf)
    End Function

    ''' <summary>The first line that differs, as "line N: built [..] / committed [..]".</summary>
    Private Shared Function FirstDifference(expected As String, actual As String) As String
        Dim a As String() = expected.Split(ControlChars.Lf)
        Dim b As String() = actual.Split(ControlChars.Lf)
        For index As Integer = 0 To Math.Max(a.Length, b.Length) - 1
            Dim left As String = If(index < a.Length, a(index), "(end)")
            Dim right As String = If(index < b.Length, b(index), "(end)")
            If Not String.Equals(left, right, StringComparison.Ordinal) Then
                Return "line " & (index + 1).ToString(CultureInfo.InvariantCulture) & ": built [" & left & "] / committed [" & right & "]"
            End If
        Next
        Return "no line differs"
    End Function

End Class
