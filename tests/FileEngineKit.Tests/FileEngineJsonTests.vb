Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports Sza.FileEngineKit
Imports Xunit

Public NotInheritable Class FileEngineJsonTests

    <Fact>
    Public Sub SerializeAndDeserializeRoundTripMatchesUntypedGraph()
        Dim payload As New Dictionary(Of String, Object)(StringComparer.Ordinal) From {
            {"name", "пример"},
            {"count", 42},
            {"enabled", True},
            {"items", New Object() {"a", "b"}}
        }

        Dim json As String = FileEngineJson.Serialize(payload)
        Dim parsed As Dictionary(Of String, Object) = Nothing

        Assert.True(FileEngineJson.TryDeserializeDictionary(json, parsed))
        Assert.Equal("пример", FileEngineJson.GetString(parsed, "NAME"))
        Assert.True(FileEngineJson.GetBoolean(parsed, "enabled"))

        Dim count As Integer
        Assert.True(FileEngineJson.TryGetInt32(parsed, "count", count))
        Assert.Equal(42, count)

        Dim items As List(Of String) = FileEngineJson.GetStringList(parsed, "items")
        Assert.Equal(2, items.Count)
        Assert.Equal("a", items(0))
        Assert.Equal("b", items(1))
    End Sub

    <Fact>
    Public Sub TryGetInt32RejectsNonIntegralAndNonNumericValues()
        Dim json As String = "{""ok"":1,""big"":3000000000,""frac"":1.5,""zeroFloat"":1.0,""str"":""1"",""bool"":true}"
        Dim dict As Dictionary(Of String, Object) = Nothing
        Assert.True(FileEngineJson.TryDeserializeDictionary(json, dict))

        Dim value As Integer
        Assert.True(FileEngineJson.TryGetInt32(dict, "ok", value))
        Assert.Equal(1, value)

        Assert.False(FileEngineJson.TryGetInt32(dict, "big", value))
        Assert.False(FileEngineJson.TryGetInt32(dict, "frac", value))
        Assert.False(FileEngineJson.TryGetInt32(dict, "zeroFloat", value))
        Assert.False(FileEngineJson.TryGetInt32(dict, "str", value))
        Assert.False(FileEngineJson.TryGetInt32(dict, "bool", value))

        Dim bigValue As Long
        Assert.True(FileEngineJson.TryGetInt64(dict, "big", bigValue))
        Assert.Equal(3000000000L, bigValue)
    End Sub

    <Fact>
    Public Sub ExtractLastJsonObjectHandlesNoisyStdoutAndPrettyObject()
        Dim noisy As String = "warning: banner" & Environment.NewLine & "{""cliVersion"":""1.2""}"
        Assert.Equal("{""cliVersion"":""1.2""}", FileEngineJson.ExtractLastJsonObject(noisy))

        Dim pretty As String = "{" & Environment.NewLine & "  ""cliVersion"": ""1.2""" & Environment.NewLine & "}"
        Assert.Equal(pretty, FileEngineJson.ExtractLastJsonObject(pretty))

        Assert.Equal("", FileEngineJson.ExtractLastJsonObject("not json at all"))
    End Sub

End Class
