Imports System.Text.RegularExpressions
Imports System.Windows
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model

Namespace Rows

    Friend NotInheritable Class HelpRoute

        Private Shared ReadOnly AnchorShape As New Regex("^[a-zA-Z0-9_\-]+$", RegexOptions.Compiled)

        Private Sub New()
        End Sub

        ''' <summary>The anchor of the row that holds the focused element; Nothing outside a row.</summary>
        Friend Shared Function AnchorOf(focused As DependencyObject) As String
            If focused Is Nothing Then Return Nothing
            Return RowHelp.GetAnchor(focused)
        End Function

        ''' <summary>The help id of a page: "surface.page" when the map has that row, else the surface.</summary>
        Friend Shared Function PageHelpId(host As IKitHost, window As WindowSpec, page As PageNode) As String
            If window Is Nothing Then Return Nothing
            Dim surface As String = window.HelpSurface
            If page Is Nothing OrElse host Is Nothing Then Return surface
            Dim dotted As String = surface & "." & If(String.IsNullOrEmpty(page.HelpId), page.Id, page.HelpId)
            Return If(host.HelpExists(dotted, Nothing), dotted, surface)
        End Function

        ''' <summary>The call specification 02 makes: focused is the element with keyboard focus, or Nothing for the page.</summary>
        Friend Shared Sub Open(host As IKitHost, window As WindowSpec, page As PageNode,
                               focused As DependencyObject)
            OpenAnchor(host, window, page, AnchorOf(focused))
        End Sub

        ''' <summary>rowId is the anchor of a row, or Nothing for the page.</summary>
        Friend Shared Sub OpenAnchor(host As IKitHost, window As WindowSpec, page As PageNode, rowId As String)
            If host Is Nothing OrElse window Is Nothing Then Return
            Dim id As String = PageHelpId(host, window, page)
            If Not String.IsNullOrEmpty(rowId) AndAlso AnchorShape.IsMatch(rowId) AndAlso host.HelpExists(id, rowId) Then
                host.OpenHelp(id, rowId)
            Else
                host.OpenHelp(id, Nothing)
            End If
        End Sub

    End Class

End Namespace
