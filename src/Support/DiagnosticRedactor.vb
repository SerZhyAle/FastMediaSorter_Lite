#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports Sza.DiagnosticsKit

''' <summary>DIAGNOSTIC-REPORT sections 7, 8 C and 10. Delegates redaction to Sza.DiagnosticsKit.DiagnosticRedactor;
''' keeps per-stream PEM state and the temporary scalar oldPin/newPin rule (win-suite:WINSUT-0262).
''' One instance per ordered log stream; export starts at byte zero so a PEM body cannot become a raw tail after compaction.</summary>
Public NotInheritable Class DiagnosticRedactor
    Private inPrivateKey As Boolean
    Private ReadOnly inner As Sza.DiagnosticsKit.DiagnosticRedactor
    Private Shared ReadOnly SharedInner As Sza.DiagnosticsKit.DiagnosticRedactor = BuildSharedInner()
    Private Shared ReadOnly KeyBegin As Regex = CreatePattern("-----BEGIN [A-Z0-9 ]*PRIVATE KEY(?: BLOCK)?-----")
    Private Shared ReadOnly KeyEnd As Regex = CreatePattern("-----END [A-Z0-9 ]*PRIVATE KEY(?: BLOCK)?-----")
    ' Temporary parity adapter for win-suite:WINSUT-0262: Sza.DiagnosticsKit 26.1227.1529 matches
    ' oldPin/newPin in ExactNames (structured keys) but not as free-text scalar assignments.
    Private Shared ReadOnly LegacyPinAssignment As Regex = CreatePattern(
        "(?<prefix>(?<![A-Za-z0-9_-])[""']?(?:old|new)[_-]?pin[""']?\s*[:=]\s*)(?:(?<dq>""(?:\\.|[^\\""\r\n])*"")|(?<sq>'(?:\\.|[^\\'\r\n])*')|(?![""'\[{])[^\s&;,}\]""']+)")

    Public Sub New()
        inner = SharedInner
    End Sub

    ''' <summary>Shared Sza.DiagnosticsKit redactor carrying host parity rules (win-suite:WINSUT-0262).</summary>
    Friend Shared ReadOnly Property KitRedactor As Sza.DiagnosticsKit.DiagnosticRedactor
        Get
            Return SharedInner
        End Get
    End Property

    Friend Sub New(configure As Action(Of RedactionOptions))
        Dim options As New RedactionOptions()
        options.AddLineRule(AddressOf RedactLegacyPins)
        If configure IsNot Nothing Then configure(options)
        inner = New Sza.DiagnosticsKit.DiagnosticRedactor(options)
    End Sub

    Private Shared Function CreatePattern(expression As String) As Regex
        Return New Regex(expression, RegexOptions.IgnoreCase Or RegexOptions.CultureInvariant Or RegexOptions.Compiled, TimeSpan.FromMilliseconds(250))
    End Function

    Private Shared Function BuildSharedInner() As Sza.DiagnosticsKit.DiagnosticRedactor
        Dim options As New RedactionOptions()
        options.AddLineRule(AddressOf RedactLegacyPins)
        Return New Sza.DiagnosticsKit.DiagnosticRedactor(options)
    End Function

    Private Shared Function RedactLegacyPins(line As String) As String
        If line.IndexOf("pin", StringComparison.OrdinalIgnoreCase) < 0 Then Return line
        Return LegacyPinAssignment.Replace(line, Function(m)
                                                     If m.Groups("dq").Success Then
                                                         Return m.Groups("prefix").Value & """" & Sza.DiagnosticsKit.DiagnosticRedactor.RedactedToken & """"
                                                     End If
                                                     If m.Groups("sq").Success Then
                                                         Return m.Groups("prefix").Value & "'" & Sza.DiagnosticsKit.DiagnosticRedactor.RedactedToken & "'"
                                                     End If
                                                     Return m.Groups("prefix").Value & Sza.DiagnosticsKit.DiagnosticRedactor.RedactedToken
                                                 End Function)
    End Function

    Public Function RedactLine(line As String) As String
        If line Is Nothing Then Return ""
        Try
            Dim hasKeyMarker = line.IndexOf("PRIVATE KEY", StringComparison.OrdinalIgnoreCase) >= 0
            Dim begins = hasKeyMarker AndAlso KeyBegin.IsMatch(line)
            Dim ends = hasKeyMarker AndAlso KeyEnd.IsMatch(line)
            If inPrivateKey OrElse begins Then
                Dim wasInside = inPrivateKey
                inPrivateKey = Not ends
                Return If(wasInside, "", Sza.DiagnosticsKit.DiagnosticRedactor.RedactedToken)
            End If
        Catch ex As RegexMatchTimeoutException
            Return DiagnosticMarkers.FormatRedactionTimeout(Encoding.UTF8.GetByteCount(line))
        End Try
        Return inner.RedactLine(line)
    End Function

    Public Function Redact(text As String) As String
        If String.IsNullOrEmpty(text) Then Return If(text, "")
        If Not inPrivateKey AndAlso text.IndexOf("PRIVATE KEY", StringComparison.OrdinalIgnoreCase) < 0 Then
            Dim trimmed = text.TrimStart()
            If trimmed.Length > 0 AndAlso (trimmed(0) = "{"c OrElse trimmed(0) = "["c) Then
                Return inner.RedactDocument(text)
            End If
        End If
        Dim result As New StringBuilder()
        Using reader As New StringReader(text)
            Dim line = reader.ReadLine()
            While line IsNot Nothing
                If result.Length > 0 Then result.Append(vbLf)
                result.Append(RedactLine(line))
                line = reader.ReadLine()
            End While
        End Using
        Return result.ToString()
    End Function

    Public Shared Function Clean(text As String) As String
        Return New DiagnosticRedactor().Redact(text)
    End Function
End Class

''' <summary>Trace.Write fragments are buffered until a complete line exists; flushing cannot expose a partial credential.</summary>
Friend NotInheritable Class DiagnosticTextWriter
    Inherits TextWriter
    Private ReadOnly inner As TextWriter
    Private ReadOnly redactor As DiagnosticRedactor
    Private ReadOnly gate As Object
    Private ReadOnly pending As New StringBuilder()

    Friend Sub New(inner As TextWriter, redactor As DiagnosticRedactor, gate As Object)
        Me.inner = inner
        Me.redactor = redactor
        Me.gate = gate
    End Sub

    Public Overrides ReadOnly Property Encoding As Encoding
        Get
            Return inner.Encoding
        End Get
    End Property

    Public Overrides Sub Write(value As String)
        If value Is Nothing Then Return
        SyncLock gate
            For Each c In value
                If c = ChrW(10) Then
                    Dim clean = redactor.RedactLine(pending.ToString().TrimEnd(ChrW(13)))
                    inner.WriteLine(If(dropping, DiagnosticMarkers.FormatOmitted(DiagnosticMarkers.ReasonOversizedUntrusted, droppedBytes), clean))
                    pending.Clear()
                    dropping = False
                    droppedBytes = 0
                Else
                    pending.Append(c)
                    droppedBytes += Encoding.UTF8.GetByteCount(c.ToString())
                    If pending.Length >= 65536 Then
                        ' Preserve PEM state, including a marker split between fragments, without retaining an unbounded line.
                        redactor.RedactLine(pending.ToString())
                        Dim boundary = pending.ToString(pending.Length - 80, 80)
                        pending.Clear()
                        pending.Append(boundary)
                        dropping = True
                    End If
                End If
            Next
        End SyncLock
    End Sub

    Private dropping As Boolean
    Private droppedBytes As Long

    Public Overrides Sub Write(value As Char)
        Write(value.ToString())
    End Sub

    Public Overrides Sub WriteLine()
        Write(vbLf)
    End Sub

    Public Overrides Sub WriteLine(value As String)
        Write(If(value, "") & vbLf)
    End Sub

    Public Overrides Sub Flush()
        SyncLock gate
            inner.Flush()
        End SyncLock
    End Sub
End Class
#End If
