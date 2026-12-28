Imports System.Text.RegularExpressions
Imports System.Windows
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Rows

    Friend NotInheritable Class HelpRoute

        ' A row's anchor is its HelpAnchor, else its id, and ids may be dotted ("check.internet").
        Private Shared ReadOnly AnchorShape As New Regex("^[a-zA-Z0-9_\-.]+$", RegexOptions.Compiled)

        Private Sub New()
        End Sub

        ''' <summary>The anchor of the row that holds the focused element; Nothing outside a row.</summary>
        Friend Shared Function AnchorOf(focused As DependencyObject) As String
            If focused Is Nothing Then Return Nothing
            Return RowHelp.GetAnchor(focused)
        End Function

        ''' <summary>The help id of a page, the first the map answers: "surface.key" (key = the page's HelpId, else its Id), then the
        ''' HelpId on its own (a full id, or a row outside the window's surface such as "share-disks"), else the surface.</summary>
        Friend Shared Function PageHelpId(host As IKitHost, window As WindowSpec, page As PageNode) As String
            If window Is Nothing Then Return Nothing
            Dim surface As String = window.HelpSurface
            If page Is Nothing OrElse host Is Nothing Then Return surface
            Dim dotted As String = surface & "." & If(String.IsNullOrEmpty(page.HelpId), page.Id, page.HelpId)
            If host.HelpExists(dotted, Nothing) Then Return dotted
            If Not String.IsNullOrEmpty(page.HelpId) AndAlso host.HelpExists(page.HelpId, Nothing) Then Return page.HelpId
            Return surface
        End Function

        ''' <summary>The call specification 02 makes: focused is the element with keyboard focus, or Nothing for the page.</summary>
        Friend Shared Sub Open(host As IKitHost, window As WindowSpec, page As PageNode,
                               focused As DependencyObject)
            OpenAnchor(host, window, page, AnchorOf(focused))
        End Sub

        ''' <summary>rowId is the anchor of a row, or Nothing for the page. A row that names a help row of its own opens that
        ''' topic, a row that names a section of the page's topic opens the section, every other row opens the page.</summary>
        Friend Shared Sub OpenAnchor(host As IKitHost, window As WindowSpec, page As PageNode, rowId As String)
            If host Is Nothing OrElse window Is Nothing Then Return
            Dim id As String = PageHelpId(host, window, page)
            If Not OpenRow(host, id, rowId) Then host.OpenHelp(id, Nothing)
        End Sub

        ''' <summary>F1 where there is no page (a dialog): the focused row's help, else the section <paramref name="anchor"/>
        ''' of <paramref name="surface"/>, else the top of that topic. False when there is no help at all.</summary>
        Friend Shared Function OpenDialog(host As IKitHost, surface As String, anchor As String,
                                          focused As DependencyObject) As Boolean
            If host Is Nothing Then Return False
            If OpenRow(host, surface, AnchorOf(focused)) Then Return True
            If String.IsNullOrEmpty(surface) OrElse Not host.HelpExists(surface, Nothing) Then Return False
            If OpenRow(host, surface, anchor) Then Return True
            host.OpenHelp(surface, Nothing)
            Return True
        End Function

        ''' <summary>Opens the row's own help topic, or the section of <paramref name="surface"/> it names. False when the map
        ''' knows neither.</summary>
        Private Shared Function OpenRow(host As IKitHost, surface As String, rowId As String) As Boolean
            If String.IsNullOrEmpty(rowId) OrElse Not AnchorShape.IsMatch(rowId) Then Return False
            If host.HelpExists(rowId, Nothing) Then
                host.OpenHelp(rowId, Nothing)
                Return True
            End If
            If Not String.IsNullOrEmpty(surface) AndAlso host.HelpExists(surface, rowId) Then
                host.OpenHelp(surface, rowId)
                Return True
            End If
            Return False
        End Function

    End Class

End Namespace
