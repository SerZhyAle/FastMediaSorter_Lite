#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports Sza.StreamsKit

Namespace Streams

    ''' <summary>
    ''' Result of reading and parsing one or more M3U/M3U8 playlist files.
    ''' </summary>
    Friend Class PlaylistParseResult
        Public Property Rows As New List(Of StreamCatalogRow)()
        Public Property Refusals As New List(Of StreamRefusal)()
        Public Property Skipped As New List(Of StreamRefusal)()
        Public Property Folds As New List(Of StreamRefusal)()
        Public Property TotalEntriesFound As Integer = 0
        Public Property IgnoredHeaderValueCount As Integer = 0
    End Class

    ''' <summary>
    ''' Robust M3U and M3U8 playlist reader conforming to STREAM-BANK producer rules (spec 022).
    ''' Line parsing, HLS manifest detection, refusal classification, name repair, facet folding, and
    ''' in-file duplicate detection delegate to <see cref="StreamBankPlaylistReader"/>; bounded file
    ''' reading, non-carrier JSON refusal, declared-kind heuristics, and report wording stay local.
    ''' </summary>
    Friend Module M3uPlaylistReader

        ''' <summary>
        ''' `USER-PLAYLIST` section 8 item 1: a reader bounds its input. 32 MiB (33 554 432 bytes) for a
        ''' local file; a larger one is refused whole and nothing is imported.
        ''' </summary>
        Friend Const MaxPlaylistBytes As Long = 33554432L

        ''' <summary>Leads the reason of a refusal of a whole file that is an HLS media manifest (`USER-PLAYLIST` rule 3).</summary>
        Friend Const HlsManifestStatus As String = "HlsManifest"

        ''' <summary>Leads the reason of a refusal of a whole file over <see cref="MaxPlaylistBytes"/> (`USER-PLAYLIST` section 8 item 1).</summary>
        Friend Const TooLargeStatus As String = "TooLarge"

        ''' <summary>Leads the reason of a refusal of a whole file that is the structured JSON carrier (`USER-PLAYLIST` section 6 A and section 10 item 2).</summary>
        Friend Const JsonCarrierStatus As String = "JsonCarrierUnread"

        Private Const HlsTagPrefix As String = "#EXT-X-"

        ''' <summary>
        ''' Reads a single playlist file or all playlist files in a folder recursively.
        ''' </summary>
        Public Function ReadPath(inputPath As String) As PlaylistParseResult
            Dim result As New PlaylistParseResult()
            If String.IsNullOrWhiteSpace(inputPath) Then Return result

            If File.Exists(inputPath) Then
                ReadSingleFile(inputPath, result)
            ElseIf Directory.Exists(inputPath) Then
                Dim files = Directory.GetFiles(inputPath, "*.*", SearchOption.AllDirectories)
                Array.Sort(files, StringComparer.OrdinalIgnoreCase)
                For Each f In files
                    Dim ext = Path.GetExtension(f).ToLowerInvariant()
                    If ext = ".m3u" OrElse ext = ".m3u8" Then
                        ReadSingleFile(f, result)
                    End If
                Next
            End If

            Return result
        End Function

        ''' <summary>
        ''' Reads and parses a single playlist file into the cumulative result.
        ''' </summary>
        Public Sub ReadSingleFile(filePath As String, result As PlaylistParseResult)
            If Not File.Exists(filePath) Then Return

            Dim fileName As String = Path.GetFileName(filePath)

            ' `USER-PLAYLIST` section 6 A: this consumer does not read the JSON carrier, so a `.sza-playlist.json`
            ' (or any `.json`) named explicitly is refused whole with ONE reason that names the format - never
            ' parsed as M3U text, which would give zero rows and a refusal per line.
            If String.Equals(Path.GetExtension(fileName), ".json", StringComparison.OrdinalIgnoreCase) Then
                result.Refusals.Add(New StreamRefusal(fileName, 0, "", filePath,
                    JsonCarrierStatus & ": this is a structured JSON playlist (.sza-playlist.json), which is not read here; " &
                    "export the playlist as Extended M3U8 (.m3u8) instead; nothing was imported", True))
                Return
            End If

            Dim text As String = Nothing
            Try
                text = ReadBoundedText(filePath)
            Catch ex As Exception
                result.Refusals.Add(New StreamRefusal(fileName, 0, "", filePath, "Failed to read file: " & FailureText.Describe(ex), True))
                Return
            End Try

            If text Is Nothing Then
                result.Refusals.Add(New StreamRefusal(fileName, 0, "", filePath,
                    TooLargeStatus & ": the file is larger than " & MaxPlaylistBytes.ToString(Globalization.CultureInfo.InvariantCulture) &
                    " bytes (32 MiB); nothing was imported", True))
                Return
            End If

            Dim parsed = StreamBankPlaylistReader.Read(text, fileName)

            If parsed.Status = M3uImportStatus.JsonCarrierUnread Then
                result.Refusals.Add(New StreamRefusal(fileName, 0, "", filePath,
                    JsonCarrierStatus & ": this is a structured JSON playlist (.sza-playlist.json), which is not read here; " &
                    "export the playlist as Extended M3U8 (.m3u8) instead; nothing was imported", True))
                Return
            End If

            If parsed.Status = M3uImportStatus.HlsManifest Then
                result.Refusals.Add(New StreamRefusal(fileName, parsed.HlsManifestLine, "", "",
                    HlsManifestStatus & ": line " & parsed.HlsManifestLine.ToString(Globalization.CultureInfo.InvariantCulture) &
                    " begins with " & HlsTagPrefix & ", so this is an HLS media manifest and not a playlist; 0 entries were imported", True))
                Return
            End If

            result.TotalEntriesFound += parsed.AddressCount
            result.IgnoredHeaderValueCount += parsed.IgnoredHeaderCount

            For Each r In parsed.Refused
                Dim rawName As String = If(r.Reason = StreamBankLineRefusal.DamagedName, r.Title, String.Empty)
                result.Refusals.Add(New StreamRefusal(fileName, r.Line, rawName, r.Address, FormatRefusalReason(r), True))
            Next

            For Each s In parsed.Skipped
                result.Skipped.Add(New StreamRefusal(fileName, s.Line, s.Name, s.Address,
                                                     "Skipped duplicate stream URL", False,
                                                     StreamIdentity.CanonicalizeUrl(s.First.Entry.Url)))
            Next

            For Each row In parsed.Rows
                Dim declaredKind As String = Nothing
                Dim unrecognizedDeclaredKind As String = Nothing
                Dim finalMediaKind As String = ClassifyMediaKind(row.Attributes, row.Entry.MediaKind, declaredKind, unrecognizedDeclaredKind)
                Dim rawUrl As String = row.Entry.Url

                result.Rows.Add(New StreamCatalogRow() With {
                    .Name = row.Entry.Title,
                    .Url = StreamIdentity.CanonicalizeUrl(rawUrl),
                    .MediaKind = finalMediaKind,
                    .Https = If(rawUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase), "true", String.Empty),
                    .Country = If(row.Entry.Country, String.Empty),
                    .Language = If(row.Entry.Language, String.Empty),
                    .SourceFile = fileName,
                    .SourceLine = row.Line,
                    .ExactUrlKey = StreamIdentity.GetExactUrlKey(rawUrl),
                    .NormalizedIdentity = StreamIdentity.GetIdentityKey(rawUrl),
                    .DeclaredKind = If(declaredKind, String.Empty),
                    .UnrecognizedDeclaredKind = If(unrecognizedDeclaredKind, String.Empty)
                })
            Next
        End Sub

        ''' <summary>
        ''' Reads the file as lenient UTF-8 text, holding no more than the length it was found to have in memory.
        ''' Returns Nothing - without reading a byte - when that length is over <see cref="MaxPlaylistBytes"/>.
        ''' The buffer is sized from the length that was checked, so a file that grows during the read cannot
        ''' push the read past the ceiling.
        ''' </summary>
        Private Function ReadBoundedText(filePath As String) As String
            Using stream As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                Dim length As Long = stream.Length
                If length > MaxPlaylistBytes Then Return Nothing
                If length = 0 Then Return String.Empty

                Dim buffer(CInt(length) - 1) As Byte
                Dim filled As Integer = 0
                While filled < buffer.Length
                    Dim n As Integer = stream.Read(buffer, filled, buffer.Length - filled)
                    If n <= 0 Then Exit While
                    filled += n
                End While

                Using reader As New StreamReader(New MemoryStream(buffer, 0, filled), Encoding.UTF8, True)
                    Return reader.ReadToEnd()
                End Using
            End Using
        End Function

        Private Function FormatRefusalReason(r As StreamBankRefusedLine) As String
            Select Case r.Reason
                Case StreamBankLineRefusal.InvalidAddress
                    Return "Invalid absolute URL format: " & r.Address
                Case StreamBankLineRefusal.UnsupportedScheme
                    Dim sep As Integer = r.Address.IndexOf(":"c)
                    Dim schemeText As String = If(sep > 0, r.Address.Substring(0, sep), r.Address)
                    Return "Non-launchable scheme '" & schemeText & "' (allowed: http, https, rtsp)"
                Case StreamBankLineRefusal.MissingHost
                    Return "URL has no host: " & r.Address
                Case StreamBankLineRefusal.Credentials
                    Return "URL contains credentials (user:pass@)"
                Case StreamBankLineRefusal.PrivateBroadcast
                    Return "URL contains private broadcast token (/b/...)"
                Case StreamBankLineRefusal.NestedPlaylist
                    Dim uriObj As Uri = Nothing
                    Dim ext As String = If(Uri.TryCreate(r.Address, UriKind.Absolute, uriObj),
                                           Path.GetExtension(uriObj.AbsolutePath).ToLowerInvariant(),
                                           Path.GetExtension(r.Address).ToLowerInvariant())
                    Return "Nested playlist reference is not admitted into catalog (" & ext & ")"
                Case StreamBankLineRefusal.DamagedName
                    Return "Name contains replacement character (U+FFFD)"
                Case Else
                    Return r.Reason.ToString()
            End Select
        End Function

        Private Function MapMediaKind(kind As Sza.StreamsKit.MediaKind) As String
            Select Case kind
                Case Sza.StreamsKit.MediaKind.Rtsp : Return StreamCatalogSchema.MediaKindRtsp
                Case Sza.StreamsKit.MediaKind.Video : Return StreamCatalogSchema.MediaKindVideo
                Case Else : Return StreamCatalogSchema.MediaKindAudio
            End Select
        End Function

        Private Function ClassifyMediaKind(attributes As IReadOnlyDictionary(Of String, String), fallbackKind As Sza.StreamsKit.MediaKind, ByRef declaredKind As String, ByRef unrecognizedDeclaredKind As String) As String
            declaredKind = Nothing
            unrecognizedDeclaredKind = Nothing

            ' Check declared attributes
            Dim typeAttr As String = Nothing
            If attributes.TryGetValue("type", typeAttr) OrElse
               attributes.TryGetValue("tvg-type", typeAttr) OrElse
               attributes.TryGetValue("group-title", typeAttr) Then
                If Not String.IsNullOrWhiteSpace(typeAttr) Then
                    Dim lowerType = typeAttr.Trim().ToLowerInvariant()
                    Dim words As List(Of String) = LetterWords(lowerType)
                    If lowerType = "audio" OrElse words.Exists(AddressOf IsRadioWord) Then
                        declaredKind = StreamCatalogSchema.MediaKindAudio
                        Return StreamCatalogSchema.MediaKindAudio
                    ElseIf lowerType = "video" OrElse words.Exists(AddressOf IsTvWord) Then
                        declaredKind = StreamCatalogSchema.MediaKindVideo
                        Return StreamCatalogSchema.MediaKindVideo
                    ElseIf lowerType = "rtsp" Then
                        declaredKind = StreamCatalogSchema.MediaKindRtsp
                        Return StreamCatalogSchema.MediaKindRtsp
                    Else
                        unrecognizedDeclaredKind = typeAttr
                    End If
                End If
            End If

            Dim radioAttr As String = Nothing
            If attributes.TryGetValue("radio", radioAttr) AndAlso Not String.IsNullOrWhiteSpace(radioAttr) Then
                If radioAttr.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) Then
                    declaredKind = StreamCatalogSchema.MediaKindAudio
                    Return StreamCatalogSchema.MediaKindAudio
                End If
            End If

            Return MapMediaKind(fallbackKind)
        End Function

        ''' <summary>The maximal runs of letters in <paramref name="text"/> (digits and punctuation separate words).</summary>
        Private Function LetterWords(text As String) As List(Of String)
            Dim words As New List(Of String)()
            Dim start As Integer = -1
            For i As Integer = 0 To text.Length
                Dim isLetter As Boolean = i < text.Length AndAlso Char.IsLetter(text(i))
                If isLetter Then
                    If start < 0 Then start = i
                ElseIf start >= 0 Then
                    words.Add(text.Substring(start, i - start))
                    start = -1
                End If
            Next
            Return words
        End Function

        ' A group title is read by WORDS, not by substring: "Latvia" contains "tv" and is not television. A word
        ' ending in "tv" (IPTV, HDTV, WebTV) or "radio" (Webradio) still counts, because those are how the
        ' groups of real playlists are written; "Radiohead" is a name and stays undeclared.
        Private Function IsTvWord(word As String) As Boolean
            Return word = "tv" OrElse word = "tvs" OrElse (word.Length > 2 AndAlso word.EndsWith("tv", StringComparison.Ordinal))
        End Function

        Private Function IsRadioWord(word As String) As Boolean
            Return word = "radio" OrElse word = "radios" OrElse (word.Length > 5 AndAlso word.EndsWith("radio", StringComparison.Ordinal))
        End Function

    End Module

End Namespace
#End If
