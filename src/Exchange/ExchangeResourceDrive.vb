#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Strict On

Imports System.IO
Imports System.Text
Imports System.Text.Json
Imports System.Text.Json.Nodes

' FMSWIN-1505 / DEVICE-EXCHANGE 1.55 section 78 item JV: optional non-secret `drive` metadata on `sftp-share`
' resource records. Present if and only if the resource represents a whole drive or storage volume; omitted for
' single shared folders and older producers. Never carries local host paths, UNC paths, volume GUIDs, serial
' numbers, or credentials, and is not part of `resourceId` derivation (item EM).

Friend NotInheritable Class ExchangeResourceDrive

    Public Const DriveTypeFixed As String = "fixed"
    Public Const DriveTypeRemovable As String = "removable"
    Public Const DriveTypeNetwork As String = "network"
    Public Const DriveTypeCdRom As String = "cdrom"
    Public Const DriveTypeRam As String = "ram"
    Public Const DriveTypeOther As String = "other"

    Public Const MaxVolumeLabelLength As Integer = 64
    Public Const SpaceRepublishCooldownSeconds As Integer = 300
    Public Shared ReadOnly SpaceRepublishCooldown As TimeSpan = TimeSpan.FromSeconds(SpaceRepublishCooldownSeconds)
    Public Const SpaceThresholdMinBytes As Long = 67108864L
    Public Const SpaceThresholdMaxBytes As Long = 1073741824L

    ''' <summary>Canonical single uppercase ASCII letter ("A".."Z"), or "" for non-lettered whole volumes.</summary>
    Public ReadOnly Letter As String
    ''' <summary>OS-reported volume label (trimmed, control chars stripped, capped at 64 chars), or "" when unlabeled.</summary>
    Public ReadOnly VolumeLabel As String
    ''' <summary>Closed lowercase ASCII token: fixed, removable, network, cdrom, ram, or other.</summary>
    Public ReadOnly DriveType As String
    ''' <summary>Available free space in bytes (>= 0, clamped <= TotalBytes when both known), or Nothing when unavailable.</summary>
    Public ReadOnly FreeBytes As Long?
    ''' <summary>Total volume capacity in bytes (> 0), or Nothing when unavailable.</summary>
    Public ReadOnly TotalBytes As Long?

    Public Sub New(Optional letter As String = "",
                   Optional volumeLabel As String = "",
                   Optional driveType As String = DriveTypeOther,
                   Optional freeBytes As Long? = Nothing,
                   Optional totalBytes As Long? = Nothing)
        Me.Letter = NormalizeLetter(letter)
        Me.VolumeLabel = NormalizeVolumeLabel(volumeLabel)
        Me.DriveType = NormalizeDriveType(driveType)
        Dim normTotal As Long? = If(totalBytes.HasValue AndAlso totalBytes.Value > 0L, totalBytes, CType(Nothing, Long?))
        Dim normFree As Long? = If(freeBytes.HasValue AndAlso freeBytes.Value >= 0L, freeBytes, CType(Nothing, Long?))
        If normFree.HasValue AndAlso normTotal.HasValue AndAlso normFree.Value > normTotal.Value Then
            normFree = normTotal
        End If
        Me.FreeBytes = normFree
        Me.TotalBytes = normTotal
    End Sub

    ''' <summary>Trims whitespace, strips one trailing ":\" / ":/" / ":", uppercases ASCII, and accepts only a single A-Z.</summary>
    Public Shared Function NormalizeLetter(raw As String) As String
        If String.IsNullOrWhiteSpace(raw) Then Return ""
        Dim s As String = raw.Trim()
        If s.EndsWith(":\", StringComparison.Ordinal) OrElse s.EndsWith(":/", StringComparison.Ordinal) Then
            s = s.Substring(0, s.Length - 2)
        ElseIf s.EndsWith(":", StringComparison.Ordinal) Then
            s = s.Substring(0, s.Length - 1)
        End If
        If s.Length <> 1 Then Return ""
        Dim ch As Char = s(0)
        If ch >= "A"c AndAlso ch <= "Z"c Then Return s
        If ch >= "a"c AndAlso ch <= "z"c Then Return ChrW(AscW(ch) - 32).ToString()
        Return ""
    End Function

    ''' <summary>Strips U+0000..U+001F control characters, trims whitespace, and caps at 64 UTF-16 code units without splitting a surrogate pair.</summary>
    Public Shared Function NormalizeVolumeLabel(raw As String) As String
        If String.IsNullOrEmpty(raw) Then Return ""
        Dim sb As New StringBuilder(raw.Length)
        For i As Integer = 0 To raw.Length - 1
            Dim ch As Char = raw(i)
            If AscW(ch) <= &H1F Then Continue For
            sb.Append(ch)
        Next
        Dim cleaned As String = sb.ToString().Trim()
        If cleaned.Length <= MaxVolumeLabelLength Then Return cleaned
        Dim cut As Integer = MaxVolumeLabelLength
        If Char.IsHighSurrogate(cleaned(cut - 1)) Then cut -= 1
        Return cleaned.Substring(0, cut)
    End Function

    ''' <summary>Accepts exact closed lowercase ASCII driveType tokens; anything else degrades cleanly to "other".</summary>
    Public Shared Function NormalizeDriveType(raw As String) As String
        If String.IsNullOrEmpty(raw) Then Return DriveTypeOther
        Select Case raw
            Case DriveTypeFixed, DriveTypeRemovable, DriveTypeNetwork, DriveTypeCdRom, DriveTypeRam, DriveTypeOther
                Return raw
            Case Else
                Return DriveTypeOther
        End Select
    End Function

    ''' <summary>Maps System.IO.DriveType to the item JV lowercase ASCII token set.</summary>
    Public Shared Function FromSystemDriveType(dt As System.IO.DriveType) As String
        Select Case dt
            Case System.IO.DriveType.Fixed : Return DriveTypeFixed
            Case System.IO.DriveType.Removable : Return DriveTypeRemovable
            Case System.IO.DriveType.Network : Return DriveTypeNetwork
            Case System.IO.DriveType.CDRom : Return DriveTypeCdRom
            Case System.IO.DriveType.Ram : Return DriveTypeRam
            Case Else : Return DriveTypeOther
        End Select
    End Function

    Private Shared Function SafeGetString(parent As JsonElement, name As String) As String
        Dim el As JsonElement = Nothing
        If Not parent.TryGetProperty(name, el) OrElse el.ValueKind <> JsonValueKind.String Then Return ""
        Try
            Return If(el.GetString(), "")
        Catch ex As InvalidOperationException
            Return ""
        End Try
    End Function

    Private Shared Function ReadOptionalInt64(parent As JsonElement, name As String) As Long?
        Dim el As JsonElement = Nothing
        If Not parent.TryGetProperty(name, el) OrElse el.ValueKind <> JsonValueKind.Number Then Return Nothing
        Dim value As Long = 0L
        If Not el.TryGetInt64(value) Then Return Nothing
        Return value
    End Function

    ''' <summary>Reads an optional item JV `drive` JSON object. Returns False for non-objects (treated as shared folder / absent).
    ''' Unknown inner members are ignored; invalid or out-of-range fields are dropped without failing the record.</summary>
    Public Shared Function TryRead(element As JsonElement, ByRef drive As ExchangeResourceDrive) As Boolean
        drive = Nothing
        If element.ValueKind <> JsonValueKind.Object Then Return False
        Dim letter As String = SafeGetString(element, "letter")
        Dim volumeLabel As String = SafeGetString(element, "volumeLabel")
        Dim driveType As String = SafeGetString(element, "driveType")
        Dim freeBytes As Long? = ReadOptionalInt64(element, "freeBytes")
        Dim totalBytes As Long? = ReadOptionalInt64(element, "totalBytes")
        drive = New ExchangeResourceDrive(letter, volumeLabel, driveType, freeBytes, totalBytes)
        Return True
    End Function

    ''' <summary>Serializes the drive object with members in canonical order matching item JV vectors.</summary>
    Public Function ToJsonObject() As JsonObject
        Dim o As New JsonObject()
        If Letter.Length > 0 Then o("letter") = Letter
        If VolumeLabel.Length > 0 Then o("volumeLabel") = VolumeLabel
        o("driveType") = DriveType
        If FreeBytes.HasValue Then o("freeBytes") = FreeBytes.Value
        If TotalBytes.HasValue Then o("totalBytes") = TotalBytes.Value
        Return o
    End Function

    ''' <summary>True when presence and all non-space fields (letter, volumeLabel, driveType, totalBytes) match.
    ''' A change to totalBytes is non-space per item JV and must publish immediately.</summary>
    Public Shared Function NonSpaceEquals(a As ExchangeResourceDrive, b As ExchangeResourceDrive) As Boolean
        If a Is Nothing OrElse b Is Nothing Then Return (a Is Nothing AndAlso b Is Nothing)
        Return String.Equals(a.Letter, b.Letter, StringComparison.Ordinal) AndAlso
               String.Equals(a.VolumeLabel, b.VolumeLabel, StringComparison.Ordinal) AndAlso
               String.Equals(a.DriveType, b.DriveType, StringComparison.Ordinal) AndAlso
               Nullable.Equals(a.TotalBytes, b.TotalBytes)
    End Function

    ''' <summary>True when all fields including freeBytes match.</summary>
    Public Shared Function StructuralEquals(a As ExchangeResourceDrive, b As ExchangeResourceDrive) As Boolean
        If Not NonSpaceEquals(a, b) Then Return False
        If a Is Nothing Then Return True
        Return Nullable.Equals(a.FreeBytes, b.FreeBytes)
    End Function

    ''' <summary>Item JV space-only threshold: min(1 GiB, max(64 MiB, totalBytes / 100)); 64 MiB when totalBytes is unknown.</summary>
    Public Shared Function SpaceChangeThreshold(totalBytes As Long?) As Long
        If Not totalBytes.HasValue OrElse totalBytes.Value <= 0L Then Return SpaceThresholdMinBytes
        Dim onePercent As Long = totalBytes.Value \ 100L
        Return Math.Min(SpaceThresholdMaxBytes, Math.Max(SpaceThresholdMinBytes, onePercent))
    End Function

    ''' <summary>Item JV space-only republish hysteresis: requires the cooldown (default 300 s) AND either a present/absent
    ''' transition on freeBytes, a >= 64 MiB step while either value is below 1 GiB, or delta >= SpaceChangeThreshold.</summary>
    Public Shared Function ShouldRepublishSpaceOnly(lastPublished As ExchangeResourceDrive,
                                                    current As ExchangeResourceDrive,
                                                    elapsedSinceLastPublish As TimeSpan,
                                                    Optional cooldown As TimeSpan? = Nothing) As Boolean
        If lastPublished Is Nothing OrElse current Is Nothing Then Return False
        Dim effectiveCooldown As TimeSpan = If(cooldown.HasValue, cooldown.Value, SpaceRepublishCooldown)
        If elapsedSinceLastPublish < effectiveCooldown Then Return False
        If lastPublished.FreeBytes.HasValue <> current.FreeBytes.HasValue Then Return True
        If Not current.FreeBytes.HasValue Then Return False
        Dim prevFree As Long = lastPublished.FreeBytes.Value
        Dim newFree As Long = current.FreeBytes.Value
        If prevFree = newFree Then Return False
        Dim delta As Long = If(newFree >= prevFree, newFree - prevFree, prevFree - newFree)
        If (newFree < SpaceThresholdMaxBytes OrElse prevFree < SpaceThresholdMaxBytes) AndAlso delta >= SpaceThresholdMinBytes Then
            Return True
        End If
        Dim threshold As Long = SpaceChangeThreshold(If(current.TotalBytes, lastPublished.TotalBytes))
        Return delta >= threshold
    End Function

    Public Overrides Function ToString() As String
        Return "ExchangeResourceDrive"
    End Function

End Class
#End If
