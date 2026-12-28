#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.IO.Compression
Imports System.Linq
Imports System.Text
Imports System.Text.Json
Imports Xunit

''' <summary>
''' Ticket FMSWIN-0379 P3: the extra text entries of the send-logs archive. The Share Manager's flow hands the last
''' diagnostics result to <c>LogPackage.BuildServerLogs</c> as one entry, <c>diagnostics.json</c>; the archive writes it
''' beside the logs, lists it in the consent list and passes its text through the redaction report.txt takes. Nothing
''' here touches the real machine: the layout is a throw-away folder and the hosting block is answered by stubs.
'''
''' The redactor gives every line a 50 ms match budget, so these facts run alone (the same collection as
''' <see cref="LogPackageTests"/>).
''' </summary>
<Collection("RedactionTiming")>
Public Class LogPackageExtraEntryTests

    Private NotInheritable Class Layout
        Implements IDisposable

        Public ReadOnly Root As String
        Public ReadOnly Exe As String
        Public ReadOnly Dest As String

        Public Sub New()
            Root = Path.Combine(Path.GetTempPath(), "fms-logextra-" & Guid.NewGuid().ToString("N"))
            Exe = Path.Combine(Root, "exe")
            Dest = Path.Combine(Root, "dest")
            For Each dir As String In {Exe, Dest, Path.Combine(Root, "local"), Path.Combine(Root, "common"), Path.Combine(Root, "temp")}
                Directory.CreateDirectory(dir)
            Next
        End Sub

        Public Function Roots() As LogPackage.LogSourceRoots
            Return New LogPackage.LogSourceRoots With {
                .ExeDir = Exe, .LocalAppData = Path.Combine(Root, "local"), .CommonAppData = Path.Combine(Root, "common"),
                .TempDir = Path.Combine(Root, "temp"), .SystemTempDir = Path.Combine(Root, "system-temp"),
                .ExchangeDataDirOverride = "", .WorkerDataDirOverride = "",
                .OwnLogPath = Path.Combine(Exe, "current.log")}
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            Try
                Directory.Delete(Root, True)
            Catch
            End Try
        End Sub
    End Class

    ''' <summary>The injectable builder, the way the Share Manager calls it (<paramref name="serverMode"/>: every
    ''' retained server log, no folder scan - the enumerator is empty) or the viewer's way (the fixed source list).</summary>
    Private Shared Function Build(l As Layout, serverMode As Boolean,
                                  ParamArray extras As KeyValuePair(Of String, String)()) As LogPackage.LogPackageResult
        Return LogPackage.Build(Function() New List(Of KeyValuePair(Of String, Object))(),
                                New DateTime(2026, 11, 24, 12, 0, 0), l.Dest, Nothing, l.Roots(), Nothing,
                                HostingProbes.Absent(), serverMode, Function(folder As String) Enumerable.Empty(Of String)(), extras)
    End Function

    Private Shared Function Extra(name As String, text As String) As KeyValuePair(Of String, String)
        Return New KeyValuePair(Of String, String)(name, text)
    End Function

    ''' <summary>JSON written with single quotes, so the test text stays readable in a VB string.</summary>
    Private Shared Function Q(text As String) As String
        Return text.Replace("'"c, """"c)
    End Function

    Private Shared Function ReadEntry(zipPath As String, entryName As String) As String
        Using archive As ZipArchive = ZipFile.OpenRead(zipPath)
            Dim entry As ZipArchiveEntry = archive.GetEntry(entryName)
            Assert.True(entry IsNot Nothing, "the archive has no entry " & entryName)
            Using reader As New StreamReader(entry.Open(), New UTF8Encoding(False))
                Return reader.ReadToEnd()
            End Using
        End Using
    End Function

    Private Shared Function EntryNames(zipPath As String) As List(Of String)
        Using archive As ZipArchive = ZipFile.OpenRead(zipPath)
            Return archive.Entries.Select(Function(e) e.FullName).ToList()
        End Using
    End Function

    ' ---------------------------------------------------------------------------- the seam ------

    <Fact>
    Public Sub BuildServerLogs_takes_the_extra_entries_as_its_only_optional_parameter_and_the_viewer_Build_is_unchanged()
        Dim server As System.Reflection.ParameterInfo() = GetType(LogPackage).GetMethod("BuildServerLogs").GetParameters()
        Assert.Single(server)
        Assert.True(server(0).IsOptional, "an existing caller passes nothing")
        Assert.Equal(GetType(IReadOnlyList(Of KeyValuePair(Of String, String))), server(0).ParameterType)
        Assert.Empty(GetType(LogPackage).GetMethod("Build", Type.EmptyTypes).GetParameters())
    End Sub

    ' ------------------------------------------------------------------------ what is written ----

    <Theory>
    <InlineData(False)>
    <InlineData(True)>
    Public Sub An_extra_json_entry_lands_in_the_archive_listed_by_name_indented_and_free_of_the_profile_path(serverMode As Boolean)
        Using l As New Layout()
            ' The indented form of the envelope the Share Manager builds: every bare "{" line must survive, and the
            ' path inside the string carries the doubled backslashes of JSON.
            Dim document As String = Q(
                "{" & vbLf &
                "  'schemaVersion': 1," & vbLf &
                "  'checks': [" & vbLf &
                "    { 'check': 'worker', 'reason': 'Folder C:\\Users\\alice\\Documents\\x.txt is missing' }" & vbLf &
                "  ]" & vbLf &
                "}")
            Dim result As LogPackage.LogPackageResult = Build(l, serverMode, Extra("diagnostics.json", document))
            Assert.False(String.IsNullOrEmpty(result.Path), result.ErrorText)
            Assert.Equal(New String() {"environment.txt", "report.txt", "diagnostics.json"}, result.Entries.Take(3).ToArray())

            Dim text As String = ReadEntry(result.Path, "diagnostics.json")
            Assert.DoesNotContain("alice", text)
            Assert.Contains("<USER>", text)
            Assert.DoesNotContain("[REDACTED]", text)
            Assert.True(text.Split(ChrW(10)).Length > 4, "the entry keeps its indented form")
            Using parsed As JsonDocument = JsonDocument.Parse(text)
                Assert.Equal(1, parsed.RootElement.GetProperty("schemaVersion").GetInt32())
                Assert.Equal("worker", parsed.RootElement.GetProperty("checks")(0).GetProperty("check").GetString())
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub A_secret_shaped_value_in_a_json_entry_never_reaches_the_archive()
        Using l As New Layout()
            Dim result As LogPackage.LogPackageResult = Build(l, True,
                Extra("value.json", Q("{ 'schemaVersion': 1, 'note': 'password=hunter2' }")),
                Extra("named.json", Q("{ 'schemaVersion': 1, 'password': 'hunter3' }")))
            Assert.False(String.IsNullOrEmpty(result.Path), result.ErrorText)
            Dim value As String = ReadEntry(result.Path, "value.json")
            Dim named As String = ReadEntry(result.Path, "named.json")
            Assert.DoesNotContain("hunter2", value)
            Assert.DoesNotContain("hunter3", named)
            Assert.Contains("[REDACTED]", value)
            Assert.Contains("[REDACTED]", named)
        End Using
    End Sub

    <Fact>
    Public Sub A_plain_text_entry_is_redacted_line_by_line_like_report_txt()
        Using l As New Layout()
            Dim result As LogPackage.LogPackageResult = Build(l, False,
                Extra("note.txt", "password=hunter2" & vbLf & "Folder C:\Users\alice\Documents\x.txt is missing"))
            Assert.False(String.IsNullOrEmpty(result.Path), result.ErrorText)
            Dim text As String = ReadEntry(result.Path, "note.txt")
            Assert.DoesNotContain("hunter2", text)
            Assert.DoesNotContain("alice", text)
            Assert.Contains("[REDACTED]", text)
            Assert.Contains("<USER>", text)
        End Using
    End Sub

    <Fact>
    Public Sub A_json_entry_that_does_not_parse_is_still_redacted_as_text()
        Using l As New Layout()
            Dim result As LogPackage.LogPackageResult = Build(l, False, Extra("broken.json", "{ not json" & vbLf & "token=abc123"))
            Assert.False(String.IsNullOrEmpty(result.Path), result.ErrorText)
            Dim text As String = ReadEntry(result.Path, "broken.json")
            Assert.DoesNotContain("abc123", text)
        End Using
    End Sub

    ' ------------------------------------------------------------------------------ refusals ----

    <Fact>
    Public Sub An_entry_with_an_unsafe_or_used_name_or_an_oversize_text_is_refused_and_never_written()
        Using l As New Layout()
            Const planted As String = "PLANTED-REFUSED-TEXT"
            Dim refusedNames As String() = {"..\evil.json", "../evil.json", "sub/a.json", "sub\a.json", "..", "a..b.json",
                                            "C:evil.json", "", "   ", Nothing, "tab" & vbTab & ".json",
                                            "report.txt", "ENVIRONMENT.TXT", "Report.Txt"}
            Dim extras As New List(Of KeyValuePair(Of String, String))()
            For Each name As String In refusedNames
                extras.Add(Extra(name, planted))
            Next
            extras.Add(Extra("ok.json", Q("{ 'a': 1 }")))
            extras.Add(Extra("OK.JSON", planted))
            extras.Add(Extra("big.json", New String("a"c, 2 * 1024 * 1024 + 1)))

            Dim result As LogPackage.LogPackageResult = Build(l, False, extras.ToArray())
            Assert.False(String.IsNullOrEmpty(result.Path), result.ErrorText)

            Dim expected As String() = {"environment.txt", "report.txt", "ok.json", "logs/session.log"}
            Assert.Equal(expected, result.Entries.ToArray())
            Dim names As List(Of String) = EntryNames(result.Path)
            Assert.Equal(expected, names.ToArray())
            For Each name As String In names
                Assert.DoesNotContain(planted, ReadEntry(result.Path, name))
            Next
            Using parsed As JsonDocument = JsonDocument.Parse(ReadEntry(result.Path, "ok.json"))
                Assert.Equal(1, parsed.RootElement.GetProperty("a").GetInt32())
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub A_name_an_archive_source_already_uses_is_refused_and_the_log_keeps_its_content()
        Using l As New Layout()
            File.WriteAllText(Path.Combine(l.Exe, "current.log"), "real viewer line" & vbLf, New UTF8Encoding(False))
            Dim result As LogPackage.LogPackageResult = Build(l, False,
                Extra("current.log", "PLANTED-OVER-THE-LOG"),
                Extra("Dup.json", Q("{ 'n': 1 }")),
                Extra("dup.json", Q("{ 'n': 2 }")))
            Assert.False(String.IsNullOrEmpty(result.Path), result.ErrorText)
            Dim log As String = ReadEntry(result.Path, "current.log")
            Assert.Contains("real viewer line", log)
            Assert.DoesNotContain("PLANTED-OVER-THE-LOG", log)
            ' A List's own Count property blocks the parameterless/predicate Count extension, so the count
            ' goes through Where (FMSWIN-0432).
            Assert.Equal(1, EntryNames(result.Path).Where(Function(n) String.Equals(n, "dup.json", StringComparison.OrdinalIgnoreCase)).Count())
            Assert.Contains("""n"": 1", ReadEntry(result.Path, "Dup.json"))
            Assert.Equal(1, result.Entries.Where(Function(n) String.Equals(n, "dup.json", StringComparison.OrdinalIgnoreCase)).Count())
        End Using
    End Sub

    <Fact>
    Public Sub Without_extra_entries_the_archive_is_what_it_was()
        Using l As New Layout()
            Dim result As LogPackage.LogPackageResult = Build(l, False)
            Assert.False(String.IsNullOrEmpty(result.Path), result.ErrorText)
            Assert.Equal(New String() {"environment.txt", "report.txt", "logs/session.log"}, result.Entries.ToArray())
            Assert.Equal(New String() {"environment.txt", "report.txt", "logs/session.log"}, EntryNames(result.Path).ToArray())
        End Using
    End Sub
End Class
#End If
