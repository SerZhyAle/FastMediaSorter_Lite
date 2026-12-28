Option Strict On

Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions
Imports System.Windows.Forms
Imports FastMediaSorterCompanion
Imports Sza.ClipboardGuard
Imports Xunit

''' <summary>
''' CLIPBOARD-GUARD rule 6 (ticket 041): a credential reaches the clipboard only with the four
''' <see cref="TransientMarks.Secret"/> privacy formats, and only through <see cref="SecureClipboard"/>.
''' The clipboard itself is process-global and STA-bound, so what is testable is the DataObject that
''' gets written and the source that writes it; "the password is not in Win+V" stays a manual check on Windows 11.
''' </summary>
Public Class SecureClipboardTests

    <Fact>
    Public Sub SecretText_CarriesUnicodeTextAndAllFourPrivacyFormats()
        Dim data As DataObject = SecureClipboard.BuildSecretText("p@ss word")

        Assert.Equal("p@ss word", data.GetText(TextDataFormat.UnicodeText))
        Assert.Equal(4, SecureClipboard.PrivacyFormats.Length)
        For Each format As String In SecureClipboard.PrivacyFormats
            Assert.True(data.GetDataPresent(format, False), "missing privacy format " & format)
        Next
    End Sub

    <Fact>
    Public Sub PrivacyFormats_AreTheNamesWindowsDefines()
        ' Spelled out so a typo in the constants cannot pass by agreeing with itself.
        Assert.Equal("ExcludeClipboardContentFromMonitorProcessing", SecureClipboard.ExcludeFromMonitorFormat)
        Assert.Equal("Clipboard Viewer Ignore", SecureClipboard.ViewerIgnoreFormat)
        Assert.Equal("CanIncludeInClipboardHistory", SecureClipboard.HistoryFormat)
        Assert.Equal("CanUploadToCloudClipboard", SecureClipboard.CloudFormat)
        Assert.Equal(New String() {
            "ExcludeClipboardContentFromMonitorProcessing",
            "Clipboard Viewer Ignore",
            "CanIncludeInClipboardHistory",
            "CanUploadToCloudClipboard"
        }, SecureClipboard.PrivacyFormats)
        Dim ids As ClipboardFormatIds = ClipboardFormatIds.Win32
        Dim markers As IReadOnlyList(Of KeyValuePair(Of UInteger, Byte())) =
            ClipboardPrivacy.BuildMarkers(TransientMarks.Secret, ids)
        Assert.Equal(New UInteger() {ids.ExcludeFromMonitor, ids.ViewerIgnore, ids.CanIncludeInHistory, ids.CanUploadToCloud},
                     markers.Select(Function(m) m.Key).ToArray())
        For Each marker As KeyValuePair(Of UInteger, Byte()) In markers
            Assert.Equal(Win32Clipboard.DwordBytes(0UI), marker.Value)
        Next
    End Sub

    <Fact>
    Public Sub PrivacyFlags_AreDwordZero()
        Dim data As DataObject = SecureClipboard.BuildSecretText("x")
        For Each format As String In SecureClipboard.PrivacyFormats
#Disable Warning WFDEV005 ' the raw stream is exactly what is under test; the typed reader would hide it
            Dim stream As MemoryStream = Assert.IsType(Of MemoryStream)(data.GetData(format, False))
#Enable Warning WFDEV005
            Assert.Equal(Win32Clipboard.DwordBytes(0UI), stream.ToArray())
        Next
    End Sub

    <Fact>
    Public Sub SetSecret_RefusesEmptyText()
        Assert.False(SecureClipboard.SetSecret(""))
        Assert.False(SecureClipboard.SetSecret(Nothing))
    End Sub

    ''' <summary>The one that keeps the rule true after this ticket: any new credential copy in the Share
    ''' Manager that reaches for <c>Clipboard.Set*</c> directly is a copy without the privacy flags.
    ''' The one exemption is named in the loop, with its reason.</summary>
    <Fact>
    Public Sub ShareManager_NeverWritesTheClipboardOutsideTheHelper()
        Dim root As String = FindRepoRoot()
        Assert.False(root Is Nothing, "repository root not found above " & AppContext.BaseDirectory)
        Dim dir As String = Path.Combine(root, "src", "FastMediaSorterCompanion")
        Dim pattern As New Regex("\bClipboard\s*\.\s*Set\w*\s*\(", RegexOptions.CultureInvariant)

        Dim offenders As New List(Of String)()
        For Each file As String In Directory.GetFiles(dir, "*.vb", SearchOption.AllDirectories)
            If file.Contains(Path.DirectorySeparatorChar & "obj" & Path.DirectorySeparatorChar) Then Continue For
            If Path.GetFileName(file) = "SecureClipboard.vb" Then Continue For
            ' The log archive is a redacted file drop (spec 039), not a credential.
            If Path.GetFileName(file) = "SendLogsFlow.vb" OrElse Path.GetFileName(file) = "SendLogsCommand.vb" Then Continue For
            Dim lineNo As Integer = 0
            For Each line As String In System.IO.File.ReadAllLines(file)
                lineNo += 1
                Dim code As String = line.TrimStart()
                If code.StartsWith("'", StringComparison.Ordinal) Then Continue For
                If pattern.IsMatch(line) Then offenders.Add(Path.GetFileName(file) & ":" & lineNo)
            Next
        Next

        Assert.True(offenders.Count = 0, "Clipboard.Set* outside SecureClipboard: " & String.Join(", ", offenders))
    End Sub

    ''' <summary>The Share Manager has a second, deliberate writer: <c>ClipboardWin32.PlaceNow</c> puts a value the person asked to
    ''' receive (CLIPBOARD-GUARD 0.12 item Q: no privacy marker, the value is supposed to stay). The scan above cannot see it, because
    ''' it goes through <c>Sza.ClipboardGuard.ClipboardExchangeWriter</c> rather than the managed Clipboard class; this one holds that
    ''' zero raw <c>SetClipboardData</c> declarations or calls remain in the Share Manager and that the only
    ''' <c>ClipboardExchangeWriter.Write*</c> calls are the three <c>WriteReceived*</c> entries inside <c>ClipboardWin32.PlaceNow</c>.</summary>
    <Fact>
    Public Sub ShareManager_HasOneWin32ClipboardWriter_AndItIsPlaceNow()
        Dim root As String = FindRepoRoot()
        Assert.False(root Is Nothing, "repository root not found above " & AppContext.BaseDirectory)
        Dim dir As String = Path.Combine(root, "src", "FastMediaSorterCompanion")
        Dim rawPattern As New Regex("\bSetClipboardData\s*\(", RegexOptions.CultureInvariant)
        Dim writerPattern As New Regex("\bClipboardExchangeWriter\s*\.\s*Write\w*\s*\(", RegexOptions.CultureInvariant)

        Dim rawOffenders As New List(Of String)()
        Dim writerOffenders As New List(Of String)()
        Dim receivedInPlaceNow As New List(Of String)()
        For Each file As String In Directory.GetFiles(dir, "*.vb", SearchOption.AllDirectories)
            If file.Contains(Path.DirectorySeparatorChar & "obj" & Path.DirectorySeparatorChar) Then Continue For
            Dim inPlaceNow As Boolean = False
            Dim lineNo As Integer = 0
            For Each line As String In System.IO.File.ReadAllLines(file)
                lineNo += 1
                Dim code As String = line.TrimStart()
                If code.StartsWith("'", StringComparison.Ordinal) Then Continue For
                If code.Contains("Function PlaceNow(") Then inPlaceNow = True
                If code.StartsWith("End Function", StringComparison.Ordinal) Then inPlaceNow = False
                If rawPattern.IsMatch(line) Then rawOffenders.Add(Path.GetFileName(file) & ":" & lineNo)
                For Each match As Match In writerPattern.Matches(line)
                    If Path.GetFileName(file) = "ClipboardWin32.vb" AndAlso inPlaceNow Then
                        receivedInPlaceNow.Add(Regex.Replace(match.Value.TrimEnd("("c), "\s+", ""))
                    Else
                        writerOffenders.Add(Path.GetFileName(file) & ":" & lineNo)
                    End If
                Next
            Next
        Next

        Assert.True(rawOffenders.Count = 0, "Raw SetClipboardData in Share Manager: " & String.Join(", ", rawOffenders))
        Assert.True(writerOffenders.Count = 0, "ClipboardExchangeWriter.Write* outside ClipboardWin32.PlaceNow: " & String.Join(", ", writerOffenders))
        Assert.Equal(New String() {
            "ClipboardExchangeWriter.WriteReceivedText",
            "ClipboardExchangeWriter.WriteReceivedImage",
            "ClipboardExchangeWriter.WriteReceivedFile"
        }, receivedInPlaceNow.ToArray())
    End Sub

    ''' <summary>CLIPBOARD-GUARD item M: a send the person started sends what the clipboard holds, whatever markers it carries - no
    ''' preview, no filter. The reading path (the Win32 reader, the exchange and its coordinator) therefore never names a privacy
    ''' format; a marker check added there would silently hold back the password the person just chose to send.</summary>
    <Fact>
    Public Sub A_send_never_looks_at_the_privacy_markers_of_the_clipboard()
        Dim root As String = FindRepoRoot()
        Assert.False(root Is Nothing, "repository root not found above " & AppContext.BaseDirectory)
        Dim pattern As New Regex("ExcludeClipboardContentFromMonitorProcessing|CanIncludeInClipboardHistory|CanUploadToCloudClipboard|PrivacyFormats|SecureClipboard", RegexOptions.CultureInvariant)
        Dim offenders As New List(Of String)()
        For Each name As String In {"ClipboardWin32.vb", "ClipboardExchange.vb", "ClipboardCoordinator.vb"}
            Dim file As String = Path.Combine(root, "src", "FastMediaSorterCompanion", "Core", name)
            Assert.True(System.IO.File.Exists(file), "missing " & file)
            Dim lineNo As Integer = 0
            For Each line As String In System.IO.File.ReadAllLines(file)
                lineNo += 1
                If line.TrimStart().StartsWith("'", StringComparison.Ordinal) Then Continue For
                If pattern.IsMatch(line) Then offenders.Add(name & ":" & lineNo)
            Next
        Next
        Assert.True(offenders.Count = 0, "the reading path looks at privacy markers: " & String.Join(", ", offenders))
    End Sub

    ''' <summary>CLIPBOARD-GUARD item B: the clipboard is opened with a bounded retry of 12 attempts, 15 ms apart - a number the
    ''' contract states, so a change to it is a decision and not a drift.</summary>
    <Fact>
    Public Sub The_bounded_retry_is_twelve_attempts_fifteen_milliseconds_apart()
        Assert.Equal(12, ClipboardWin32.OpenAttempts)
        Assert.Equal(15, ClipboardWin32.OpenPauseMs)
    End Sub

    ''' <summary>CLIPBOARD-GUARD item N: a read whose owner does not answer is abandoned after 5 seconds, also a number the contract
    ''' states.</summary>
    <Fact>
    Public Sub A_read_is_abandoned_after_the_five_seconds_of_the_contract()
        Assert.Equal(5, ClipboardWin32.ReadBoundSeconds)
    End Sub

    Private Shared Function FindRepoRoot() As String
        Dim dir = New DirectoryInfo(AppContext.BaseDirectory)
        While dir IsNot Nothing
            If System.IO.File.Exists(Path.Combine(dir.FullName, "FastMediaSorter.sln")) Then Return dir.FullName
            dir = dir.Parent
        End While
        Return Nothing
    End Function

End Class
