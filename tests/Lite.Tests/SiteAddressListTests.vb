#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports Xunit

''' <summary>
''' The program constants of src/Support/SitePages.vb against scripts/site-addresses.jsonl (ticket 150, T-1):
''' the constants stay constants, and the list - which the gate resolves against the page set - names every
''' one of them. Whether each address answers is scripts/Test-SiteAddresses.ps1, not this test.
''' </summary>
Public Class SiteAddressListTests

    Private Const Holder As String = "src/Support/SitePages.vb"

    <Fact>
    Public Sub EveryAddressOfTheListIsOnTheProgramsSiteRoot()
        For Each e As SiteAddressList.Entry In SiteAddressList.Entries()
            Assert.StartsWith(SitePages.SiteRoot, e.Address)
        Next
    End Sub

    <Fact>
    Public Sub TheSiteRootAndThePrivacyPageAreListedForTheirHolder()
        Dim listed As ISet(Of String) = SiteAddressList.ListedFor(Holder)
        Assert.Contains(SitePages.SiteRoot, listed)
        Assert.Contains(SitePages.PrivacyPageUrl, listed)
    End Sub

    <Fact>
    Public Sub TheTrustPageIsListedAndItsLocaleFormIsTheListsOwn()
        Assert.Contains(SitePages.TrustPageUrl("en"), SiteAddressList.ListedFor(Holder))
        Assert.Equal(SitePages.TrustPageUrl(""), SitePages.TrustPageUrl("en"))
        ' A language the site has no copy of reads the English page (SITE-STRUCTURE section 8 C), never a missing one.
        Assert.Equal(SitePages.TrustPageUrl("en"), SitePages.TrustPageUrl("xx"))
        ' The form is stated once, in the list's trust group; the builder must produce exactly it.
        Dim form As String = SiteAddressList.LocaleForm("trust")
        Assert.NotNull(form)
        For Each code As String In Localization.Codes.Where(Function(c) c <> "en")
            Assert.Equal(SitePages.SiteRoot & form.Replace("<code>", code), SitePages.TrustPageUrl(code))
        Next
    End Sub

    <Fact>
    Public Sub TheLandingFollowsTheUiLanguageToItsGeneratedCopy()
        Assert.Equal(SitePages.SiteRoot, SitePages.ForLanguage(SitePages.SiteRoot, "en"))
        Assert.Equal(SitePages.SiteRoot, SitePages.ForLanguage(SitePages.SiteRoot, ""))
        For Each code As String In Localization.Codes.Where(Function(c) c <> "en")
            Assert.Equal(SitePages.SiteRoot & "lang/" & code & "/", SitePages.ForLanguage(SitePages.SiteRoot, code))
            Assert.Equal(SitePages.TrustPageUrl(code), SitePages.ForLanguage(SitePages.SiteRoot & "trust.html", code))
        Next
    End Sub

    <Fact>
    Public Sub TaskGuidesResolveToListedLocaleSiblingsAndFallBackToEnglish()
        Dim guides As String() = {ProductLinks.AndroidSharingGuide, ProductLinks.ArchivesGuide, ProductLinks.EditorGuide,
            ProductLinks.FileDoGuide, ProductLinks.KeysGuide, ProductLinks.OcrGuide, ProductLinks.ResourcesGuide,
            ProductLinks.SetupGuide, ProductLinks.ViewerGuide}
        Dim form As String = SiteAddressList.LocaleForm("guide")
        Dim listed As ISet(Of String) = SiteAddressList.ListedFor(Holder)
        For Each guide As String In guides
            Dim english As String = SitePages.SiteRoot & guide
            Assert.Contains(english, listed)
            Assert.Equal(english, ProductLinks.Url(guide, "en"))
            Assert.Equal(english, ProductLinks.Url(guide, "de"))
            For Each language As String In {"ru", "uk"}
                Dim page As String = IO.Path.GetFileNameWithoutExtension(guide)
                Dim sibling As String = SitePages.SiteRoot & form.Replace("<code>", language).Replace("<page>", page)
                Assert.Equal(sibling, ProductLinks.Url(guide, language))
                Assert.Contains(sibling, listed)
            Next
        Next
        Assert.Equal(SitePages.SiteRoot & "lang/ru/privacy.html", SitePages.ForLanguage(SitePages.PrivacyPageUrl, "ru"))
    End Sub

    <Fact>
    Public Sub AnAddressThatIsNotOursOrAlreadyQualifiedIsLeftAlone()
        Assert.Equal("https://example.com/", SitePages.ForLanguage("https://example.com/", "ru"))
        Dim q As String = SitePages.SiteRoot & "server.html?lang=uk"
        Assert.Equal(q, SitePages.ForLanguage(q, "ru"))
        Assert.Null(SitePages.ForLanguage(Nothing, "ru"))
    End Sub

    <Fact>
    Public Sub TheAndroidAndDocumentTranslationSitesFollowTheUiLanguage()
        Assert.Equal(SitePages.AndroidAppSiteRoot & "index-ru.html", SitePages.AndroidAppSiteUrl("ru"))
        Assert.Equal(SitePages.AndroidAppSiteRoot & "index-uk.html", SitePages.AndroidAppSiteUrl("uk"))
        Assert.Equal(SitePages.AndroidAppSiteRoot, SitePages.AndroidAppSiteUrl("de"))
        Assert.Equal(SitePages.DocHtmlTranslateSiteRoot & "?l=ru", SitePages.DocHtmlTranslateSiteUrl("ru"))
        Assert.Equal(SitePages.DocHtmlTranslateSiteRoot & "de/", SitePages.DocHtmlTranslateSiteUrl("de"))
        Assert.Equal(SitePages.DocHtmlTranslateSiteRoot, SitePages.DocHtmlTranslateSiteUrl("en"))
    End Sub

    <Fact>
    Public Sub ThePortalLivesOnTheAndroidSiteAndIsNotOnThisProductsAddressList()
        Assert.Equal(SitePages.AndroidAppSiteRoot & "docs/media-exchange-portal/", SitePages.ExchangePortalRoot)
        Assert.DoesNotContain(SiteAddressList.Entries(), Function(e) e.Address.StartsWith(SitePages.ExchangePortalRoot, StringComparison.Ordinal))
        Assert.False(SitePages.ExchangePortalRoot.StartsWith(SitePages.SiteRoot, StringComparison.Ordinal))
    End Sub

    <Fact>
    Public Sub ThePortalStartPageFollowsTheUiLanguage()
        Assert.Equal(SitePages.ExchangePortalRoot, SitePages.ExchangePortalUrl("", "en"))
        Assert.Equal(SitePages.ExchangePortalRoot, SitePages.ExchangePortalUrl(Nothing, Nothing))
        Assert.Equal(SitePages.ExchangePortalRoot & "index-ru.html", SitePages.ExchangePortalUrl("", "ru"))
        Assert.Equal(SitePages.ExchangePortalRoot & "index-uk.html", SitePages.ExchangePortalUrl("", "UK"))
        For Each code As String In Localization.Codes.Where(Function(c) c <> "ru" AndAlso c <> "uk")
            Assert.Equal(SitePages.ExchangePortalRoot, SitePages.ExchangePortalUrl("", code))
        Next
    End Sub

    <Fact>
    Public Sub EveryPortalPageHasAnEnglishRussianAndUkrainianAddress()
        For Each page As String In New String() {"home-network", "windows-servers", "live-broadcast", "exchange-server", "clouds", "editions", "account-deletion"}
            Assert.Equal(SitePages.ExchangePortalRoot & page & ".html", SitePages.ExchangePortalUrl(page, "en"))
            Assert.Equal(SitePages.ExchangePortalRoot & page & "-ru.html", SitePages.ExchangePortalUrl(page, "ru"))
            Assert.Equal(SitePages.ExchangePortalRoot & page & "-uk.html", SitePages.ExchangePortalUrl(page, "uk"))
            For Each code As String In Localization.Codes.Where(Function(c) c <> "ru" AndAlso c <> "uk")
                Assert.Equal(SitePages.ExchangePortalRoot & page & ".html", SitePages.ExchangePortalUrl(page, code))
            Next
        Next
    End Sub

    <Fact>
    Public Sub AnUnknownPortalPageOpensTheStartPageNeverAMissingOne()
        Assert.Equal(SitePages.ExchangePortalRoot, SitePages.ExchangePortalUrl("no-such-page", "en"))
        Assert.Equal(SitePages.ExchangePortalRoot & "index-ru.html", SitePages.ExchangePortalUrl("../x", "ru"))
        Assert.Equal(SitePages.ExchangePortalRoot & "home-network.html", SitePages.ExchangePortalUrl(" Home-Network ", "de"))
    End Sub

End Class
#End If
