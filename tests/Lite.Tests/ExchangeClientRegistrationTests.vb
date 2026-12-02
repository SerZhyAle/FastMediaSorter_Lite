#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Text.Json
Imports System.Threading
Imports System.Windows.Forms
Imports Xunit

<Collection("AppFileLogger")>
Public Class ExchangeClientRegistrationTests
    <Theory>
    <InlineData("Abcdefgh1", -1)>
    <InlineData("Abcdefg1", 0)>
    Public Sub An_Astral_Character_Counts_As_One_Password_Character(prefix As String, expected As Integer)
        Assert.Equal(expected, ExchangePasswordVerdict.Of(prefix & Char.ConvertFromUtf32(&H1F600)))
    End Sub

    <Fact>
    Public Sub Viewer_Password_Precheck_Agrees_With_The_Server_Vectors()
        Dim root As New DirectoryInfo(AppContext.BaseDirectory)
        While root IsNot Nothing AndAlso Not File.Exists(Path.Combine(root.FullName, "FastMediaSorter.sln"))
            root = root.Parent
        End While
        Assert.NotNull(root)
        Using doc As JsonDocument = JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName, "exchange-server", "internal", "password", "testdata", "password-policy.json")))
            For Each row As JsonElement In doc.RootElement.EnumerateArray()
                Assert.Equal(row.GetProperty("accept").GetBoolean(), ExchangePasswordVerdict.Of(row.GetProperty("password").GetString()) = -1)
            Next
        End Using
    End Sub
End Class
#End If
