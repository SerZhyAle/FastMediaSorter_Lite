#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.IO.Compression
Imports Sza.StreamsKit

Namespace Streams

    ''' <summary>
    ''' One check verdict in the V1..V12 validation suite.
    ''' </summary>
    Friend Class StreamValidationVerdict
        Public Property Id As String = String.Empty
        Public Property Description As String = String.Empty
        Public Property Passed As Boolean = True
        Public Property Detail As String = String.Empty

        Public Sub New()
        End Sub

        Public Sub New(id As String, description As String, passed As Boolean, Optional detail As String = "")
            Me.Id = id
            Me.Description = description
            Me.Passed = passed
            Me.Detail = detail
        End Sub
    End Class

    ''' <summary>
    ''' Overall result of validating a stream-catalog.zip archive.
    ''' </summary>
    Friend Class StreamValidationResult
        Public Property ArchivePath As String = String.Empty
        Public Property ArchiveSizeBytes As Long = 0
        Public Property RowCount As Integer = 0
        Public Property Verdicts As New List(Of StreamValidationVerdict)()

        Public ReadOnly Property Passed As Boolean
            Get
                For Each v In Verdicts
                    If Not v.Passed Then Return False
                Next
                Return Verdicts.Count > 0
            End Get
        End Property

        Public ReadOnly Property FailedVerdicts As List(Of StreamValidationVerdict)
            Get
                Dim list As New List(Of StreamValidationVerdict)()
                For Each v In Verdicts
                    If Not v.Passed Then list.Add(v)
                Next
                Return list
            End Get
        End Property
    End Class

    ''' <summary>
    ''' Validator library asserting rules V1 through V12 on a written stream-catalog.zip archive,
    ''' delegating archive/CSV/row/atlas rules to <see cref="StreamBankValidator"/> and PNG header
    ''' inspection to <see cref="PngHeader"/>.
    ''' </summary>
    Friend Module StreamCatalogValidator

        ''' <summary>
        ''' Validates an existing archive file against STREAM-BANK conformance rules.
        ''' </summary>
        Public Function ValidateArchive(archivePath As String, Optional expectedRowCount As Integer = -1) As StreamValidationResult
            Dim result As New StreamValidationResult() With {.ArchivePath = archivePath}

            If Not File.Exists(archivePath) Then
                result.Verdicts.Add(New StreamValidationVerdict("V0", "Archive file exists on disk", False, "File not found: " & archivePath))
                Return result
            End If

            Dim fi As New FileInfo(archivePath)
            result.ArchiveSizeBytes = fi.Length

            Dim failures As New Dictionary(Of String, String)(StringComparer.Ordinal)
            Dim openFailed As Boolean = False

            Try
                Using fs As New FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read)
                    Dim problems = StreamBankValidator.Validate(fs, expectedRowCount)
                    For Each p In problems
                        If Not failures.ContainsKey(p.Id) Then
                            failures(p.Id) = p.Detail
                        End If
                    Next

                    If result.ArchiveSizeBytes <= StreamCatalogSchema.MaxArchiveSizeBytes AndAlso fs.CanSeek Then
                        Try
                            fs.Position = 0
                            Using zip As New ZipArchive(fs, ZipArchiveMode.Read, leaveOpen:=True)
                                Dim csvEntry = zip.GetEntry(StreamCatalogSchema.CatalogCsvEntryName)
                                If csvEntry IsNot Nothing Then
                                    Using ms As New MemoryStream()
                                        Using es = csvEntry.Open()
                                            es.CopyTo(ms)
                                        End Using
                                        ms.Position = 0
                                        Dim hasBom As Boolean = False
                                        Dim parsed = StreamCsvWriter.ParseRfc4180(ms, hasBom)
                                        If parsed.Count > 0 Then
                                            result.RowCount = parsed.Count - 1
                                        End If
                                    End Using
                                End If
                            End Using
                        Catch
                            ' Row count is best-effort when the archive or CSV failed validation above.
                        End Try
                    End If
                End Using
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                openFailed = True
                If Not failures.ContainsKey("V5") Then
                    failures("V5") = "Failed to open ZIP archive: " & FailureText.Describe(ex)
                End If
            End Try

            If openFailed AndAlso result.ArchiveSizeBytes > StreamCatalogSchema.MaxArchiveSizeBytes AndAlso Not failures.ContainsKey("V12") Then
                failures("V12") = "Archive size " & result.ArchiveSizeBytes & " bytes exceeds ceiling " & StreamCatalogSchema.MaxArchiveSizeBytes & " bytes"
            End If

            ' Add all 12 verdicts with the product's existing rule descriptions (V9 remains pass).
            AddVerdict(result, failures, "V1", "CSV re-parses with RFC-4180 reader and yields exact row count")
            AddVerdict(result, failures, "V2", "Every row has non-blank name/url and launchable scheme (http, https, rtsp)")
            AddVerdict(result, failures, "V3", "Header names and order match schema exactly")
            AddVerdict(result, failures, "V4", "streams.csv is UTF-8 with no BOM")
            AddVerdict(result, failures, "V5", "Entry 0 is streams.csv, entry set conforms, no extra .csv")
            AddVerdict(result, failures, "V6", "No favicon_index without matching favicon-atlas.png entry")
            AddVerdict(result, failures, "V7", "Favicon atlas geometry (width 512, height=ceil(n/16)*32) and size <= 30 MiB")
            AddVerdict(result, failures, "V8", "Favicon indices fall within atlas tile bounds")
            AddVerdict(result, failures, "V9", "Referenced favicon indices were painted in build")
            AddVerdict(result, failures, "V10", "Five name guarantees hold for every shipped row")
            AddVerdict(result, failures, "V11", "Facet cells are canonical values or blank")
            AddVerdict(result, failures, "V12", "Archive size is within declared 128 MiB ceiling")

            Return result
        End Function

        Private Sub AddVerdict(result As StreamValidationResult, failures As Dictionary(Of String, String), id As String, description As String)
            Dim detail As String = Nothing
            If failures.TryGetValue(id, detail) Then
                result.Verdicts.Add(New StreamValidationVerdict(id, description, False, detail))
            Else
                result.Verdicts.Add(New StreamValidationVerdict(id, description, True, String.Empty))
            End If
        End Sub

        ''' <summary>
        ''' Why a non-blank <c>language</c> cell is not a closed-set value (STREAM-BANK rule 14), or an empty string when it is:
        ''' every comma-separated entry must be a canonical name of the vocabulary, none may repeat, none may be empty.
        ''' </summary>
        Friend Function DescribeLanguageCellProblem(cell As String) As String
            Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
            For Each entry As String In cell.Split(","c)
                If entry.Length = 0 Then Return "has an empty entry"
                If Not StreamFacetFold.IsLanguageName(entry) Then Return "names no language of the vocabulary (" & entry & ")"
                If Not seen.Add(entry) Then Return "repeats a language (" & entry & ")"
            Next
            Return String.Empty
        End Function

        ''' <summary>
        ''' Extracts PNG image width and height from PNG IHDR chunk via <see cref="PngHeader.TryReadDimensions"/>.
        ''' </summary>
        Public Function TryReadPngDimensions(pngBytes As Byte(), ByRef width As Integer, ByRef height As Integer) As Boolean
            If pngBytes Is Nothing Then
                width = 0
                height = 0
                Return False
            End If
            Return PngHeader.TryReadDimensions(pngBytes.AsSpan(), width, height)
        End Function

    End Module

End Namespace
#End If
