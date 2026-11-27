#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Reflection
Imports Xunit

''' <summary>
''' The OCR and translation rows without a form (FMSWIN-0393 specs/20 slice 20-A3b): each write calls the one port the old
''' handler called, with the flags of the table; the API key is write-only.
''' </summary>
Public Class OcrSettingsEditorTests

    Private NotInheritable Class Rig
        Friend ReadOnly Settings As New OcrTranslateSettings()
        Friend ReadOnly Calls As New List(Of String)
        Friend ReadOnly Editor As OcrSettingsEditor

        Friend Sub New()
            Dim ports As New OcrEditorPorts With {
                .Settings = Function() Settings,
                .Edited = Sub(reload As Boolean, refresh As Boolean) Calls.Add("edited:" & reload.ToString() & "," & refresh.ToString()),
                .ClearResults = Sub() Calls.Add("clear"),
                .SetOverlayVisible = Sub(v As Boolean) Calls.Add("overlay:" & v.ToString()),
                .MarkDirty = Sub() Calls.Add("dirty")
            }
            Editor = New OcrSettingsEditor(ports)
        End Sub
    End Class

    <Fact>
    Public Sub Each_write_calls_its_port_once_with_the_flags_of_the_table()
        Dim r As New Rig()

        r.Editor.WriteEnabled(True)
        Assert.True(r.Settings.Enabled)
        Assert.Equal(New String() {"edited:False,True"}, r.Calls.ToArray())

        r.Calls.Clear()
        r.Editor.WriteAuto(True)
        Assert.True(r.Settings.AutoMode)
        Assert.Equal(New String() {"edited:False,True"}, r.Calls.ToArray())

        r.Calls.Clear()
        r.Editor.WriteOverlayVisible(True)
        Assert.Equal(New String() {"overlay:True"}, r.Calls.ToArray())

        r.Calls.Clear()
        r.Editor.WriteProvider("libretranslate")
        Assert.Equal("libretranslate", r.Settings.Provider)
        Assert.Equal(New String() {"edited:False,True"}, r.Calls.ToArray())

        r.Calls.Clear()
        r.Editor.WriteModel("  llama3.2  ")
        Assert.Equal("llama3.2", r.Settings.OllamaModel)
        Assert.Empty(r.Calls)

        r.Calls.Clear()
        r.Editor.WriteSource("rus")
        Assert.Equal("rus", r.Settings.SourceLang)
        Assert.Equal(New String() {"edited:False,True"}, r.Calls.ToArray())

        r.Calls.Clear()
        r.Editor.WriteQuality("best")
        Assert.Equal("best", r.Settings.OcrModelQuality)
        Assert.Equal(New String() {"edited:True,True"}, r.Calls.ToArray())

        r.Calls.Clear()
        r.Editor.WriteMode("vertical")
        Assert.Equal("vertical", r.Settings.OcrPageMode)
        Assert.Equal(New String() {"edited:True,True"}, r.Calls.ToArray())

        r.Calls.Clear()
        r.Editor.WriteMode("bogus")
        Assert.Equal("auto", r.Settings.OcrPageMode)

        r.Calls.Clear()
        r.Editor.WriteTarget("de")
        Assert.Equal("de", r.Settings.TargetLang)
        Assert.Equal(New String() {"edited:False,True"}, r.Calls.ToArray())

        r.Calls.Clear()
        r.Editor.WriteOpacityPercent(80)
        Assert.Equal(New String() {"edited:False,False"}, r.Calls.ToArray())

        r.Calls.Clear()
        r.Editor.WriteDiskCache(False)
        Assert.False(r.Settings.DiskCache)
        Assert.Equal(New String() {"dirty"}, r.Calls.ToArray())
    End Sub

    <Fact>
    Public Sub A_valid_endpoint_is_trimmed_stored_and_clears_the_results_once()
        Dim r As New Rig()
        Dim answer As String = r.Editor.WriteEndpoint("  http://localhost:11434  ")
        Assert.Equal(String.Empty, answer)
        Assert.Equal("http://localhost:11434", r.Settings.Endpoint)
        Assert.Equal(New String() {"clear"}, r.Calls.ToArray())

        r.Calls.Clear()
        r.Editor.WriteEndpoint("http://localhost:11434")
        Assert.Empty(r.Calls)
    End Sub

    <Fact>
    Public Sub An_endpoint_that_is_not_http_writes_nothing_calls_nothing_and_returns_the_sentence()
        Dim r As New Rig()
        r.Settings.Endpoint = "http://keep:1"
        Dim answer As String = r.Editor.WriteEndpoint("ftp://x")
        Assert.Equal(Localization.T("Укажите полный адрес HTTP или HTTPS."), answer)
        Assert.Equal("http://keep:1", r.Settings.Endpoint)
        Assert.Empty(r.Calls)
    End Sub

    <Fact>
    Public Sub The_same_api_key_calls_nothing_and_a_new_one_clears_the_results()
        Dim r As New Rig()
        r.Settings.ApiKey = "same"
        r.Editor.WriteApiKey("same")
        Assert.Empty(r.Calls)

        r.Editor.WriteApiKey("other")
        Assert.Equal("other", r.Settings.ApiKey)
        Assert.Equal(New String() {"clear"}, r.Calls.ToArray())
    End Sub

    <Fact>
    Public Sub No_member_returns_the_api_key()
        Dim r As New Rig()
        Const planted As String = "sk-PLANTED-0123456789"
        r.Settings.ApiKey = planted
        Assert.True(r.Editor.HasApiKey())

        For Each m As MethodInfo In GetType(OcrSettingsEditor).GetMethods(BindingFlags.Instance Or BindingFlags.Public Or BindingFlags.NonPublic)
            If m.DeclaringType IsNot GetType(OcrSettingsEditor) Then Continue For
            If m.GetParameters().Length <> 0 Then Continue For
            Dim result As Object = m.Invoke(r.Editor, Nothing)
            Dim text As String = TryCast(result, String)
            If text IsNot Nothing Then Assert.DoesNotContain(planted, text)
        Next
        For Each p As PropertyInfo In GetType(OcrSettingsEditor).GetProperties(BindingFlags.Instance Or BindingFlags.Public Or BindingFlags.NonPublic)
            Assert.NotEqual(GetType(String), p.PropertyType)
        Next
    End Sub

    <Fact>
    Public Sub An_opacity_of_ten_percent_stores_the_alpha_of_thirty_percent()
        Dim r As New Rig()
        r.Editor.WriteOpacityPercent(10)
        Assert.Equal(30, r.Editor.ReadOpacityPercent())
        Assert.InRange(r.Settings.OverlayOpacity, 76, 77)
        r.Editor.WriteOpacityPercent(100)
        Assert.Equal(255, r.Settings.OverlayOpacity)
        Assert.Equal(100, r.Editor.ReadOpacityPercent())
    End Sub

    <Fact>
    Public Sub A_missing_port_is_a_call_that_does_nothing()
        Dim settings As New OcrTranslateSettings()
        Dim editor As New OcrSettingsEditor(New OcrEditorPorts With {.Settings = Function() settings})
        editor.WriteEnabled(True)
        editor.WriteApiKey("k")
        editor.WriteDiskCache(False)
        editor.WriteOverlayVisible(True)
        Assert.True(settings.Enabled)
        Assert.True(editor.HasApiKey())
    End Sub

End Class
#End If
