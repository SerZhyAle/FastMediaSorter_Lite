#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization

''' <summary>
''' The choices behind the language, theme and scale rows of the Settings window, and the rule that
''' turns a chosen scale into the two stored values. Copied from <c>Table_Form.ExpandedSettings.vb</c>
''' (<c>AddInterfaceScaleRow</c>, <c>AddUiLanguageRow</c>, <c>AddUiThemeRow</c>); every Russian key is
''' the old one. Pure: no window, no registry.
''' </summary>
Friend NotInheritable Class InterfaceChoices

    Private Sub New()
    End Sub

    ''' <summary>The id of the read-only item that shows an old absolute scale (96 DPI percent).</summary>
    Friend Const LegacyScaleId As String = "legacy"

    ''' <summary>Every shipped interface language by its endonym, in the order of <c>Localization.Codes</c>;
    ''' the image id is <c>flag.&lt;code&gt;</c>.</summary>
    Friend Shared Function Languages() As (Code As String, Endonym As String, Image As String)()
        Dim result As New List(Of (Code As String, Endonym As String, Image As String))()
        For index As Integer = 0 To Localization.Codes.Length - 1
            result.Add((Localization.Codes(index), Localization.Names(index), "flag." & Localization.Codes(index)))
        Next
        Return result.ToArray()
    End Function

    ''' <summary>The application theme choices: <c>system</c>, <c>light</c>, <c>dark</c>.</summary>
    Friend Shared Function Themes() As (Id As String, Text As String)()
        Return {("system", Localization.T("Как в системе")),
                ("light", Localization.T("Светлая")),
                ("dark", Localization.T("Тёмная"))}
    End Function

    ''' <summary>The six scale items, plus the read-only <c>legacy</c> item while the old absolute percent
    ''' is stored and the relative one is 0.</summary>
    Friend Shared Function ScaleItems(prefs As ModernViewerPreferences) As (Id As String, Text As String)()
        Dim items As New List(Of (Id As String, Text As String))() From {
            ("0", Localization.T("Системный")),
            ("90", "90 %"),
            ("100", "100 %"),
            ("110", "110 %"),
            ("125", "125 %"),
            ("150", "150 %")}
        If prefs IsNot Nothing AndAlso HasLegacyScale(prefs) Then
            items.Add((LegacyScaleId, prefs.InterfaceScalePercent.ToString(CultureInfo.CurrentCulture) & " % (96 DPI)"))
        End If
        Return items.ToArray()
    End Function

    ''' <summary>The id of the item the stored values select: <c>legacy</c>, else the relative percent when
    ''' it is one of the six, else <c>0</c>.</summary>
    Friend Shared Function ScaleId(prefs As ModernViewerPreferences) As String
        If prefs Is Nothing Then Return "0"
        If HasLegacyScale(prefs) Then Return LegacyScaleId
        Dim current As String = prefs.InterfaceScaleRelativePercent.ToString(CultureInfo.InvariantCulture)
        For Each item As (Id As String, Text As String) In ScaleItems(prefs)
            If String.Equals(item.Id, current, StringComparison.Ordinal) Then Return item.Id
        Next
        Return "0"
    End Function

    ''' <summary>Stores a chosen scale: <c>legacy</c> changes nothing; any other id sets the relative percent
    ''' (normalized) and clears the absolute one.</summary>
    Friend Shared Sub WriteScale(prefs As ModernViewerPreferences, id As String)
        If prefs Is Nothing Then Return
        If String.Equals(id, LegacyScaleId, StringComparison.Ordinal) Then Return
        Dim percent As Integer = Integer.Parse(id, CultureInfo.InvariantCulture)
        prefs.InterfaceScaleRelativePercent = UiScale.NormalizePercent(percent)
        prefs.InterfaceScalePercent = 0
    End Sub

    Private Shared Function HasLegacyScale(prefs As ModernViewerPreferences) As Boolean
        Return prefs.InterfaceScalePercent > 0 AndAlso prefs.InterfaceScaleRelativePercent = 0
    End Function

End Class
#End If
