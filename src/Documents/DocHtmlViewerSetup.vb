#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System

''' <summary>
''' One-step "convert and show here" onboarding state and switch transitions for doc-html-translate inside the viewer (FMSWIN-0765).
''' </summary>
Public NotInheritable Class DocHtmlViewerSetup
    Public Const ChoiceAsk As String = "ask"
    Public Const ChoiceAccepted As String = "accepted"
    Public Const ChoiceDeclined As String = "declined"

    Private Sub New()
    End Sub

    Public Shared Function IsConfiguredForViewer(preferences As ModernViewerPreferences) As Boolean
        If preferences Is Nothing Then Return False
        Return preferences.DocumentConverterEnabled AndAlso
               preferences.HtmlViewerEnabled AndAlso
               String.Equals(preferences.DocumentResultDestination, "viewer", StringComparison.Ordinal)
    End Function

    Public Shared Function ShouldOfferShowHere(preferences As ModernViewerPreferences, converterAvailable As Boolean) As Boolean
        If preferences Is Nothing OrElse Not converterAvailable Then Return False
        If preferences.DocumentConverterEnabled Then Return False
        Return String.Equals(preferences.DocumentConvertShowHereChoice, ChoiceAsk, StringComparison.Ordinal)
    End Function

    Public Shared Sub AcceptShowHere(preferences As ModernViewerPreferences)
        If preferences Is Nothing Then Return
        preferences.DocumentConverterEnabled = True
        preferences.HtmlViewerEnabled = True
        preferences.DocumentResultDestination = "viewer"
        preferences.DocumentConvertShowHereChoice = ChoiceAccepted
    End Sub

    Public Shared Sub DeclineShowHere(preferences As ModernViewerPreferences)
        If preferences Is Nothing Then Return
        preferences.DocumentConvertShowHereChoice = ChoiceDeclined
    End Sub

    Public Shared Function PlaceholderShowsConvertHere(extension As String, preferences As ModernViewerPreferences, converterAvailable As Boolean) As Boolean
        If Not converterAvailable OrElse Not DocHtmlFormats.IsPlaceholderMainActionExtension(extension) Then Return False
        Return IsConfiguredForViewer(preferences) OrElse ShouldOfferShowHere(preferences, converterAvailable)
    End Function
End Class
#End If
