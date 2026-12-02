Imports System.Windows
Imports System.Windows.Markup
Imports System.Windows.Media

Namespace Host

    ''' <summary>The interface language on a window root: direction, font family and language tag, set together so no
    ''' kit window draws its text in another language than the rest. Popups of the window inherit the tag. The tag
    ''' leaves digit shapes of ordinary text elements to the Windows regional settings (FMSWIN-0494).</summary>
    Friend NotInheritable Class KitLanguageSurface

        Private Sub New()
        End Sub

        Friend Shared Sub Apply(window As Window, host As IKitHost)
            If window Is Nothing OrElse host Is Nothing Then Return
            window.FlowDirection = If(host.IsRightToLeft, FlowDirection.RightToLeft, FlowDirection.LeftToRight)
            If Not String.IsNullOrWhiteSpace(host.FontFamilyName) Then
                window.FontFamily = New FontFamily(host.FontFamilyName)
            End If
            If host.UiCulture IsNot Nothing Then
                window.Language = XmlLanguage.GetLanguage(host.UiCulture.IetfLanguageTag)
            End If
        End Sub

    End Class

End Namespace
