#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

''' <summary>
''' The address a link row of the Resources and About pages opens, and the one place such an address is opened
''' (FMSWIN-0393 specs/20 slice 20-A4; moved from <c>Table_Form.ModernLayout.vb</c> <c>ModernLinkAddress</c> and
''' <c>ModernProjectLinkClicked</c>). The only place a row id meets the shared <see cref="ProductLinks"/> table
''' (SETTINGS-NAVIGATION 2.0 section 3 rule 4), so the pages and the Share Manager agree on where each address goes.
''' </summary>
Friend NotInheritable Class AboutLinks

    Private Sub New()
    End Sub

    ''' <summary>The address of a link row in the language the window speaks; empty for an id that is not a link row.
    ''' Pure string building - nothing is opened or contacted here.</summary>
    Friend Shared Function Address(rowId As String) As String
        Dim language As String = Localization.CurrentCode
        Select Case rowId
            Case "sftp_guide" : Return ProductLinks.Url(ProductLinks.Guide, language)
            Case "android_app", "related_android", "family_fms_android" : Return ProductLinks.Url(ProductLinks.AndroidApp, language)
            Case "family_fms_web" : Return ProductLinks.Url(ProductLinks.WebApp, language)
            Case "family_cyrflip" : Return ProductLinks.Url(ProductLinks.CyrFlip, language)
            Case "exchange_portal" : Return ProductLinks.Url(ProductLinks.PortalHome, language)
            Case "related_portal" : Return ProductLinks.Url(ProductLinks.Portal, language)
            Case "doc_html_site", "family_doc_html" : Return ProductLinks.Url(ProductLinks.DocHtml, language)
            Case "family_filedo" : Return ProductLinks.Url(ProductLinks.FileDo, language)
            Case "about_author" : Return ProductLinks.Url(ProductLinks.Author, language)
            Case "project_help" : Return ProductLinks.Url(ProductLinks.Help, language, "settings.about")
            Case "project_site" : Return ProductLinks.Url(ProductLinks.Site, language)
            Case "project_github" : Return ProductLinks.Url(ProductLinks.Repository, language)
            Case "project_releases" : Return ProductLinks.Url(ProductLinks.Releases, language)
            ' The policy lives under docs/ - the root /privacy.html this row used to open is a 404.
            Case "project_privacy" : Return ProductLinks.Url(ProductLinks.Privacy, language)
            Case "project_license" : Return ProductLinks.Url(ProductLinks.License, language)
            Case "project_notices" : Return ProductLinks.Url(ProductLinks.Notices, language)
            ' Beside the privacy page, because it answers the same question from the other side: the warnings Windows
            ' raises and what administrator rights are used for (INSTALL-TRUST rule 7, ticket 037 F-4).
            Case "project_trust" : Return ProductLinks.Url(ProductLinks.Trust, language)
            Case "project_email" : Return ProductLinks.Url(ProductLinks.Contact, language)
            Case Else : Return String.Empty
        End Select
    End Function

    ''' <summary>Opens an About or Resources address, from a click only (section 3 rule 3.4). The licence, the notices
    ''' and the help open from local disk when the files are there. Nothing on success; on a failure the exception goes
    ''' to the log and the answer is a warning that carries the address, so the user can open it by hand
    ''' (APP-BEHAVIOUR rule 6, ticket 028 F-3).</summary>
    Friend Shared Function Open(address As String) As CommandResult
        Try
            AboutResources.Open(address, Localization.CurrentCode)
            Return Nothing
        Catch ex As Exception
            AppFileLogger.LogException("Settings: opening a project link", ex)
            Return CommandResult.Warning(Localization.TF("Не удалось открыть ссылку в браузере. Откройте её вручную: {0}", AboutResources.ManualAddress(address, Localization.CurrentCode)))
        End Try
    End Function

End Class
#End If
