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
    ''' Writes and reads canonical RFC-4180 CSV files under STREAM-BANK specifications,
    ''' delegating formatting and parsing to <see cref="StreamBankTable"/> and <see cref="Rfc4180Csv"/>.
    ''' Output is UTF-8 without BOM, every field double-quoted, CRLF line endings.
    ''' </summary>
    Friend Module StreamCsvWriter

        Public ReadOnly Utf8NoBom As New UTF8Encoding(False)

        ''' <summary>
        ''' Converts producer rows into a <see cref="StreamBankTable"/> in canonical producer column order.
        ''' </summary>
        Friend Function ToTable(rows As IEnumerable(Of StreamCatalogRow)) As StreamBankTable
            Dim columns = StreamBankTable.ProducerColumns
            Dim tableRows As New List(Of IReadOnlyList(Of String))()
            For Each row In rows
                Dim cells(columns.Count - 1) As String
                For i As Integer = 0 To columns.Count - 1
                    cells(i) = If(row.GetFieldValue(columns(i)), String.Empty)
                Next
                tableRows.Add(cells)
            Next
            Return New StreamBankTable(columns, tableRows)
        End Function

        ''' <summary>
        ''' Writes the collection of stream rows to a CSV stream in STREAM-BANK producer order.
        ''' </summary>
        Public Sub WriteCsv(rows As IEnumerable(Of StreamCatalogRow), destinationStream As Stream)
            Dim bytes As Byte() = Utf8NoBom.GetBytes(ToTable(rows).ToCsv())
            destinationStream.Write(bytes, 0, bytes.Length)
            destinationStream.Flush()
        End Sub

        ''' <summary>
        ''' Parses an RFC-4180 CSV stream into a list of field arrays, detecting and stripping an
        ''' optional UTF-8 BOM before delegating parsing to <see cref="Rfc4180Csv.Parse"/>.
        ''' </summary>
        Public Function ParseRfc4180(csvStream As Stream, ByRef hasBom As Boolean) As List(Of List(Of String))
            hasBom = False

            ' Check and strip UTF-8 BOM
            Dim pos = csvStream.Position
            Dim bomCheck(2) As Byte
            Dim bytesRead = csvStream.Read(bomCheck, 0, 3)
            If bytesRead = 3 AndAlso bomCheck(0) = &HEF AndAlso bomCheck(1) = &HBB AndAlso bomCheck(2) = &HBF Then
                hasBom = True
            Else
                csvStream.Position = pos
            End If

            Dim text As String
            Using reader As New StreamReader(csvStream, Encoding.UTF8, detectEncodingFromByteOrderMarks:=False, bufferSize:=4096, leaveOpen:=True)
                text = reader.ReadToEnd()
            End Using

            Dim parsed = Rfc4180Csv.Parse(text)
            Dim result As New List(Of List(Of String))(parsed.Count)
            For Each row In parsed
                result.Add(New List(Of String)(row))
            Next
            Return result
        End Function

    End Module

End Namespace
#End If
