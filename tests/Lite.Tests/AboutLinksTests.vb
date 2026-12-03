#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports Xunit

''' <summary>
''' FMSWIN-0393 specs/20 slice 20-A4: the address a link row of the About and Resources pages opens, built by the pure
''' <see cref="AboutLinks"/>. Only the address is checked; <see cref="AboutLinks.Open"/> starts a process and is covered by the
''' hand item of 20-F2.
''' </summary>
Public Class AboutLinksTests

    ''' <summary>The 15 ids the old builder answered, which are every link row of structure 14.4-14.6 plus the rows of the page
    ''' `resources` (`sftp_guide`, `android_app`, `exchange_portal`).</summary>
    Private Shared ReadOnly LinkRowIds As String() = {
        "sftp_guide", "android_app", "related_android", "exchange_portal", "related_portal", "doc_html_site", "project_help",
        "project_site", "project_github", "project_releases", "project_privacy", "project_license", "project_notices",
        "project_trust", "project_email"}

    ''' <summary>The link rows of structure 14.4-14.6 (groups `links` and `related`, the about row `project_help`, the trust and
    ''' contact rows).</summary>
    Private Shared ReadOnly StructureRowIds As String() = {
        "project_help", "project_site", "project_github", "project_releases", "project_privacy", "project_license",
        "project_notices", "project_trust", "project_email", "doc_html_site", "related_android", "related_portal"}

    <Fact>
    Public Sub EveryLinkRowIdGivesANonEmptyAddress()
        Assert.Equal(15, LinkRowIds.Length)
        For Each id As String In LinkRowIds
            Assert.False(String.IsNullOrEmpty(AboutLinks.Address(id)), id)
        Next
    End Sub

    <Fact>
    Public Sub AnUnknownIdOrNothingGivesAnEmptyAddress()
        Assert.Equal(String.Empty, AboutLinks.Address("no_such_row"))
        Assert.Equal(String.Empty, AboutLinks.Address(""))
        Assert.Equal(String.Empty, AboutLinks.Address(Nothing))
        Assert.Equal(String.Empty, AboutLinks.Address("PROJECT_SITE"))
    End Sub

    <Fact>
    Public Sub EveryLinkRowOfTheStructureIsOneOfTheFifteen()
        For Each id As String In StructureRowIds
            Assert.Contains(id, LinkRowIds)
        Next
    End Sub

    <Fact>
    Public Sub TheTwoAndroidIdsShareOneAddress()
        Assert.Equal(AboutLinks.Address("android_app"), AboutLinks.Address("related_android"))
    End Sub

    <Fact>
    Public Sub TheAuthorRowOpensTheAuthorsPage()
        Assert.Equal(AboutAuthor.SiteUrl, AboutLinks.Address("about_author"))
    End Sub

    <Fact>
    Public Sub TheHelpRowOpensTheAboutSurface()
        Assert.Equal(ProductLinks.Url(ProductLinks.Help, Localization.CurrentCode, "settings.about"), AboutLinks.Address("project_help"))
    End Sub

    <Fact>
    Public Sub FamilyProductRowIdsResolveToCanonicalUrls()
        Assert.Equal(SitePages.AndroidAppSiteUrl(Localization.CurrentCode), AboutLinks.Address("family_fms_android"))
        Assert.Equal(SitePages.WebAppSiteRoot, AboutLinks.Address("family_fms_web"))
        Assert.Equal(SitePages.CyrFlipSiteRoot, AboutLinks.Address("family_cyrflip"))
        Assert.Equal(SitePages.DocHtmlTranslateSiteUrl(Localization.CurrentCode), AboutLinks.Address("family_doc_html"))
        Assert.Equal(SitePages.FileDoSiteRoot, AboutLinks.Address("family_filedo"))
    End Sub

End Class
#End If
