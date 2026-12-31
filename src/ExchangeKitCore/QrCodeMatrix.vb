Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

' MIT License
' Copyright (c) 2025 Serhii Zhyhunenko (SZA)
'
' Permission is hereby granted, free of charge, to any person obtaining a copy
' of this software and associated documentation files (the "Software"), to deal
' in the Software without restriction, including without limitation the rights
' to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
' copies of the Software, and to permit persons to whom the Software is
' furnished to do so, subject to the following conditions:
'
' The above copyright notice and this permission notice shall be included in all
' copies or substantial portions of the Software.
'
' THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
' IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
' FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
' AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
' LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
' OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
' SOFTWARE.
'
' Ported from canon PQShell.Modern RemoteBridge/QrCodeMatrix.cs (CANONR-1019, folded into
' Sza.ExchangeKit.Core under CANONR-1251 / FMSWIN-1356). Pure managed ISO/IEC 18004 Model 2
' QR code encoder (byte mode with Reed-Solomon error correction, Versions 1..40, ECC L/M/Q/H,
' zero external dependencies).

Imports System
Imports System.Collections.Generic
Imports System.Text

''' <summary>ISO/IEC 18004 error correction level for <see cref="QrCodeMatrix"/>.</summary>
Public Enum QrErrorCorrectionLevel
    Low = 0
    Medium = 1
    Quartile = 2
    High = 3
End Enum

''' <summary>Immutable QR code module matrix with quiet-zone helpers and ASCII rendering.</summary>
Public NotInheritable Class QrCodeMatrix

    Public Const DefaultQuietZone As Integer = 4
    Public Const MinVersion As Integer = 1
    Public Const MaxVersion As Integer = 40

    Private Const FormatPolynomial As Integer = &H537
    Private Const FormatMask As Integer = &H5412
    Private Const VersionPolynomial As Integer = &H1F25
    Private Const PenaltyN1 As Integer = 3
    Private Const PenaltyN2 As Integer = 3
    Private Const PenaltyN3 As Integer = 40
    Private Const PenaltyN4 As Integer = 10

    ' Format indicator bits per ISO/IEC 18004 Table 12 (indexed by QrErrorCorrectionLevel).
    Private Shared ReadOnly EccFormatBits As Integer() = {1, 0, 3, 2}

    ' ECC codewords per block, ISO/IEC 18004 Table 9, Versions 1..40.
    Private Shared ReadOnly EccCodewordsPerBlock As Byte()() = {
        New Byte() {7, 10, 15, 20, 26, 18, 20, 24, 30, 18, 20, 24, 26, 30, 22, 24, 28, 30, 28, 28, 28, 28, 30, 30, 26, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30},
        New Byte() {10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28},
        New Byte() {13, 22, 18, 26, 18, 24, 18, 22, 20, 24, 28, 26, 24, 20, 30, 24, 28, 28, 26, 30, 28, 30, 30, 30, 30, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30},
        New Byte() {17, 28, 22, 16, 22, 28, 26, 26, 24, 28, 24, 28, 22, 24, 24, 30, 28, 28, 26, 28, 30, 24, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30}
    }

    ' Number of error correction blocks, ISO/IEC 18004 Table 9, Versions 1..40.
    Private Shared ReadOnly NumErrorCorrectionBlocks As Byte()() = {
        New Byte() {1, 1, 1, 1, 1, 2, 2, 2, 2, 4, 4, 4, 4, 4, 6, 6, 6, 6, 7, 8, 8, 9, 9, 10, 12, 12, 12, 13, 14, 15, 16, 17, 18, 19, 19, 20, 21, 22, 24, 25},
        New Byte() {1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49},
        New Byte() {1, 1, 2, 2, 4, 4, 6, 6, 8, 8, 8, 10, 12, 16, 12, 17, 16, 18, 21, 20, 23, 23, 25, 27, 29, 34, 34, 35, 38, 40, 43, 45, 48, 51, 53, 56, 59, 62, 65, 68},
        New Byte() {1, 1, 2, 4, 4, 4, 5, 6, 8, 8, 11, 11, 16, 16, 18, 16, 19, 21, 25, 25, 25, 34, 30, 32, 35, 37, 40, 42, 45, 48, 51, 54, 57, 60, 63, 66, 70, 74, 77, 81}
    }

    Private ReadOnly _modules As Boolean(,)

    Private Sub New(version As Integer, ecc As QrErrorCorrectionLevel, maskPattern As Integer, quietZone As Integer, modules As Boolean(,))
        Me.Version = version
        Me.Size = 17 + 4 * version
        Me.QuietZone = quietZone
        Me.TotalSize = Me.Size + 2 * quietZone
        Me.ErrorCorrectionLevel = ecc
        Me.MaskPattern = maskPattern
        _modules = modules
    End Sub

    Public ReadOnly Property Version As Integer
    Public ReadOnly Property Size As Integer
    Public ReadOnly Property QuietZone As Integer
    Public ReadOnly Property TotalSize As Integer
    Public ReadOnly Property ErrorCorrectionLevel As QrErrorCorrectionLevel
    Public ReadOnly Property MaskPattern As Integer

    Public Function GetModule(row As Integer, col As Integer) As Boolean
        If row < 0 OrElse row >= Size Then Throw New ArgumentOutOfRangeException(NameOf(row))
        If col < 0 OrElse col >= Size Then Throw New ArgumentOutOfRangeException(NameOf(col))
        Return _modules(row, col)
    End Function

    Public Function GetModuleWithQuietZone(row As Integer, col As Integer) As Boolean
        If row < 0 OrElse row >= TotalSize Then Throw New ArgumentOutOfRangeException(NameOf(row))
        If col < 0 OrElse col >= TotalSize Then Throw New ArgumentOutOfRangeException(NameOf(col))
        Dim innerRow As Integer = row - QuietZone
        Dim innerCol As Integer = col - QuietZone
        If innerRow < 0 OrElse innerRow >= Size OrElse innerCol < 0 OrElse innerCol >= Size Then Return False
        Return _modules(innerRow, innerCol)
    End Function

    Public Function ToBoolGrid(Optional includeQuietZone As Boolean = True) As Boolean(,)
        Dim dimSize As Integer = If(includeQuietZone, TotalSize, Size)
        Dim grid(dimSize - 1, dimSize - 1) As Boolean
        For r As Integer = 0 To dimSize - 1
            For c As Integer = 0 To dimSize - 1
                grid(r, c) = If(includeQuietZone, GetModuleWithQuietZone(r, c), _modules(r, c))
            Next
        Next
        Return grid
    End Function

    Public Function ToAscii(Optional includeQuietZone As Boolean = True) As String
        Dim dimSize As Integer = If(includeQuietZone, TotalSize, Size)
        Dim sb As New StringBuilder(dimSize * (dimSize * 2 + 1))
        For r As Integer = 0 To dimSize - 1
            For c As Integer = 0 To dimSize - 1
                Dim dark As Boolean = If(includeQuietZone, GetModuleWithQuietZone(r, c), _modules(r, c))
                sb.Append(If(dark, "##", "  "))
            Next
            sb.Append(ControlChars.Lf)
        Next
        Return sb.ToString()
    End Function

    Public Shared Function Encode(text As String,
                                  Optional ecc As QrErrorCorrectionLevel = QrErrorCorrectionLevel.Medium,
                                  Optional quietZone As Integer = DefaultQuietZone) As QrCodeMatrix
        If text Is Nothing Then Throw New ArgumentNullException(NameOf(text))
        Return EncodeBytes(Encoding.UTF8.GetBytes(text), ecc, quietZone)
    End Function

    Public Shared Function EncodeBytes(data As Byte(),
                                       Optional ecc As QrErrorCorrectionLevel = QrErrorCorrectionLevel.Medium,
                                       Optional quietZone As Integer = DefaultQuietZone) As QrCodeMatrix
        If data Is Nothing Then Throw New ArgumentNullException(NameOf(data))
        If quietZone < 0 Then Throw New ArgumentOutOfRangeException(NameOf(quietZone))
        Dim eccIdx As Integer = CInt(ecc)
        If eccIdx < 0 OrElse eccIdx > 3 Then Throw New ArgumentOutOfRangeException(NameOf(ecc))

        Dim version As Integer = SelectVersion(data.Length, eccIdx)
        Dim dataCapacityBytes As Integer = GetDataCodewords(version, eccIdx)
        Dim dataCodewords As Byte() = BuildByteModeCodewords(data, version, dataCapacityBytes)
        Dim finalCodewords As Byte() = AddEccAndInterleave(dataCodewords, version, eccIdx)

        Dim size As Integer = 17 + 4 * version
        Dim isFunction(size - 1, size - 1) As Boolean
        Dim baseModules(size - 1, size - 1) As Boolean

        DrawFunctionPatterns(baseModules, isFunction, version, size)
        DrawCodewords(baseModules, isFunction, finalCodewords, size)

        Dim bestMask As Integer = 0
        Dim minPenalty As Integer = Integer.MaxValue
        Dim bestModules As Boolean(,) = Nothing

        For mask As Integer = 0 To 7
            Dim candidate As Boolean(,) = DirectCast(baseModules.Clone(), Boolean(,))
            ApplyMask(candidate, isFunction, mask, size)
            DrawFormatBits(candidate, isFunction, eccIdx, mask, size)
            Dim penalty As Integer = GetPenaltyScore(candidate, size)
            If penalty < minPenalty Then
                minPenalty = penalty
                bestMask = mask
                bestModules = candidate
            End If
        Next

        Return New QrCodeMatrix(version, ecc, bestMask, quietZone, bestModules)
    End Function

    Private Shared Function SelectVersion(byteCount As Integer, eccIdx As Integer) As Integer
        For version As Integer = MinVersion To MaxVersion
            Dim headerBits As Integer = 4 + If(version <= 9, 8, 16)
            Dim capacityBits As Integer = GetDataCodewords(version, eccIdx) * 8
            If headerBits + byteCount * 8 <= capacityBits Then
                Return version
            End If
        Next
        Throw New ArgumentException("Payload exceeds QR Version " & MaxVersion & " byte-mode capacity.", NameOf(byteCount))
    End Function

    Private Shared Function GetNumRawDataModules(version As Integer) As Integer
        Dim result As Integer = (16 * version + 128) * version + 64
        If version >= 2 Then
            Dim numAlign As Integer = version \ 7 + 2
            result -= (25 * numAlign - 10) * numAlign - 55
            If version >= 7 Then result -= 36
        End If
        Return result
    End Function

    Private Shared Function GetDataCodewords(version As Integer, eccIdx As Integer) As Integer
        Dim totalCodewords As Integer = GetNumRawDataModules(version) \ 8
        Dim eccTotal As Integer = CInt(EccCodewordsPerBlock(eccIdx)(version - 1)) * CInt(NumErrorCorrectionBlocks(eccIdx)(version - 1))
        Return totalCodewords - eccTotal
    End Function

    Private Shared Function BuildByteModeCodewords(data As Byte(), version As Integer, dataCapacityBytes As Integer) As Byte()
        Dim bits As New List(Of Boolean)(dataCapacityBytes * 8)
        AppendBits(bits, &H4, 4) ' Byte mode indicator.
        Dim countBits As Integer = If(version <= 9, 8, 16)
        AppendBits(bits, data.Length, countBits)
        For i As Integer = 0 To data.Length - 1
            AppendBits(bits, data(i), 8)
        Next

        Dim capacityBits As Integer = dataCapacityBytes * 8
        Dim terminatorBits As Integer = Math.Min(4, capacityBits - bits.Count)
        AppendBits(bits, 0, terminatorBits)
        While (bits.Count Mod 8) <> 0
            bits.Add(False)
        End While

        Dim codewords(dataCapacityBytes - 1) As Byte
        Dim byteCount As Integer = bits.Count \ 8
        For i As Integer = 0 To byteCount - 1
            Dim value As Integer = 0
            For b As Integer = 0 To 7
                value = (value << 1) Or If(bits(i * 8 + b), 1, 0)
            Next
            codewords(i) = CByte(value)
        Next

        For i As Integer = byteCount To dataCapacityBytes - 1
            codewords(i) = If(((i - byteCount) And 1) = 0, CByte(&HEC), CByte(&H11))
        Next
        Return codewords
    End Function

    Private Shared Sub AppendBits(bits As List(Of Boolean), value As Integer, length As Integer)
        For i As Integer = length - 1 To 0 Step -1
            bits.Add(((value >> i) And 1) <> 0)
        Next
    End Sub

    Private Shared Function AddEccAndInterleave(data As Byte(), version As Integer, eccIdx As Integer) As Byte()
        Dim numBlocks As Integer = NumErrorCorrectionBlocks(eccIdx)(version - 1)
        Dim blockEccLen As Integer = EccCodewordsPerBlock(eccIdx)(version - 1)
        Dim rawCodewords As Integer = GetNumRawDataModules(version) \ 8
        Dim numShortBlocks As Integer = numBlocks - (rawCodewords Mod numBlocks)
        Dim shortBlockLen As Integer = rawCodewords \ numBlocks
        Dim shortDataLen As Integer = shortBlockLen - blockEccLen

        Dim blocks(numBlocks - 1)() As Byte
        Dim divisor As Byte() = RsComputeDivisor(blockEccLen)

        Dim offset As Integer = 0
        For i As Integer = 0 To numBlocks - 1
            Dim datLen As Integer = shortDataLen + If(i < numShortBlocks, 0, 1)
            Dim block(datLen + blockEccLen - 1) As Byte
            Buffer.BlockCopy(data, offset, block, 0, datLen)
            offset += datLen

            Dim ecc As Byte() = RsComputeRemainder(block, datLen, divisor)
            Buffer.BlockCopy(ecc, 0, block, datLen, blockEccLen)
            blocks(i) = block
        Next

        Dim result(rawCodewords - 1) As Byte
        Dim pos As Integer = 0
        Dim maxDataLen As Integer = shortDataLen + If(numShortBlocks < numBlocks, 1, 0)
        For col As Integer = 0 To maxDataLen - 1
            For b As Integer = 0 To numBlocks - 1
                If col = shortDataLen AndAlso b < numShortBlocks Then Continue For
                result(pos) = blocks(b)(col)
                pos += 1
            Next
        Next
        For col As Integer = 0 To blockEccLen - 1
            For b As Integer = 0 To numBlocks - 1
                Dim eccOffset As Integer = shortDataLen + If(b < numShortBlocks, 0, 1) + col
                result(pos) = blocks(b)(eccOffset)
                pos += 1
            Next
        Next
        Return result
    End Function

    Private Shared Function RsComputeDivisor(degree As Integer) As Byte()
        Dim result(degree - 1) As Byte
        result(degree - 1) = 1
        Dim root As Integer = 1
        For i As Integer = 0 To degree - 1
            For j As Integer = 0 To degree - 1
                result(j) = RsMultiply(result(j), CByte(root))
                If j + 1 < degree Then result(j) = result(j) Xor result(j + 1)
            Next
            root = RsMultiply(CByte(root), &H2)
        Next
        Return result
    End Function

    Private Shared Function RsComputeRemainder(data As Byte(), dataLength As Integer, divisor As Byte()) As Byte()
        Dim result(divisor.Length - 1) As Byte
        For i As Integer = 0 To dataLength - 1
            Dim factor As Byte = data(i) Xor result(0)
            Array.Copy(result, 1, result, 0, result.Length - 1)
            result(result.Length - 1) = 0
            For j As Integer = 0 To divisor.Length - 1
                result(j) = result(j) Xor RsMultiply(divisor(j), factor)
            Next
        Next
        Return result
    End Function

    Private Shared Function RsMultiply(x As Byte, y As Byte) As Byte
        Dim z As Integer = 0
        Dim yi As Integer = y
        Dim xi As Integer = x
        For i As Integer = 7 To 0 Step -1
            z = (z << 1) Xor ((z >> 7) * &H11D)
            z = z Xor (((yi >> i) And 1) * xi)
        Next
        Return CByte(z)
    End Function

    Private Shared Sub SetFunctionModule(modules As Boolean(,), isFunction As Boolean(,), row As Integer, col As Integer, isDark As Boolean)
        modules(row, col) = isDark
        isFunction(row, col) = True
    End Sub

    Private Shared Sub DrawFunctionPatterns(modules As Boolean(,), isFunction As Boolean(,), version As Integer, size As Integer)
        ' Timing patterns on row 6 and column 6.
        For i As Integer = 0 To size - 1
            SetFunctionModule(modules, isFunction, 6, i, (i And 1) = 0)
            SetFunctionModule(modules, isFunction, i, 6, (i And 1) = 0)
        Next

        ' Three finder patterns plus their light separators.
        DrawFinderPattern(modules, isFunction, 3, 3, size)
        DrawFinderPattern(modules, isFunction, 3, size - 4, size)
        DrawFinderPattern(modules, isFunction, size - 4, 3, size)

        ' Alignment patterns.
        Dim alignPos As Integer() = GetAlignmentPatternPositions(version, size)
        Dim numAlign As Integer = alignPos.Length
        For i As Integer = 0 To numAlign - 1
            For j As Integer = 0 To numAlign - 1
                Dim isCorner As Boolean = (i = 0 AndAlso j = 0) OrElse (i = 0 AndAlso j = numAlign - 1) OrElse (i = numAlign - 1 AndAlso j = 0)
                If Not isCorner Then
                    DrawAlignmentPattern(modules, isFunction, alignPos(i), alignPos(j))
                End If
            Next
        Next

        ' Dark module mandated by ISO/IEC 18004 section 7.9.
        SetFunctionModule(modules, isFunction, 4 * version + 9, 8, True)

        ' Reserve format information bits (filled per mask during mask scoring).
        ReserveFormatBits(modules, isFunction, size)

        ' Version information bits (Versions 7..40).
        If version >= 7 Then
            DrawVersionBits(modules, isFunction, version, size)
        End If
    End Sub

    Private Shared Sub DrawFinderPattern(modules As Boolean(,), isFunction As Boolean(,), centerRow As Integer, centerCol As Integer, size As Integer)
        For dr As Integer = -4 To 4
            For dc As Integer = -4 To 4
                Dim r As Integer = centerRow + dr
                Dim c As Integer = centerCol + dc
                If r < 0 OrElse r >= size OrElse c < 0 OrElse c >= size Then Continue For
                Dim dist As Integer = Math.Max(Math.Abs(dr), Math.Abs(dc))
                Dim dark As Boolean = dist <> 2 AndAlso dist <> 4
                SetFunctionModule(modules, isFunction, r, c, dark)
            Next
        Next
    End Sub

    Private Shared Sub DrawAlignmentPattern(modules As Boolean(,), isFunction As Boolean(,), centerRow As Integer, centerCol As Integer)
        For dr As Integer = -2 To 2
            For dc As Integer = -2 To 2
                Dim dist As Integer = Math.Max(Math.Abs(dr), Math.Abs(dc))
                SetFunctionModule(modules, isFunction, centerRow + dr, centerCol + dc, dist <> 1)
            Next
        Next
    End Sub

    Private Shared Function GetAlignmentPatternPositions(version As Integer, size As Integer) As Integer()
        If version = 1 Then Return Array.Empty(Of Integer)()
        Dim numAlign As Integer = version \ 7 + 2
        ' Version 32 is the one version ISO/IEC 18004 Annex E spaces off this formula.
        Dim stepSize As Integer = If(version = 32, 26, ((version * 4 + numAlign * 2 + 1) \ (numAlign * 2 - 2)) * 2)
        Dim result(numAlign - 1) As Integer
        result(0) = 6
        Dim pos As Integer = size - 7
        For i As Integer = numAlign - 1 To 1 Step -1
            result(i) = pos
            pos -= stepSize
        Next
        Return result
    End Function

    Private Shared Sub ReserveFormatBits(modules As Boolean(,), isFunction As Boolean(,), size As Integer)
        For i As Integer = 0 To 5
            SetFunctionModule(modules, isFunction, 8, i, False)
        Next
        SetFunctionModule(modules, isFunction, 8, 7, False)
        SetFunctionModule(modules, isFunction, 8, 8, False)
        SetFunctionModule(modules, isFunction, 7, 8, False)
        For i As Integer = 9 To 14
            SetFunctionModule(modules, isFunction, 14 - i, 8, False)
        Next

        For i As Integer = 0 To 6
            SetFunctionModule(modules, isFunction, size - 1 - i, 8, False)
        Next
        For i As Integer = 7 To 14
            SetFunctionModule(modules, isFunction, 8, size - 15 + i, False)
        Next
    End Sub

    Private Shared Sub DrawFormatBits(modules As Boolean(,), isFunction As Boolean(,), eccIdx As Integer, mask As Integer, size As Integer)
        Dim data As Integer = (EccFormatBits(eccIdx) << 3) Or mask
        Dim remBits As Integer = data
        For i As Integer = 0 To 9
            remBits = (remBits << 1) Xor ((remBits >> 9) * FormatPolynomial)
        Next
        Dim bits As Integer = ((data << 10) Or remBits) Xor FormatMask

        ' Top-left copy (MSB bit 14 at (8, 0) through LSB bit 0 at (0, 8)).
        For i As Integer = 0 To 5
            SetFunctionModule(modules, isFunction, 8, i, ((bits >> (14 - i)) And 1) <> 0)
        Next
        SetFunctionModule(modules, isFunction, 8, 7, ((bits >> 8) And 1) <> 0)
        SetFunctionModule(modules, isFunction, 8, 8, ((bits >> 7) And 1) <> 0)
        SetFunctionModule(modules, isFunction, 7, 8, ((bits >> 6) And 1) <> 0)
        For i As Integer = 9 To 14
            SetFunctionModule(modules, isFunction, 14 - i, 8, ((bits >> (14 - i)) And 1) <> 0)
        Next

        ' Second copy (bottom-left vertical MSB..bit8, top-right horizontal bit7..LSB).
        For i As Integer = 0 To 6
            SetFunctionModule(modules, isFunction, size - 1 - i, 8, ((bits >> (14 - i)) And 1) <> 0)
        Next
        For i As Integer = 7 To 14
            SetFunctionModule(modules, isFunction, 8, size - 15 + i, ((bits >> (14 - i)) And 1) <> 0)
        Next
    End Sub

    Private Shared Sub DrawVersionBits(modules As Boolean(,), isFunction As Boolean(,), version As Integer, size As Integer)
        Dim remBits As Integer = version
        For i As Integer = 0 To 11
            remBits = (remBits << 1) Xor ((remBits >> 11) * VersionPolynomial)
        Next
        Dim bits As Integer = (version << 12) Or remBits
        For i As Integer = 0 To 17
            Dim bit As Boolean = ((bits >> i) And 1) <> 0
            Dim a As Integer = size - 11 + (i Mod 3)
            Dim b As Integer = i \ 3
            SetFunctionModule(modules, isFunction, a, b, bit)
            SetFunctionModule(modules, isFunction, b, a, bit)
        Next
    End Sub

    Private Shared Sub DrawCodewords(modules As Boolean(,), isFunction As Boolean(,), codewords As Byte(), size As Integer)
        Dim bitIndex As Integer = 0
        Dim totalBits As Integer = codewords.Length * 8
        Dim right As Integer = size - 1
        While right >= 1
            If right = 6 Then right = 5
            For vert As Integer = 0 To size - 1
                Dim upward As Boolean = ((right + 1) And 2) = 0
                Dim row As Integer = If(upward, size - 1 - vert, vert)
                For j As Integer = 0 To 1
                    Dim col As Integer = right - j
                    If Not isFunction(row, col) AndAlso bitIndex < totalBits Then
                        Dim cw As Integer = codewords(bitIndex >> 3)
                        Dim dark As Boolean = ((cw >> (7 - (bitIndex And 7))) And 1) <> 0
                        modules(row, col) = dark
                        bitIndex += 1
                    End If
                Next
            Next
            right -= 2
        End While
    End Sub

    Private Shared Sub ApplyMask(modules As Boolean(,), isFunction As Boolean(,), mask As Integer, size As Integer)
        For r As Integer = 0 To size - 1
            For c As Integer = 0 To size - 1
                If isFunction(r, c) Then Continue For
                Dim invert As Boolean
                Select Case mask
                    Case 0 : invert = ((r + c) Mod 2) = 0
                    Case 1 : invert = (r Mod 2) = 0
                    Case 2 : invert = (c Mod 3) = 0
                    Case 3 : invert = ((r + c) Mod 3) = 0
                    Case 4 : invert = ((c \ 3 + r \ 2) Mod 2) = 0
                    Case 5 : invert = ((r * c) Mod 2 + (r * c) Mod 3) = 0
                    Case 6 : invert = (((r * c) Mod 2 + (r * c) Mod 3) Mod 2) = 0
                    Case 7 : invert = (((r + c) Mod 2 + (r * c) Mod 3) Mod 2) = 0
                    Case Else : Throw New ArgumentOutOfRangeException(NameOf(mask))
                End Select
                If invert Then modules(r, c) = Not modules(r, c)
            Next
        Next
    End Sub

    Private Shared Function GetPenaltyScore(modules As Boolean(,), size As Integer) As Integer
        Dim result As Integer = 0

        ' Rule N1: adjacent same-color modules in rows.
        For r As Integer = 0 To size - 1
            Dim runColor As Boolean = False
            Dim runLen As Integer = 0
            For c As Integer = 0 To size - 1
                If modules(r, c) = runColor Then
                    runLen += 1
                    If runLen = 5 Then
                        result += PenaltyN1
                    ElseIf runLen > 5 Then
                        result += 1
                    End If
                Else
                    runColor = modules(r, c)
                    runLen = 1
                End If
            Next
        Next

        ' Rule N1: adjacent same-color modules in columns.
        For c As Integer = 0 To size - 1
            Dim runColor As Boolean = False
            Dim runLen As Integer = 0
            For r As Integer = 0 To size - 1
                If modules(r, c) = runColor Then
                    runLen += 1
                    If runLen = 5 Then
                        result += PenaltyN1
                    ElseIf runLen > 5 Then
                        result += 1
                    End If
                Else
                    runColor = modules(r, c)
                    runLen = 1
                End If
            Next
        Next

        ' Rule N2: 2x2 blocks of the same color.
        For r As Integer = 0 To size - 2
            For c As Integer = 0 To size - 2
                Dim color As Boolean = modules(r, c)
                If color = modules(r, c + 1) AndAlso color = modules(r + 1, c) AndAlso color = modules(r + 1, c + 1) Then
                    result += PenaltyN2
                End If
            Next
        Next

        ' Rule N3: finder-like 1:1:3:1:1 patterns preceded or followed by 4 light modules.
        For r As Integer = 0 To size - 1
            For c As Integer = 0 To size - 11
                If IsFinderLikeRow(modules, r, c) Then result += PenaltyN3
            Next
        Next
        For c As Integer = 0 To size - 1
            For r As Integer = 0 To size - 11
                If IsFinderLikeCol(modules, r, c) Then result += PenaltyN3
            Next
        Next

        ' Rule N4: balance of dark vs light modules.
        Dim darkCount As Integer = 0
        For r As Integer = 0 To size - 1
            For c As Integer = 0 To size - 1
                If modules(r, c) Then darkCount += 1
            Next
        Next
        Dim total As Integer = size * size
        Dim k As Integer = (Math.Abs(darkCount * 20 - total * 10) + total - 1) \ total - 1
        If k > 0 Then result += k * PenaltyN4

        Return result
    End Function

    Private Shared Function IsFinderLikeRow(m As Boolean(,), r As Integer, c As Integer) As Boolean
        Dim a As Boolean = m(r, c) AndAlso Not m(r, c + 1) AndAlso m(r, c + 2) AndAlso m(r, c + 3) AndAlso m(r, c + 4) AndAlso Not m(r, c + 5) AndAlso m(r, c + 6) AndAlso
            Not m(r, c + 7) AndAlso Not m(r, c + 8) AndAlso Not m(r, c + 9) AndAlso Not m(r, c + 10)
        Dim b As Boolean = Not m(r, c) AndAlso Not m(r, c + 1) AndAlso Not m(r, c + 2) AndAlso Not m(r, c + 3) AndAlso
            m(r, c + 4) AndAlso Not m(r, c + 5) AndAlso m(r, c + 6) AndAlso m(r, c + 7) AndAlso m(r, c + 8) AndAlso Not m(r, c + 9) AndAlso m(r, c + 10)
        Return a OrElse b
    End Function

    Private Shared Function IsFinderLikeCol(m As Boolean(,), r As Integer, c As Integer) As Boolean
        Dim a As Boolean = m(r, c) AndAlso Not m(r + 1, c) AndAlso m(r + 2, c) AndAlso m(r + 3, c) AndAlso m(r + 4, c) AndAlso Not m(r + 5, c) AndAlso m(r + 6, c) AndAlso
            Not m(r + 7, c) AndAlso Not m(r + 8, c) AndAlso Not m(r + 9, c) AndAlso Not m(r + 10, c)
        Dim b As Boolean = Not m(r, c) AndAlso Not m(r + 1, c) AndAlso Not m(r + 2, c) AndAlso Not m(r + 3, c) AndAlso
            m(r + 4, c) AndAlso Not m(r + 5, c) AndAlso m(r + 6, c) AndAlso m(r + 7, c) AndAlso m(r + 8, c) AndAlso Not m(r + 9, c) AndAlso m(r + 10, c)
        Return a OrElse b
    End Function

End Class
