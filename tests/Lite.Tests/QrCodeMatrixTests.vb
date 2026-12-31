Option Strict On

Imports System
Imports System.Text
Imports Xunit

''' <summary>
''' Deterministic tests for the pure-managed ISO/IEC 18004 Model 2 QR matrix encoder in
''' Sza.ExchangeKit.Core (FMSWIN-1356). Runs on both net48 (linked) and net10.0-windows
''' (ProjectReference via Sza.ExchangeKit).
''' </summary>
Public Class QrCodeMatrixTests

    Private Const FormatPolynomial As Integer = &H537
    Private Const FormatMask As Integer = &H5412
    Private Shared ReadOnly EccFormatBits As Integer() = {1, 0, 3, 2}

    ' Byte-mode max payload capacities for Versions 1..40, ECC L/M/Q/H (ISO/IEC 18004 Table 7 / Table 9).
    Private Shared ReadOnly LowMaxBytes As Integer() = {17, 32, 53, 78, 106, 134, 154, 192, 230, 271, 321, 367, 425, 458, 520, 586, 644, 718, 792, 858, 929, 1003, 1091, 1171, 1273, 1367, 1465, 1528, 1628, 1732, 1840, 1952, 2068, 2188, 2303, 2431, 2563, 2699, 2809, 2953}
    Private Shared ReadOnly MediumMaxBytes As Integer() = {14, 26, 42, 62, 84, 106, 122, 152, 180, 213, 251, 287, 331, 362, 412, 450, 504, 560, 624, 666, 711, 779, 857, 911, 997, 1059, 1125, 1190, 1264, 1370, 1452, 1538, 1628, 1722, 1809, 1911, 1989, 2099, 2213, 2331}
    Private Shared ReadOnly QuartileMaxBytes As Integer() = {11, 20, 32, 46, 60, 74, 86, 108, 130, 151, 177, 203, 241, 258, 292, 322, 364, 394, 442, 482, 509, 565, 611, 661, 715, 751, 805, 868, 908, 982, 1030, 1112, 1168, 1228, 1283, 1351, 1423, 1499, 1579, 1663}
    Private Shared ReadOnly HighMaxBytes As Integer() = {7, 14, 24, 34, 44, 58, 64, 84, 98, 119, 137, 155, 177, 194, 220, 250, 280, 310, 338, 382, 403, 439, 461, 511, 535, 593, 625, 658, 698, 742, 790, 842, 898, 958, 983, 1051, 1093, 1139, 1219, 1273}

    <Fact>
    Public Sub Encode_CoversAllVersions_BoundarySizes_AndDimensions()
        For v As Integer = QrCodeMatrix.MinVersion To QrCodeMatrix.MaxVersion
            Dim payload(LowMaxBytes(v - 1) - 1) As Byte
            Dim qr As QrCodeMatrix = QrCodeMatrix.EncodeBytes(payload, QrErrorCorrectionLevel.Low)
            Assert.Equal(v, qr.Version)
            Assert.Equal(17 + 4 * v, qr.Size)
            Assert.Equal(QrCodeMatrix.DefaultQuietZone, qr.QuietZone)
            Assert.Equal(qr.Size + 2 * QrCodeMatrix.DefaultQuietZone, qr.TotalSize)
            Assert.Equal(QrErrorCorrectionLevel.Low, qr.ErrorCorrectionLevel)
            Assert.InRange(qr.MaskPattern, 0, 7)

            If v < QrCodeMatrix.MaxVersion Then
                Dim nextPayload(LowMaxBytes(v - 1)) As Byte
                Dim nextQr As QrCodeMatrix = QrCodeMatrix.EncodeBytes(nextPayload, QrErrorCorrectionLevel.Low)
                Assert.Equal(v + 1, nextQr.Version)
                Assert.Equal(17 + 4 * (v + 1), nextQr.Size)
            End If
        Next
    End Sub

    <Theory>
    <InlineData(QrErrorCorrectionLevel.Low)>
    <InlineData(QrErrorCorrectionLevel.Medium)>
    <InlineData(QrErrorCorrectionLevel.Quartile)>
    <InlineData(QrErrorCorrectionLevel.High)>
    Public Sub Encode_AllEccLevels_MatchExactSampleCapacities_AndFormatBits(ecc As QrErrorCorrectionLevel)
        Dim caps As Integer() = GetCapacities(ecc)
        For Each v As Integer In {1, 9, 10, 20, 21, 32, 40}
            Dim payload(caps(v - 1) - 1) As Byte
            For i As Integer = 0 To payload.Length - 1
                payload(i) = CByte((i * 31 + v) And &HFF)
            Next
            Dim qr As QrCodeMatrix = QrCodeMatrix.EncodeBytes(payload, ecc)
            Assert.Equal(v, qr.Version)
            Assert.Equal(17 + 4 * v, qr.Size)

            Dim expectedFormat As Integer = ComputeFormatBits(CInt(ecc), qr.MaskPattern)
            Assert.Equal(expectedFormat, ReadTopLeftFormatBits(qr))
            Assert.Equal(expectedFormat, ReadSplitFormatBits(qr))
        Next
    End Sub

#If Not NETFRAMEWORK Then
    ''' <summary>Round trip through ZXing, an independent decoder, at the capacity edge of every version.</summary>
    <Theory>
    <InlineData(QrErrorCorrectionLevel.Low)>
    <InlineData(QrErrorCorrectionLevel.Medium)>
    <InlineData(QrErrorCorrectionLevel.Quartile)>
    <InlineData(QrErrorCorrectionLevel.High)>
    Public Sub Encode_EveryVersionAtCapacity_DecodesWithZXing(ecc As QrErrorCorrectionLevel)
        Dim caps As Integer() = GetCapacities(ecc)
        For v As Integer = QrCodeMatrix.MinVersion To QrCodeMatrix.MaxVersion
            Dim chars(caps(v - 1) - 1) As Char
            For i As Integer = 0 To chars.Length - 1
                chars(i) = ChrW(33 + (i * 31 + v) Mod 94)
            Next
            Dim text As New String(chars)
            Dim qr As QrCodeMatrix = QrCodeMatrix.Encode(text, ecc)
            Assert.Equal(v, qr.Version)
            Assert.Equal(text, DecodeWithZXing(qr))
        Next
    End Sub

    Private Shared Function DecodeWithZXing(qr As QrCodeMatrix) As String
        Const scale As Integer = 3
        Dim side As Integer = qr.TotalSize * scale
        Dim gray(side * side - 1) As Byte
        For y As Integer = 0 To side - 1
            For x As Integer = 0 To side - 1
                gray(y * side + x) = If(qr.GetModuleWithQuietZone(y \ scale, x \ scale), CByte(0), CByte(255))
            Next
        Next
        Dim source As New ZXing.RGBLuminanceSource(gray, side, side, ZXing.RGBLuminanceSource.BitmapFormat.Gray8)
        Dim bitmap As New ZXing.BinaryBitmap(New ZXing.Common.HybridBinarizer(source))
        Dim hints As New System.Collections.Generic.Dictionary(Of ZXing.DecodeHintType, Object) From {{ZXing.DecodeHintType.PURE_BARCODE, True}}
        Dim result As ZXing.Result = New ZXing.QrCode.QRCodeReader().decode(bitmap, hints)
        Return result?.Text
    End Function
#End If

    <Fact>
    Public Sub Encode_QuietZoneAndGridAndAscii_MatchMatrixModules()
        Const quiet As Integer = 3
        Dim qr As QrCodeMatrix = QrCodeMatrix.Encode("https://example.invalid/b/abc123", QrErrorCorrectionLevel.Medium, quiet)
        Assert.Equal(quiet, qr.QuietZone)
        Assert.Equal(qr.Size + 2 * quiet, qr.TotalSize)

        Dim withQuiet As Boolean(,) = qr.ToBoolGrid(includeQuietZone:=True)
        Dim withoutQuiet As Boolean(,) = qr.ToBoolGrid(includeQuietZone:=False)
        Assert.Equal(qr.TotalSize, withQuiet.GetLength(0))
        Assert.Equal(qr.TotalSize, withQuiet.GetLength(1))
        Assert.Equal(qr.Size, withoutQuiet.GetLength(0))
        Assert.Equal(qr.Size, withoutQuiet.GetLength(1))

        For r As Integer = 0 To qr.TotalSize - 1
            For c As Integer = 0 To qr.TotalSize - 1
                Dim inQuiet As Boolean = r < quiet OrElse c < quiet OrElse r >= quiet + qr.Size OrElse c >= quiet + qr.Size
                If inQuiet Then
                    Assert.False(qr.GetModuleWithQuietZone(r, c))
                    Assert.False(withQuiet(r, c))
                Else
                    Dim inner As Boolean = qr.GetModule(r - quiet, c - quiet)
                    Assert.Equal(inner, qr.GetModuleWithQuietZone(r, c))
                    Assert.Equal(inner, withQuiet(r, c))
                    Assert.Equal(inner, withoutQuiet(r - quiet, c - quiet))
                End If
            Next
        Next

        ' Dark module mandated by ISO/IEC 18004 section 7.9 at (4*version + 9, 8).
        Assert.True(qr.GetModule(4 * qr.Version + 9, 8))

        ' Top-left finder pattern center 3x3 block is all dark; separator is light.
        For r As Integer = 2 To 4
            For c As Integer = 2 To 4
                Assert.True(qr.GetModule(r, c))
            Next
        Next
        Assert.False(qr.GetModule(7, 0))
        Assert.False(qr.GetModule(0, 7))

        Dim ascii As String = qr.ToAscii(includeQuietZone:=False)
        Dim rows As String() = ascii.Split(New Char() {ControlChars.Lf}, StringSplitOptions.RemoveEmptyEntries)
        Assert.Equal(qr.Size, rows.Length)
        For r As Integer = 0 To qr.Size - 1
            Assert.Equal(qr.Size * 2, rows(r).Length)
            Dim expected As New StringBuilder(qr.Size * 2)
            For c As Integer = 0 To qr.Size - 1
                expected.Append(If(qr.GetModule(r, c), "##", "  "))
            Next
            Assert.Equal(expected.ToString(), rows(r))
        Next
    End Sub

    <Fact>
    Public Sub Encode_IsDeterministic_AndHandlesUtf8AndEmptyInput()
        Dim a As QrCodeMatrix = QrCodeMatrix.Encode("Привет", QrErrorCorrectionLevel.Quartile)
        Dim b As QrCodeMatrix = QrCodeMatrix.Encode("Привет", QrErrorCorrectionLevel.Quartile)
        Assert.Equal(a.Version, b.Version)
        Assert.Equal(a.MaskPattern, b.MaskPattern)
        Assert.Equal(a.ToAscii(includeQuietZone:=False), b.ToAscii(includeQuietZone:=False))

        Dim emptyQr As QrCodeMatrix = QrCodeMatrix.Encode(String.Empty, QrErrorCorrectionLevel.Low)
        Assert.Equal(1, emptyQr.Version)
        Assert.Equal(21, emptyQr.Size)
    End Sub

    <Fact>
    Public Sub Encode_RejectsOversizedAndInvalidArguments()
        Dim oversizedLow(LowMaxBytes(QrCodeMatrix.MaxVersion - 1)) As Byte
        Assert.Throws(Of ArgumentException)(Function() QrCodeMatrix.EncodeBytes(oversizedLow, QrErrorCorrectionLevel.Low))

        Dim oversizedHigh(HighMaxBytes(QrCodeMatrix.MaxVersion - 1)) As Byte
        Assert.Throws(Of ArgumentException)(Function() QrCodeMatrix.EncodeBytes(oversizedHigh, QrErrorCorrectionLevel.High))

        Assert.Throws(Of ArgumentNullException)(Function() QrCodeMatrix.Encode(Nothing))
        Assert.Throws(Of ArgumentNullException)(Function() QrCodeMatrix.EncodeBytes(Nothing))
        Assert.Throws(Of ArgumentOutOfRangeException)(Function() QrCodeMatrix.Encode("ok", QrErrorCorrectionLevel.Medium, -1))
        Assert.Throws(Of ArgumentOutOfRangeException)(Function() QrCodeMatrix.Encode("ok", CType(99, QrErrorCorrectionLevel)))

        Dim qr As QrCodeMatrix = QrCodeMatrix.Encode("bounds")
        Assert.Throws(Of ArgumentOutOfRangeException)(Function() qr.GetModule(-1, 0))
        Assert.Throws(Of ArgumentOutOfRangeException)(Function() qr.GetModule(0, qr.Size))
        Assert.Throws(Of ArgumentOutOfRangeException)(Function() qr.GetModuleWithQuietZone(-1, 0))
        Assert.Throws(Of ArgumentOutOfRangeException)(Function() qr.GetModuleWithQuietZone(qr.TotalSize, 0))
    End Sub

    Private Shared Function GetCapacities(ecc As QrErrorCorrectionLevel) As Integer()
        Select Case ecc
            Case QrErrorCorrectionLevel.Low : Return LowMaxBytes
            Case QrErrorCorrectionLevel.Medium : Return MediumMaxBytes
            Case QrErrorCorrectionLevel.Quartile : Return QuartileMaxBytes
            Case QrErrorCorrectionLevel.High : Return HighMaxBytes
            Case Else : Throw New ArgumentOutOfRangeException(NameOf(ecc))
        End Select
    End Function

    Private Shared Function ComputeFormatBits(eccIdx As Integer, mask As Integer) As Integer
        Dim data As Integer = (EccFormatBits(eccIdx) << 3) Or mask
        Dim remBits As Integer = data
        For i As Integer = 0 To 9
            remBits = (remBits << 1) Xor ((remBits >> 9) * FormatPolynomial)
        Next
        Return ((data << 10) Or remBits) Xor FormatMask
    End Function

    Private Shared Function ReadTopLeftFormatBits(qr As QrCodeMatrix) As Integer
        Dim bits As Integer = 0
        For i As Integer = 0 To 5
            bits = (bits << 1) Or If(qr.GetModule(8, i), 1, 0)
        Next
        bits = (bits << 1) Or If(qr.GetModule(8, 7), 1, 0)
        bits = (bits << 1) Or If(qr.GetModule(8, 8), 1, 0)
        bits = (bits << 1) Or If(qr.GetModule(7, 8), 1, 0)
        For i As Integer = 9 To 14
            bits = (bits << 1) Or If(qr.GetModule(14 - i, 8), 1, 0)
        Next
        Return bits
    End Function

    Private Shared Function ReadSplitFormatBits(qr As QrCodeMatrix) As Integer
        Dim bits As Integer = 0
        For i As Integer = 0 To 6
            bits = (bits << 1) Or If(qr.GetModule(qr.Size - 1 - i, 8), 1, 0)
        Next
        For i As Integer = 7 To 14
            bits = (bits << 1) Or If(qr.GetModule(8, qr.Size - 15 + i), 1, 0)
        Next
        Return bits
    End Function

End Class
