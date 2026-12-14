#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Text.Json

''' <summary>What one job folder holds after the converter has ended (specification 276 section 7.3,
''' OCR-INVOCATION 1.2 item C).</summary>
Public Enum DocHtmlResultState
    ''' <summary>No child directory carrying a converter record: nothing was produced.</summary>
    Missing
    ''' <summary>A record that cannot be parsed, is not the converter's, or names another source.</summary>
    Foreign
    ''' <summary>The record's schemaVersion is above the one this reader knows (item C rule 3).</summary>
    NewerSchema
    ''' <summary>The run never wrote <c>complete</c>: incomplete, never advertised as finished.</summary>
    Incomplete
    ''' <summary>Finished, but the entry is missing, escapes the folder, crosses a reparse point or the tree is too big.</summary>
    Unsafe
    ''' <summary>Finished and the entry verified.</summary>
    Completed
End Enum

''' <summary>The honest outcome of a job: the record and the exit code together (OCR-INVOCATION 1.2 item D), never
''' "exit 0" alone.</summary>
Public Enum DocHtmlJobOutcome
    Converted
    FullyTranslated
    PartiallyTranslated
    TranslationSkipped
    TranslationUnavailable
    Incomplete
    BadArguments
    IoError
    Unreadable
    Cancelled
    TimedOut
    NewerSchema
    Unsafe
    Failed
    ''' <summary>The run ended with exit 0 or 4, but the record it left cannot be parsed, is not the converter's or names
    ''' another source (OCR-INVOCATION 1.2 item C rule 3): reported apart from <see cref="Incomplete"/>, the run that
    ''' never wrote <c>complete</c>.</summary>
    RecordNotRecognized
End Enum

''' <summary>Why a record in the <see cref="DocHtmlResultState.Foreign"/> state is not the converter's finished record
''' (OCR-INVOCATION 1.2 item C rule 3: the reader says which it was). Names only - no path, no text of the record.</summary>
Public Enum DocHtmlRecordFault
    None
    ''' <summary>Empty, not JSON, not an object, or a <c>schemaVersion</c> that is not a whole number from 1.</summary>
    Unparseable
    ''' <summary>A record whose <c>tool</c> is not <c>doc-html-translate</c>.</summary>
    ForeignTool
    ''' <summary>The converter's record, but for another input than the one this job was given.</summary>
    OtherSource
    ''' <summary>Larger than <see cref="DocHtmlResultReader.MaxRecordBytes"/>: not a record of this schema.</summary>
    Oversized
    ''' <summary>The file system refused the read.</summary>
    Unreadable
End Enum

''' <summary>The verified reading of one job folder.</summary>
Public NotInheritable Class DocHtmlResult
    Public Property State As DocHtmlResultState = DocHtmlResultState.Missing
    ''' <summary>Which of the item C rule 3 cases a <see cref="DocHtmlResultState.Foreign"/> record was; <c>None</c> otherwise.</summary>
    Public Property Fault As DocHtmlRecordFault = DocHtmlRecordFault.None
    ''' <summary>The output directory (the single qualifying child of the job folder), or "".</summary>
    Public Property OutputDirectory As String = ""
    ''' <summary>The verified <c>index.html</c>, set only for <see cref="DocHtmlResultState.Completed"/>.</summary>
    Public Property EntryPath As String = ""
    ''' <summary>The verified page to show in the script-free viewer (<c>complete.entry</c>, the redirect stub's target,
    ''' or <see cref="EntryPath"/>), set only for <see cref="DocHtmlResultState.Completed"/>.</summary>
    Public Property PagePath As String = ""
    ''' <summary>The optional <c>complete.entry</c> relative path from the record, or "" when absent.</summary>
    Public Property CompleteEntry As String = ""
    ''' <summary>The <c>source</c> path recorded by the converter, or "" when absent.</summary>
    Public Property SourcePath As String = ""
    Public Property SchemaVersion As Integer = 1
    Public Property ToolVersion As String = ""
    ''' <summary><c>none</c>, <c>google</c> or <c>ollama</c>; "" when the record has no completion.</summary>
    Public Property Engine As String = ""
    ''' <summary><c>none</c>, <c>full</c> or <c>partial</c>; "" when the record has no completion.</summary>
    Public Property Translation As String = ""
    ''' <summary>Recognition was requested (<c>options.ocr</c>) or forced (<c>ocrForced</c>); never "text was found".</summary>
    Public Property RecognitionRequested As Boolean
    Public Property CompletedUtc As DateTimeOffset?
End Class

''' <summary>Specification 276 section 7.3 on OCR-INVOCATION 1.2 items C and D: finds the output directory in a
''' fresh per-job <c>-folder</c> by enumeration (never by recomputing the converter's naming), reads
''' <c>.doc-html-translate.json</c> tolerantly (unknown members ignored, absent schemaVersion = 1, a higher one = not
''' completed), and re-checks the entry as any file the viewer did not write: it exists, it lies inside the output
''' directory, no reparse point on the way, and the tree is bounded. The record is evidence, not proof.</summary>
Public NotInheritable Class DocHtmlResultReader
    Public Const RecordFileName As String = ".doc-html-translate.json"
    Public Const EntryFileName As String = "index.html"
    Public Const ToolName As String = "doc-html-translate"
    ''' <summary>The record schema this reader knows (OCR-INVOCATION 1.2 item C).</summary>
    Public Const KnownSchemaVersion As Integer = 1
    ''' <summary>A record is a few hundred bytes; anything above this is not the converter's.</summary>
    Public Const MaxRecordBytes As Integer = 64 * 1024
    ''' <summary>An item C redirect stub is a tiny file; anything larger is a real page, not a stub.</summary>
    Public Const MaxRedirectStubBytes As Integer = 4 * 1024
    ''' <summary>Upper bounds of the output tree walked before it is opened (section 6: bounded output).</summary>
    Public Const MaxTreeFiles As Integer = 200000
    Public Const MaxTreeBytes As Long = 8L * 1024 * 1024 * 1024

    Private Sub New()
    End Sub

    ''' <summary>Reads the folder of one job. Never throws: an unreadable folder is <see cref="DocHtmlResultState.Missing"/>.</summary>
    Public Shared Function Read(jobRoot As String, expectedSource As String) As DocHtmlResult
        Dim result As New DocHtmlResult()
        Try
            If String.IsNullOrEmpty(jobRoot) OrElse Not Directory.Exists(jobRoot) Then Return result
            ' Item C: in a fresh, empty -folder a run creates at most one direct child, so the first child that
            ' carries a record is the output; a child without one is not the converter's.
            Dim candidate As String = ""
            For Each child In Directory.GetDirectories(jobRoot)
                If IsReparsePoint(child) Then Continue For
                If File.Exists(Path.Combine(child, RecordFileName)) Then
                    candidate = child
                    Exit For
                End If
            Next
            If candidate.Length = 0 Then Return result
            Return ReadOutputDirectory(candidate, expectedSource)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is System.Security.SecurityException OrElse TypeOf ex Is ArgumentException OrElse
                                   TypeOf ex Is NotSupportedException
            Return result
        End Try
    End Function

    ''' <summary>Reads and verifies a converter output directory directly (for example one named by <c>output status</c>).
    ''' Never throws: an unreadable or non-conforming directory is reported via <see cref="DocHtmlResultState"/>.</summary>
    Public Shared Function ReadOutputDirectory(outputDir As String, expectedSource As String) As DocHtmlResult
        Return ReadOutputDirectoryCore(outputDir, expectedSource, requireSourceMatch:=True)
    End Function

    ''' <summary>Reads and verifies a standalone converter output directory without requiring a caller-known source path
    ''' (OCR-INVOCATION 1.3 Part 2 section 4: <c>page open --in &lt;folder&gt;</c>). Never throws and never writes to the folder.</summary>
    Public Shared Function ReadStandaloneOutputDirectory(outputDir As String) As DocHtmlResult
        Return ReadOutputDirectoryCore(outputDir, "", requireSourceMatch:=False)
    End Function

    Private Shared Function ReadOutputDirectoryCore(outputDir As String, expectedSource As String, requireSourceMatch As Boolean) As DocHtmlResult
        Dim result As New DocHtmlResult()
        Try
            If String.IsNullOrEmpty(outputDir) OrElse Not Directory.Exists(outputDir) Then Return result
            If IsReparsePoint(outputDir) Then
                result.State = DocHtmlResultState.Unsafe
                Return result
            End If
            Dim recordPath = Path.Combine(outputDir, RecordFileName)
            If Not File.Exists(recordPath) Then Return result
            result.OutputDirectory = outputDir

            If New FileInfo(recordPath).Length > MaxRecordBytes Then
                result.State = DocHtmlResultState.Foreign
                result.Fault = DocHtmlRecordFault.Oversized
                Return result
            End If
            ParseRecordCore(File.ReadAllText(recordPath), expectedSource, requireSourceMatch, result)
            If result.State <> DocHtmlResultState.Completed Then Return result

            Dim entry = Path.Combine(outputDir, EntryFileName)
            If Not IsSafeTree(outputDir) OrElse Not File.Exists(entry) OrElse Not IsInside(outputDir, entry) Then
                result.State = DocHtmlResultState.Unsafe
                Return result
            End If
            Dim fullEntry = Path.GetFullPath(entry)
            Dim page = ResolvePagePath(outputDir, fullEntry, result.CompleteEntry)
            If page.Length = 0 Then
                result.State = DocHtmlResultState.Unsafe
                Return result
            End If
            result.EntryPath = fullEntry
            result.PagePath = page
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is System.Security.SecurityException OrElse TypeOf ex Is ArgumentException OrElse
                                   TypeOf ex Is NotSupportedException
            If result.State = DocHtmlResultState.Completed Then
                result.State = DocHtmlResultState.Unsafe
            ElseIf result.OutputDirectory.Length = 0 Then
                result.State = DocHtmlResultState.Missing
            Else
                result.State = DocHtmlResultState.Foreign
                result.Fault = DocHtmlRecordFault.Unreadable
            End If
            result.EntryPath = ""
            result.PagePath = ""
        End Try
        Return result
    End Function

    ''' <summary>The pure half of <see cref="Read"/>: fills <paramref name="result"/> from the record's text.
    ''' <c>Completed</c> here means only "the record says finished"; the caller still checks the files.</summary>
    Public Shared Sub ParseRecord(json As String, expectedSource As String, result As DocHtmlResult)
        ParseRecordCore(json, expectedSource, requireSourceMatch:=True, result)
    End Sub

    ''' <summary>The pure half of <see cref="ReadStandaloneOutputDirectory"/>: validates the record without comparing
    ''' <c>source</c> against a caller-owned input path.</summary>
    Public Shared Sub ParseStandaloneRecord(json As String, result As DocHtmlResult)
        ParseRecordCore(json, "", requireSourceMatch:=False, result)
    End Sub

    Private Shared Sub ParseRecordCore(json As String, expectedSource As String, requireSourceMatch As Boolean, result As DocHtmlResult)
        result.State = DocHtmlResultState.Foreign
        result.Fault = DocHtmlRecordFault.Unparseable
        If String.IsNullOrWhiteSpace(json) Then Return
        Try
            Using doc = JsonDocument.Parse(json)
                Dim root = doc.RootElement
                If root.ValueKind <> JsonValueKind.Object Then Return
                Dim schema As Integer = 1
                Dim schemaElement As JsonElement
                If root.TryGetProperty("schemaVersion", schemaElement) Then
                    If schemaElement.ValueKind <> JsonValueKind.Number OrElse Not schemaElement.TryGetInt32(schema) OrElse schema < 1 Then Return
                End If
                result.SchemaVersion = schema
                If Not String.Equals(StringMember(root, "tool"), ToolName, StringComparison.Ordinal) Then
                    result.Fault = DocHtmlRecordFault.ForeignTool
                    Return
                End If
                If schema > KnownSchemaVersion Then
                    result.State = DocHtmlResultState.NewerSchema
                    result.Fault = DocHtmlRecordFault.None
                    Return
                End If
                Dim sourceElement As JsonElement
                Dim sourceValue As String = ""
                If root.TryGetProperty("source", sourceElement) Then
                    If sourceElement.ValueKind <> JsonValueKind.String Then Return
                    sourceValue = If(sourceElement.GetString(), "")
                End If
                result.SourcePath = sourceValue
                If requireSourceMatch Then
                    If Not SamePath(sourceValue, expectedSource) Then
                        result.Fault = DocHtmlRecordFault.OtherSource
                        Return
                    End If
                Else
                    If String.IsNullOrWhiteSpace(sourceValue) Then Return
                End If
                result.Fault = DocHtmlRecordFault.None

                Dim complete As JsonElement
                If Not root.TryGetProperty("complete", complete) OrElse complete.ValueKind <> JsonValueKind.Object Then
                    result.State = DocHtmlResultState.Incomplete
                    Return
                End If
                result.ToolVersion = StringMember(complete, "toolVersion")
                result.CompleteEntry = StringMember(complete, "entry")
                result.Translation = StringMember(complete, "translation")
                Dim options As JsonElement
                Dim ocr As Boolean
                If complete.TryGetProperty("options", options) AndAlso options.ValueKind = JsonValueKind.Object Then
                    result.Engine = StringMember(options, "engine")
                    ocr = BoolMember(options, "ocr")
                End If
                If result.Engine.Length = 0 Then result.Engine = "none"
                If result.Translation.Length = 0 Then result.Translation = "none"
                result.RecognitionRequested = ocr OrElse BoolMember(complete, "ocrForced")
                Dim completed As DateTimeOffset
                If DateTimeOffset.TryParse(StringMember(complete, "completed"), CultureInfo.InvariantCulture,
                                           DateTimeStyles.AssumeUniversal, completed) Then
                    result.CompletedUtc = completed.ToUniversalTime()
                End If
                result.State = DocHtmlResultState.Completed
            End Using
        Catch ex As JsonException
            result.State = DocHtmlResultState.Foreign
            result.Fault = DocHtmlRecordFault.Unparseable
        End Try
    End Sub

    ''' <summary>OCR-INVOCATION 1.2 item D: the outcome from the reading, the exit code and how the process ended.
    ''' A cancel or a timeout wins over whatever the folder holds, because the viewer ended the run itself.</summary>
    Public Shared Function Outcome(result As DocHtmlResult, exitCode As Integer, cancelled As Boolean, timedOut As Boolean) As DocHtmlJobOutcome
        If timedOut Then Return DocHtmlJobOutcome.TimedOut
        If cancelled Then Return DocHtmlJobOutcome.Cancelled
        If result Is Nothing Then Return DocHtmlJobOutcome.Failed
        Select Case result.State
            Case DocHtmlResultState.NewerSchema : Return DocHtmlJobOutcome.NewerSchema
            Case DocHtmlResultState.Unsafe : Return DocHtmlJobOutcome.Unsafe
            ' Item C rule 3: a record that cannot be parsed or is not the converter's is not an unfinished run. Only for the
            ' two exits that claim a finished run (0, 4); any other exit code still names how the process ended.
            Case DocHtmlResultState.Foreign
                If exitCode = 0 OrElse exitCode = 4 Then Return DocHtmlJobOutcome.RecordNotRecognized
            Case DocHtmlResultState.Completed
                If exitCode <> 0 AndAlso exitCode <> 4 Then Return DocHtmlJobOutcome.Failed
                Dim translating = Not String.Equals(result.Engine, "none", StringComparison.Ordinal)
                If Not translating Then Return DocHtmlJobOutcome.Converted
                Select Case result.Translation
                    Case "full" : Return If(exitCode = 0, DocHtmlJobOutcome.FullyTranslated, DocHtmlJobOutcome.PartiallyTranslated)
                    Case "partial" : Return DocHtmlJobOutcome.PartiallyTranslated
                    Case Else : Return If(exitCode = 4, DocHtmlJobOutcome.TranslationUnavailable, DocHtmlJobOutcome.TranslationSkipped)
                End Select
        End Select
        Select Case exitCode
            Case 1 : Return DocHtmlJobOutcome.BadArguments
            Case 2 : Return DocHtmlJobOutcome.IoError
            Case 3 : Return DocHtmlJobOutcome.Unreadable
            Case 130 : Return DocHtmlJobOutcome.Cancelled
            Case 0, 4 : Return DocHtmlJobOutcome.Incomplete
            Case Else : Return DocHtmlJobOutcome.Failed
        End Select
    End Function

    ''' <summary>The reading's own detail for the log line (OCR-INVOCATION 1.2 item C rule 3), so a support reader can tell a
    ''' damaged or foreign record from an unfinished run, and a newer schema from both. Constants and numbers only: never
    ''' the record's text, the source or any path (the privacy rule of the log).</summary>
    Public Shared Function LogDetail(result As DocHtmlResult) As String
        If result Is Nothing Then Return ""
        Select Case result.State
            Case DocHtmlResultState.NewerSchema
                Return String.Format(CultureInfo.InvariantCulture,
                                     "record-schema={0} reader-schema={1} contract=OCR-INVOCATION 1.2 (a later version of the contract is needed)",
                                     result.SchemaVersion, KnownSchemaVersion)
            Case DocHtmlResultState.Foreign
                Return "record-fault=" & result.Fault.ToString()
        End Select
        Return ""
    End Function

    ''' <summary>The outcomes that leave a page worth opening.</summary>
    Public Shared Function HasPage(outcome As DocHtmlJobOutcome) As Boolean
        Select Case outcome
            Case DocHtmlJobOutcome.Converted, DocHtmlJobOutcome.FullyTranslated, DocHtmlJobOutcome.PartiallyTranslated,
                 DocHtmlJobOutcome.TranslationSkipped, DocHtmlJobOutcome.TranslationUnavailable
                Return True
        End Select
        Return False
    End Function

    ''' <summary>Paths compared as Windows compares them: full form, case-insensitive, no trailing separator.</summary>
    Public Shared Function SamePath(a As String, b As String) As Boolean
        If String.IsNullOrWhiteSpace(a) OrElse String.IsNullOrWhiteSpace(b) Then Return False
        Try
            Dim fa = Path.GetFullPath(a).TrimEnd("\"c, "/"c)
            Dim fb = Path.GetFullPath(b).TrimEnd("\"c, "/"c)
            Return String.Equals(fa, fb, StringComparison.OrdinalIgnoreCase)
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException
            Return False
        End Try
    End Function

    ''' <summary>True when <paramref name="candidate"/> resolves strictly inside <paramref name="root"/>.</summary>
    Public Shared Function IsInside(root As String, candidate As String) As Boolean
        If String.IsNullOrWhiteSpace(root) OrElse String.IsNullOrWhiteSpace(candidate) Then Return False
        Try
            Dim fullRoot = Path.GetFullPath(root).TrimEnd("\"c, "/"c) & Path.DirectorySeparatorChar
            Dim full = Path.GetFullPath(candidate)
            Return full.Length > fullRoot.Length AndAlso full.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase)
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException
            Return False
        End Try
    End Function

    ''' <summary>The whole output tree: no reparse point at any level (a junction or symlink could point the entry or
    ''' a resource anywhere on the disk), and within the file and byte bounds.</summary>
    Private Shared Function IsSafeTree(root As String) As Boolean
        If IsReparsePoint(root) Then Return False
        Dim files As Integer
        Dim bytes As Long
        Dim pending As New Stack(Of String)()
        pending.Push(root)
        While pending.Count > 0
            Dim folder = pending.Pop()
            For Each entry In New DirectoryInfo(folder).EnumerateFileSystemInfos()
                If (entry.Attributes And FileAttributes.ReparsePoint) <> 0 Then Return False
                If TypeOf entry Is DirectoryInfo Then
                    pending.Push(entry.FullName)
                Else
                    files += 1
                    bytes += DirectCast(entry, FileInfo).Length
                    If files > MaxTreeFiles OrElse bytes > MaxTreeBytes Then Return False
                End If
            Next
        End While
        Return True
    End Function

    Private Shared Function ResolvePagePath(outputDir As String, entryPath As String, completeEntry As String) As String
        Dim target As String = ""
        If Not String.IsNullOrEmpty(completeEntry) Then
            target = completeEntry
        ElseIf Not TryReadRedirectStub(entryPath, target) Then
            Return entryPath
        End If
        Dim resolved = ResolveRelativeTarget(outputDir, target)
        If resolved.Length = 0 Then Return ""
        Dim nested As String = ""
        If TryReadRedirectStub(resolved, nested) Then Return ""
        Return resolved
    End Function

    ''' <summary>Reads a redirect stub of <c>OCR-INVOCATION</c> item C: a small file containing one
    ''' <c>location.replace(&lt;JSON string&gt;)</c>. Returns <c>False</c> for any normal page.</summary>
    Public Shared Function TryParseRedirectStub(text As String, ByRef target As String) As Boolean
        target = ""
        If String.IsNullOrEmpty(text) Then Return False
        Const Marker As String = "location.replace("
        Dim first = text.IndexOf(Marker, StringComparison.Ordinal)
        If first < 0 Then Return False
        If text.IndexOf(Marker, first + Marker.Length, StringComparison.Ordinal) >= 0 Then Return False
        Dim i = first + Marker.Length
        While i < text.Length AndAlso Char.IsWhiteSpace(text(i))
            i += 1
        End While
        If i >= text.Length OrElse text(i) <> """"c Then Return False
        Dim startQuote = i
        i += 1
        Dim escaped = False
        While i < text.Length
            Dim ch = text(i)
            If escaped Then
                escaped = False
            ElseIf ch = "\"c Then
                escaped = True
            ElseIf ch = """"c Then
                Exit While
            End If
            i += 1
        End While
        If i >= text.Length OrElse text(i) <> """"c Then Return False
        Dim literal = text.Substring(startQuote, i - startQuote + 1)
        i += 1
        While i < text.Length AndAlso Char.IsWhiteSpace(text(i))
            i += 1
        End While
        If i >= text.Length OrElse text(i) <> ")"c Then Return False
        Try
            Using doc = JsonDocument.Parse(literal)
                If doc.RootElement.ValueKind <> JsonValueKind.String Then Return False
                target = If(doc.RootElement.GetString(), "")
                Return True
            End Using
        Catch ex As JsonException
            Return False
        End Try
    End Function

    Private Shared Function TryReadRedirectStub(filePath As String, ByRef target As String) As Boolean
        target = ""
        Dim info As New FileInfo(filePath)
        If Not info.Exists OrElse info.Length > MaxRedirectStubBytes Then Return False
        Return TryParseRedirectStub(File.ReadAllText(filePath), target)
    End Function

    ''' <summary>Resolves a relative target (from <c>complete.entry</c> or a redirect stub) inside
    ''' <paramref name="root"/>, unescaping percent-encoded characters and refusing schemes, absolute paths,
    ''' parent-directory escapes, missing files and reparse points.</summary>
    Public Shared Function ResolveRelativeTarget(root As String, rawTarget As String) As String
        If String.IsNullOrWhiteSpace(root) OrElse String.IsNullOrWhiteSpace(rawTarget) Then Return ""
        Dim pathPart = rawTarget
        Dim cut = pathPart.IndexOfAny(New Char() {"#"c, "?"c})
        If cut >= 0 Then pathPart = pathPart.Substring(0, cut)
        If String.IsNullOrWhiteSpace(pathPart) Then Return ""
        If pathPart.StartsWith("/", StringComparison.Ordinal) OrElse pathPart.StartsWith("\", StringComparison.Ordinal) Then Return ""
        If pathPart.Contains(":"c) Then Return ""
        Dim unescaped As String
        Try
            unescaped = Uri.UnescapeDataString(pathPart)
        Catch ex As UriFormatException
            Return ""
        End Try
        If String.IsNullOrWhiteSpace(unescaped) OrElse unescaped.IndexOf(ChrW(0)) >= 0 Then Return ""
        If unescaped.StartsWith("/", StringComparison.Ordinal) OrElse unescaped.StartsWith("\", StringComparison.Ordinal) Then Return ""
        If unescaped.Contains(":"c) OrElse Path.IsPathRooted(unescaped) Then Return ""
        For Each seg In unescaped.Split(New Char() {"/"c, "\"c}, StringSplitOptions.None)
            If seg = ".." Then Return ""
        Next
        Try
            Dim combined = Path.Combine(root, unescaped.Replace("/"c, Path.DirectorySeparatorChar))
            Dim full = Path.GetFullPath(combined)
            If Not IsInside(root, full) Then Return ""
            If Not File.Exists(full) Then Return ""
            If IsReparsePoint(full) Then Return ""
            Return full
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse
                                   TypeOf ex Is PathTooLongException OrElse TypeOf ex Is IOException OrElse
                                   TypeOf ex Is UnauthorizedAccessException
            Return ""
        End Try
    End Function

    Private Shared Function IsReparsePoint(path As String) As Boolean
        Return (File.GetAttributes(path) And FileAttributes.ReparsePoint) <> 0
    End Function

    Private Shared Function StringMember(element As JsonElement, name As String) As String
        Dim value As JsonElement
        If element.TryGetProperty(name, value) AndAlso value.ValueKind = JsonValueKind.String Then Return If(value.GetString(), "")
        Return ""
    End Function

    Private Shared Function BoolMember(element As JsonElement, name As String) As Boolean
        Dim value As JsonElement
        Return element.TryGetProperty(name, value) AndAlso value.ValueKind = JsonValueKind.True
    End Function
End Class
#End If
