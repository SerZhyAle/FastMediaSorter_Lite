#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

' FMSWIN-0393 specs/20 slice 20-A3b: the OCR and translation rows of the Settings window, copied from
' Table_Form.Ocr.vb :498-607 (the handlers) and :25 / :590-598 (the mode codes and the opacity functions). Table_Form.Ocr.vb
' is compiled by net48 and is NOT edited (R20-22): the old form keeps its own copy, the page `ocr` calls this class.
' Pure: no control, no window. Main_Form is not named - the caller wires the ports (see OcrEditorPorts).

''' <summary>
''' The five hooks of <see cref="OcrSettingsEditor"/> into the running viewer. The caller wires them to
''' <c>Main_Form.EnsureOcrSettings</c>, <c>Main_Form.OnOcrSettingsEditedFromSettingsWindow</c>,
''' <c>Sub() Main_Form.ClearOcrResultCache()</c>, <c>Main_Form.SetOcrOverlayVisibility</c> and
''' <c>Main_Form.MarkSettingsDirty</c>; a fact wires them to counters. A port left Nothing is a call that does nothing.
''' </summary>
Friend NotInheritable Class OcrEditorPorts

    ''' <summary>The live settings object (<c>Main_Form.EnsureOcrSettings</c>).</summary>
    Friend Property Settings As Func(Of OcrTranslateSettings)

    ''' <summary>"Settings were edited": (reloadEngine, refreshOverlay) (<c>OnOcrSettingsEditedFromSettingsWindow</c>).</summary>
    Friend Property Edited As Action(Of Boolean, Boolean)

    ''' <summary>Drops the cached recognition results (<c>ClearOcrResultCache</c>).</summary>
    Friend Property ClearResults As Action

    ''' <summary>Shows or hides the OCR overlay (<c>SetOcrOverlayVisibility</c>).</summary>
    Friend Property SetOverlayVisible As Action(Of Boolean)

    ''' <summary>Marks the preferences as changed (<c>MarkSettingsDirty</c>).</summary>
    Friend Property MarkDirty As Action

End Class

''' <summary>
''' One read and one write member per OCR / translation row. A write edits the live <see cref="OcrTranslateSettings"/>
''' and then calls the one port the old handler called, with the same flags. The API key is write-only: only
''' <see cref="HasApiKey"/> reads it (a secret is never shown in clear), and no member returns it.
''' </summary>
Friend NotInheritable Class OcrSettingsEditor

    ' OCR page-mode codes, aligned with the old cmbOcrMode item order (Table_Form.Ocr.vb :25).
    Private Shared ReadOnly OcrModeCodes As String() = {"auto", "block", "sparse", "line", "vertical"}

    Private ReadOnly _ports As OcrEditorPorts

    Friend Sub New(ports As OcrEditorPorts)
        _ports = If(ports, New OcrEditorPorts())
    End Sub

    Private Function Live() As OcrTranslateSettings
        Dim source As Func(Of OcrTranslateSettings) = _ports.Settings
        Return If(source Is Nothing, Nothing, source())
    End Function

    Private Sub RaiseEdited(reloadEngine As Boolean, refreshOverlay As Boolean)
        Dim edited As Action(Of Boolean, Boolean) = _ports.Edited
        If edited IsNot Nothing Then edited(reloadEngine, refreshOverlay)
    End Sub

    Private Sub RaiseClearResults()
        Dim clear As Action = _ports.ClearResults
        If clear IsNot Nothing Then clear()
    End Sub

    ' --- reads --------------------------------------------------------------------------------------------------------

    Friend Function ReadEnabled() As Boolean
        Dim s As OcrTranslateSettings = Live()
        Return s IsNot Nothing AndAlso s.Enabled
    End Function

    Friend Function ReadAuto() As Boolean
        Dim s As OcrTranslateSettings = Live()
        Return s IsNot Nothing AndAlso s.AutoMode
    End Function

    Friend Function ReadProvider() As String
        Dim s As OcrTranslateSettings = Live()
        Return If(s Is Nothing, String.Empty, If(s.Provider, String.Empty))
    End Function

    Friend Function ReadEndpoint() As String
        Dim s As OcrTranslateSettings = Live()
        Return If(s Is Nothing, String.Empty, If(s.Endpoint, String.Empty))
    End Function

    Friend Function ReadModel() As String
        Dim s As OcrTranslateSettings = Live()
        Return If(s Is Nothing, String.Empty, If(s.OllamaModel, String.Empty))
    End Function

    ''' <summary>True when a key is stored. The key itself is never returned.</summary>
    Friend Function HasApiKey() As Boolean
        Dim s As OcrTranslateSettings = Live()
        Return s IsNot Nothing AndAlso Not String.IsNullOrEmpty(s.ApiKey)
    End Function

    Friend Function ReadSource() As String
        Dim s As OcrTranslateSettings = Live()
        Return If(s Is Nothing, "auto", If(s.SourceLang, "auto"))
    End Function

    Friend Function ReadQuality() As String
        Dim s As OcrTranslateSettings = Live()
        Return If(s Is Nothing, "fast", If(s.OcrModelQuality, "fast"))
    End Function

    Friend Function ReadMode() As String
        Dim s As OcrTranslateSettings = Live()
        Return If(s Is Nothing, "auto", If(s.OcrPageMode, "auto"))
    End Function

    Friend Function ReadTarget() As String
        Dim s As OcrTranslateSettings = Live()
        Return If(s Is Nothing, "en", If(s.TargetLang, "en"))
    End Function

    ''' <summary>The overlay opacity as the slider's percent (30..100).</summary>
    Friend Function ReadOpacityPercent() As Integer
        Dim s As OcrTranslateSettings = Live()
        Return If(s Is Nothing, 100, AlphaToOpacityPercent(s.OverlayOpacity))
    End Function

    Friend Function ReadDiskCache() As Boolean
        Dim s As OcrTranslateSettings = Live()
        Return s IsNot Nothing AndAlso s.DiskCache
    End Function

    ' --- writes (Table_Form.Ocr.vb :498-607) --------------------------------------------------------------------------

    Friend Sub WriteEnabled(value As Boolean)
        Dim s As OcrTranslateSettings = Live()
        If s Is Nothing Then Return
        s.Enabled = value
        RaiseEdited(False, True)
    End Sub

    Friend Sub WriteAuto(value As Boolean)
        Dim s As OcrTranslateSettings = Live()
        If s Is Nothing Then Return
        s.AutoMode = value
        RaiseEdited(False, True)
    End Sub

    ''' <summary>Only the overlay port; no settings field holds this flag.</summary>
    Friend Sub WriteOverlayVisible(value As Boolean)
        If Live() Is Nothing Then Return
        Dim show As Action(Of Boolean) = _ports.SetOverlayVisible
        If show IsNot Nothing Then show(value)
    End Sub

    ''' <summary>Writes the provider; the model list refresh that follows is the page's.</summary>
    Friend Sub WriteProvider(value As String)
        Dim s As OcrTranslateSettings = Live()
        If s Is Nothing Then Return
        s.Provider = If(value, String.Empty)
        RaiseEdited(False, True)
    End Sub

    ''' <summary>Writes the trimmed endpoint. Returns an empty string when it was written or unchanged, otherwise the
    ''' sentence for the field's error line (then nothing is written and no port is called).</summary>
    Friend Function WriteEndpoint(value As String) As String
        Dim s As OcrTranslateSettings = Live()
        If s Is Nothing Then Return String.Empty
        Dim endpoint As String = If(value, String.Empty).Trim()
        If Not SettingsSearchRules.IsServiceEndpoint(endpoint) Then
            Return Localization.T("Укажите полный адрес HTTP или HTTPS.")
        End If
        If String.Equals(s.Endpoint, endpoint, StringComparison.Ordinal) Then Return String.Empty
        s.Endpoint = endpoint
        RaiseClearResults()
        Return String.Empty
    End Function

    Friend Sub WriteModel(value As String)
        Dim s As OcrTranslateSettings = Live()
        If s Is Nothing Then Return
        s.OllamaModel = If(value, String.Empty).Trim()
    End Sub

    Friend Sub WriteApiKey(value As String)
        Dim s As OcrTranslateSettings = Live()
        If s Is Nothing Then Return
        Dim key As String = If(value, String.Empty)
        If String.Equals(s.ApiKey, key, StringComparison.Ordinal) Then Return
        s.ApiKey = key
        RaiseClearResults()
    End Sub

    Friend Sub WriteSource(value As String)
        Dim s As OcrTranslateSettings = Live()
        If s Is Nothing Then Return
        s.SourceLang = If(String.IsNullOrEmpty(value), "auto", value)
        RaiseEdited(False, True)
    End Sub

    ''' <summary><c>fast</c> or <c>best</c>; anything else is <c>fast</c>.</summary>
    Friend Sub WriteQuality(value As String)
        Dim s As OcrTranslateSettings = Live()
        If s Is Nothing Then Return
        s.OcrModelQuality = If(String.Equals(value, "best", StringComparison.Ordinal), "best", "fast")
        RaiseEdited(True, True)
    End Sub

    ''' <summary>One of <c>auto</c>, <c>block</c>, <c>sparse</c>, <c>line</c>, <c>vertical</c>; anything else is <c>auto</c>.</summary>
    Friend Sub WriteMode(value As String)
        Dim s As OcrTranslateSettings = Live()
        If s Is Nothing Then Return
        s.OcrPageMode = If(Array.IndexOf(OcrModeCodes, value) >= 0, value, "auto")
        RaiseEdited(True, True)
    End Sub

    Friend Sub WriteTarget(value As String)
        Dim s As OcrTranslateSettings = Live()
        If s Is Nothing Then Return
        s.TargetLang = If(String.IsNullOrEmpty(value), "en", value)
        RaiseEdited(False, True)
    End Sub

    ''' <summary>Stores the slider's percent (clamped to 30..100) as an alpha.</summary>
    Friend Sub WriteOpacityPercent(percent As Integer)
        Dim s As OcrTranslateSettings = Live()
        If s Is Nothing Then Return
        s.OverlayOpacity = OpacityPercentToAlpha(percent)
        RaiseEdited(False, False)
    End Sub

    Friend Sub WriteDiskCache(value As Boolean)
        Dim s As OcrTranslateSettings = Live()
        If s Is Nothing Then Return
        s.DiskCache = value
        Dim dirty As Action = _ports.MarkDirty
        If dirty IsNot Nothing Then dirty()
    End Sub

    ' --- the opacity functions (Table_Form.Ocr.vb :590-598) -----------------------------------------------------------

    Private Shared Function AlphaToOpacityPercent(alpha As Integer) As Integer
        Dim percent As Integer = CInt(Math.Round(OcrTranslateSettings.ClampOpacity(alpha) * 100.0 / 255.0))
        Return Math.Max(30, Math.Min(100, percent))
    End Function

    Private Shared Function OpacityPercentToAlpha(percent As Integer) As Integer
        Dim clamped As Integer = Math.Max(30, Math.Min(100, percent))
        Return OcrTranslateSettings.ClampOpacity(CInt(Math.Round(clamped * 255.0 / 100.0)))
    End Function

End Class
#End If
