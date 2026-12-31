Option Strict On

' <summary>
' The Share Manager's list of string tables.
'
' The localization ENGINE (Localization.vb + Localization.Persistence.vb) is linked in
' from the viewer, unchanged; only this file and the tables it names are Companion's
' own. The engine's shared constructor calls RegisterStrings(), so a project that
' links the engine and forgets its tables fails the build with BC30451 instead of
' silently shipping an English-only exe.
'
' See docs/specifications/013_SPECIFICATION_THIRTEEN_UI_LANGUAGES.md block A'.
' </summary>
Partial Public NotInheritable Class Localization

    Private Shared Sub RegisterStrings()
#If Not NETFRAMEWORK Then
        AddExchangeVocabularyStrings()
#End If
        AddShareStrings()       ' tray menu + the shared ShareText prose
        AddProgramStateStrings() ' FMSWIN-1629: the PROGRAM-STATE sentence, in every language at once
        AddManagerContractStrings()
        AddSettingsDestinationStrings()
        AddManagerStrings()     ' the Share Manager main window
        AddWizardStrings()      ' the one-shot package wizard + QR zoom
        AddInternetStrings()    ' the internet-access tab
        AddParamsStrings()      ' per-folder options + the status window
        AddHostingStrings()     ' User vs Server edition hosting + service management
        AddAppUxStrings()       ' ticket 028: confirmations, failure actions, consent, accessible names
        AddActivationStrings()  ' ticket 105/108: single-instance hand-off, folder-request consent
        AddThemeStrings()       ' spec 060: the theme setting (table linked from the viewer)
        AddBroadcastStrings()   ' spec 196: streamsplayer broadcast resource management
        AddDiskStrings()        ' DISK-SHARE: file-backed containers and local drive aliases
        AddExchangeStrings()    ' tickets 142-144: the Media Exchange Server group and tray item
        AddServerWelcomeStrings()      ' spec 185: the server welcome - the steps of the share server and the exchange server
        AddResourceAddStrings()        ' spec 214: guided add with shared resource controls
        AddPhoneCodeStrings()          ' spec 227: the phone's connection code door and the camera relay
        AddExchangeFirstRunStrings()   ' spec 213: local exchange server onboarding
        AddManagerWelcomeStrings()     ' spec 212: share the first folder, startup trigger and replay
        AddExchangePublishStrings()    ' ticket 170: the producer rows - publishing the shares, the third-party port, outsider links (replaces 148's)
        AddExchangeDeviceStrings()     ' ticket 180: the device agent - the "Exchange account" group and its sign-in dialog
        AddExchangeHonestStrings()
        AddExchangeAdminStrings()      ' ticket 168: the exchange server administration - accounts, devices, address, ports, certificate, statement, wizard
        AddExchangeStringStrings()     ' ticket 187 T-2: the operator's "Get connection string" action
        AddExchangeJoinStrings()       ' ticket 187 T-5: the quick join by connection string and the clean leave
        AddLiveBroadcastStrings()      ' ticket 199: the live broadcast window, tray item and refusals (never 016's "Трансляции для StreamsPlayer")
        AddSendLogsStrings()    ' ticket 182 L-3/L-6: a log that cannot be included, no mail program (table linked from the viewer)
        AddScheduledKitStrings() ' tickets 222, FMSWIN-0887, FMSWIN-0942: the scheduled and remote schedule tables of Sza.ScheduledKit, imported
        AddClipboardStrings()   ' spec 230: the clipboard through the exchange server - buttons, tray items, shortcuts, result lines
        AddOutwardAccessStrings()      ' ticket 239 CR-13: the guest invitation and the link with a password shown as not available
        AddAboutPageStrings()          ' ticket 243 T-6: the About group of the Share Manager - description, updates, help, project links, related projects
        AddDriveStrings()              ' spec 203 section 5.10 (T-UI-1): the Google Drive sign-in page of Manager settings
        AddRemoteAdminStrings()        ' ticket L0278 T-5: the remote administration window - banner words, the words of an outcome, the confirmation opt-out
        AddRemoteAdminCardStrings()    ' ticket L0278 T-6: the six cards of the remote administration window - captions, rows, columns, buttons
        AddServerWindowStrings()      ' FMSWIN-0393 stage 15: the kit window «Сервер обмена» - reasons, tree, pages, dialogs
        AddAppCommandStrings()         ' ticket L0316: the command-line answers (table linked from the viewer, L0315)
        AddRemoteControlStrings()
        AddExternalControlStrings()    ' FMSWIN-0387 P1: the External control window and its confirmation (table linked from the viewer)
        AddShareManagerCommandStrings() ' ticket L0316: what became of a folder offered by "share add"
        AddKitAccountStrings()         ' ticket FMSWIN-0402 (FMSWIN-0393 stage 13): the exchange account pages of the kit window
        AddKitFoldersStrings() ' ticket FMSWIN-0400: the shared-folder list words of the kit page
        AddOverviewStrings()           ' ticket FMSWIN-0376: the overview view of the Share Manager's main window - cards, states, warnings
        AddKitShellStrings()           ' ticket FMSWIN-0399 (FMSWIN-0393 stage 10): Share Manager kit shell, overview, first steps, dialogs, tray
        AddDiagnosticsStrings()        ' ticket FMSWIN-0379 P1: the task list and the "is everything working" checks (Core/DiagnosticsModel.vb)
        AddDiagnosticsWindowStrings()  ' ticket FMSWIN-0379 P2: the diagnostics window and the overview's foot (Forms/Diagnostics_Form.vb)
        AddTicketReceiveStrings()      ' ticket FMSWIN-0389 R2b: receiving tickets from the phone - the switch, the inbox folder, the explanation
        AddFileTransferStrings()       ' ticket FMSWIN-0801: targeted sealed file transfer notifications and CLI text
        AddPhoneQuestionStrings()      ' ticket FMSWIN-0803: `exchange ask` / `exchange ask-cancel` CLI text
        AddKitSettingsStrings()        ' ticket FMSWIN-0401 (FMSWIN-0393 stage 12): Share Manager settings pages (startup, network, hosting, help)
        AddUiKitStrings()              ' shared WPF UI kit strings
        AddAntivirusStrings()          ' ticket FMSWIN-1476: the Defender exclusion row of the help page
    End Sub

    ''' <summary>
    ''' Language of the offline port-forward guide (assets/help/port-forward.html).
    '''
    ''' That guide is a long hand-written document, deliberately kept to the three
    ''' languages its author can proofread (spec §3.1) - unlike the UI it is not
    ''' machine-translated. A Hindi or Arabic user gets the English version rather
    ''' than a page that silently does not exist.
    ''' </summary>
    Public Shared Function GuideCode() As String
        Select Case CurrentCode
            Case "ru", "uk" : Return CurrentCode
            Case Else : Return "en"
        End Select
    End Function

End Class
