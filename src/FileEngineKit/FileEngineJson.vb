Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
#If NETFRAMEWORK Then
Imports System.Web.Script.Serialization
#Else
Imports System.Text.Encodings.Web
Imports System.Text.Json
#End If

''' <summary>
''' Portable JSON facade with zero external NuGet dependencies:
''' net48 uses inbox System.Web.Script.Serialization.JavaScriptSerializer;
''' net8.0-windows and net10.0-windows use inbox System.Text.Json mapped to the identical untyped CLR graph.
''' </summary>
Friend Module FileEngineJson

#If NETFRAMEWORK Then
    Private Function CreateSerializer() As JavaScriptSerializer
        Return New JavaScriptSerializer With {
            .MaxJsonLength = Integer.MaxValue
        }
    End Function
#Else
    Private ReadOnly StjOptions As New JsonSerializerOptions With {
        .PropertyNameCaseInsensitive = True,
        .Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    }
#End If

    Friend Function Serialize(value As Object) As String
#If NETFRAMEWORK Then
        Return CreateSerializer().Serialize(value)
#Else
        Return JsonSerializer.Serialize(value, StjOptions)
#End If
    End Function

    Friend Function DeserializeObject(json As String) As Object
        If String.IsNullOrWhiteSpace(json) Then Return Nothing
#If NETFRAMEWORK Then
        Return CreateSerializer().DeserializeObject(json)
#Else
        Using doc As JsonDocument = JsonDocument.Parse(json)
            Return JsonElementToClr(doc.RootElement)
        End Using
#End If
    End Function

    Friend Function TryDeserializeObject(json As String, ByRef value As Object) As Boolean
        value = Nothing
        If String.IsNullOrWhiteSpace(json) Then Return False
        Try
            value = DeserializeObject(json)
            Return value IsNot Nothing
        Catch ex As ArgumentException
            value = Nothing
            Return False
        Catch ex As InvalidOperationException
            value = Nothing
            Return False
#If Not NETFRAMEWORK Then
        Catch ex As JsonException
            value = Nothing
            Return False
#End If
        End Try
    End Function

    Friend Function TryDeserializeDictionary(json As String, ByRef obj As Dictionary(Of String, Object)) As Boolean
        obj = Nothing
        Dim parsed As Object = Nothing
        If Not TryDeserializeObject(json, parsed) Then Return False
        Dim dict As Dictionary(Of String, Object) = TryCast(parsed, Dictionary(Of String, Object))
        If dict Is Nothing Then Return False
        obj = dict
        Return True
    End Function

    Friend Function ExtractLastJsonObject(stdout As String) As String
        If String.IsNullOrWhiteSpace(stdout) Then Return ""
        Dim trimmed As String = stdout.Trim()
        If trimmed.StartsWith("{", StringComparison.Ordinal) AndAlso trimmed.EndsWith("}", StringComparison.Ordinal) Then
            Dim whole As Dictionary(Of String, Object) = Nothing
            If TryDeserializeDictionary(trimmed, whole) Then Return trimmed
        End If
        Dim separators As Char() = New Char() {ChrW(13), ChrW(10)}
        Dim lines As String() = trimmed.Split(separators, StringSplitOptions.RemoveEmptyEntries)
        For i As Integer = lines.Length - 1 To 0 Step -1
            Dim candidate As String = lines(i).Trim()
            If candidate.StartsWith("{", StringComparison.Ordinal) AndAlso candidate.EndsWith("}", StringComparison.Ordinal) Then
                Return candidate
            End If
        Next
        Return ""
    End Function

#If Not NETFRAMEWORK Then
    Private Function JsonElementToClr(element As JsonElement) As Object
        Select Case element.ValueKind
            Case JsonValueKind.Object
                Dim map As New Dictionary(Of String, Object)(StringComparer.Ordinal)
                For Each prop As JsonProperty In element.EnumerateObject()
                    map(prop.Name) = JsonElementToClr(prop.Value)
                Next
                Return map
            Case JsonValueKind.Array
                Dim items As New List(Of Object)()
                For Each child As JsonElement In element.EnumerateArray()
                    items.Add(JsonElementToClr(child))
                Next
                Return items.ToArray()
            Case JsonValueKind.String
                Return element.GetString()
            Case JsonValueKind.Number
                Dim asLong As Long
                If element.TryGetInt64(asLong) Then
                    If asLong >= Integer.MinValue AndAlso asLong <= Integer.MaxValue Then
                        Return CInt(asLong)
                    End If
                    Return asLong
                End If
                Return element.GetDouble()
            Case JsonValueKind.True
                Return True
            Case JsonValueKind.False
                Return False
            Case Else
                Return Nothing
        End Select
    End Function
#End If

    Friend Function TryGetMember(dict As IDictionary(Of String, Object), key As String, ByRef value As Object) As Boolean
        value = Nothing
        If dict Is Nothing OrElse String.IsNullOrEmpty(key) Then Return False
        If dict.TryGetValue(key, value) Then Return True
        For Each kv As KeyValuePair(Of String, Object) In dict
            If String.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase) Then
                value = kv.Value
                Return True
            End If
        Next
        Return False
    End Function

    Friend Function GetString(dict As IDictionary(Of String, Object), key As String, Optional defaultValue As String = "") As String
        Dim raw As Object = Nothing
        If Not TryGetMember(dict, key, raw) OrElse raw Is Nothing Then Return defaultValue
        Dim text As String = TryCast(raw, String)
        If text IsNot Nothing Then Return text
        Return defaultValue
    End Function

    Friend Function GetBoolean(dict As IDictionary(Of String, Object), key As String, Optional defaultValue As Boolean = False) As Boolean
        Dim raw As Object = Nothing
        If Not TryGetMember(dict, key, raw) OrElse raw Is Nothing Then Return defaultValue
        If TypeOf raw Is Boolean Then Return DirectCast(raw, Boolean)
        Return defaultValue
    End Function

    Friend Function TryGetInt32(dict As IDictionary(Of String, Object), key As String, ByRef value As Integer) As Boolean
        value = 0
        Dim raw As Object = Nothing
        If Not TryGetMember(dict, key, raw) OrElse raw Is Nothing Then Return False
        Dim asLong As Long
        If Not TryConvertIntegralValue(raw, asLong) Then Return False
        If asLong < Integer.MinValue OrElse asLong > Integer.MaxValue Then Return False
        value = CInt(asLong)
        Return True
    End Function

    Friend Function TryGetInt64(dict As IDictionary(Of String, Object), key As String, ByRef value As Long) As Boolean
        value = 0L
        Dim raw As Object = Nothing
        If Not TryGetMember(dict, key, raw) OrElse raw Is Nothing Then Return False
        Return TryConvertIntegralValue(raw, value)
    End Function

    Friend Function TryGetDouble(dict As IDictionary(Of String, Object), key As String, ByRef value As Double) As Boolean
        value = 0.0R
        Dim raw As Object = Nothing
        If Not TryGetMember(dict, key, raw) OrElse raw Is Nothing Then Return False
        If TypeOf raw Is Double Then
            Dim d As Double = DirectCast(raw, Double)
            If Double.IsNaN(d) OrElse Double.IsInfinity(d) Then Return False
            value = d
            Return True
        End If
        If TypeOf raw Is Single Then
            Dim f As Single = DirectCast(raw, Single)
            If Single.IsNaN(f) OrElse Single.IsInfinity(f) Then Return False
            value = CDbl(f)
            Return True
        End If
        If TypeOf raw Is Decimal Then
            Dim m As Decimal = DirectCast(raw, Decimal)
            value = CDbl(m)
            If Double.IsNaN(value) OrElse Double.IsInfinity(value) Then
                value = 0.0R
                Return False
            End If
            Return True
        End If
        Dim asLong As Long
        If TryConvertIntegralValue(raw, asLong) Then
            value = CDbl(asLong)
            Return True
        End If
        Return False
    End Function

    Private Function TryConvertIntegralValue(raw As Object, ByRef value As Long) As Boolean
        value = 0L
        If TypeOf raw Is Integer Then
            value = CLng(DirectCast(raw, Integer))
            Return True
        End If
        If TypeOf raw Is Long Then
            value = DirectCast(raw, Long)
            Return True
        End If
        If TypeOf raw Is Short Then
            value = CLng(DirectCast(raw, Short))
            Return True
        End If
        If TypeOf raw Is Byte Then
            value = CLng(DirectCast(raw, Byte))
            Return True
        End If
        If TypeOf raw Is SByte Then
            value = CLng(DirectCast(raw, SByte))
            Return True
        End If
        If TypeOf raw Is UShort Then
            value = CLng(DirectCast(raw, UShort))
            Return True
        End If
        If TypeOf raw Is UInteger Then
            value = CLng(DirectCast(raw, UInteger))
            Return True
        End If
        If TypeOf raw Is ULong Then
            Dim ul As ULong = DirectCast(raw, ULong)
            If ul > CULng(Long.MaxValue) Then Return False
            value = CLng(ul)
            Return True
        End If
        ' Explicitly reject Double, Single, Decimal, String, Boolean, and composite objects.
        Return False
    End Function

    Friend Function GetObject(dict As IDictionary(Of String, Object), key As String) As Dictionary(Of String, Object)
        Dim raw As Object = Nothing
        If Not TryGetMember(dict, key, raw) OrElse raw Is Nothing Then Return Nothing
        Return TryCast(raw, Dictionary(Of String, Object))
    End Function

    Friend Function GetArray(dict As IDictionary(Of String, Object), key As String) As Object()
        Dim raw As Object = Nothing
        If Not TryGetMember(dict, key, raw) OrElse raw Is Nothing Then Return Array.Empty(Of Object)()
        Dim arr As Object() = TryCast(raw, Object())
        If arr IsNot Nothing Then Return arr
        Dim listObj As IList(Of Object) = TryCast(raw, IList(Of Object))
        If listObj IsNot Nothing Then
            Dim copy(listObj.Count - 1) As Object
            listObj.CopyTo(copy, 0)
            Return copy
        End If
        Return Array.Empty(Of Object)()
    End Function

    Friend Function GetStringList(dict As IDictionary(Of String, Object), key As String) As List(Of String)
        Dim result As New List(Of String)()
        Dim arr As Object() = GetArray(dict, key)
        For Each item As Object In arr
            Dim text As String = TryCast(item, String)
            If text IsNot Nothing AndAlso text.Length > 0 Then
                result.Add(text)
            End If
        Next
        Return result
    End Function

End Module
