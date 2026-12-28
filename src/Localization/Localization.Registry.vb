Option Strict On

' <summary>
' The viewer's list of string tables. Each project that compiles Localization.vb
' must supply exactly one RegisterStrings() - the shared constructor calls it, so
' forgetting the file fails the build with BC30451 rather than silently shipping an
' untranslated exe.
' </summary>
Partial Public NotInheritable Class Localization

    Private Shared Sub RegisterStrings()
        AddExchangeVocabularyStrings()
        AddChromeStrings()      ' main-window captions + the first-run help
        AddRuntimeStrings()     ' strings carrying a {0} value + multi-line messages
        AddMainStrings()        ' -> AddMediaStrings, AddFileStrings -> AddFileDetailsStrings
        AddFileDetailsStrings() ' the "about file" window of the first panel's "i" item
        AddNavStrings()             ' .NET 10 shell navigation + page headers
        AddSettingsChromeStrings()  ' classic settings window captions
        AddSettingsDiscoveryStrings() ' modern settings search and independent groups
        AddSettingsStrings()    ' -> AddSettingsHintStrings -> AddSettingsDescriptionStrings, AddOcrStrings
        AddMenuStrings()        ' media context menus, toolbar overflow, status hints
        AddOcrTabStrings()      ' the OCR & translation tab of the settings window
        AddChoiceStrings()      ' drop-down options of the expanded (.NET 10) settings
        AddSettingsExpansionStrings()   ' SPECIFICATION_SETTINGS_EXPANSION: scale, shortcuts, history
        AddSupportStrings()     ' "send the logs to the author" row, dialog and mail body
        AddEditorStrings()      ' the image editor window and its save path
        AddArchiveStrings()     ' browsing an archive as a folder
        AddVideoStrings()       ' the decode cache's settings rows + "Replace with video"
        AddSlotHealthStrings()  ' recipient-slot verdicts, auto-created folders, honest failures
        AddSecureStrings()      ' secure .fd-sec containers: the password dialog and the three outcomes
        AddAppUxStrings()       ' ticket 028: confirmations, failure causes, the download dialog, accessible names
        AddThemeStrings()       ' spec 060: the system / light / dark theme setting
        AddPanelStrings()       ' 005: the mainline F3 panel - toolbar, help, details list, report window
        AddSortableContentStrings() ' 003/008: sortable documents, other files and doc previews
        AddDocumentReaderStrings()
        AddHtmlViewerStrings()      ' 275: the HTML viewer, its settings and its refusals
        AddHtmlSettingsStrings()    ' 275: the Documents page HTML groups and rows
        AddTextReaderStrings()      ' 277: the full text reader - status line, search, go to line
        AddActivationStrings()  ' 105/108: the Share Manager hand-off - unreachable, too old to ask first
        AddSettingsImportStrings()  ' 103/105: the import preview names merge as well as replace; unsaved import
        AddStreamStrings()          ' 022: the stream catalog producer and validator
        AddResourceStrings()        ' 007: remote resources - the manager, the trust and password prompts, import, honest failures
#If Not NETFRAMEWORK Then
        AddManagerCommandStrings()
        AddManagerExchangeStrings()
        AddManagerArchiveStrings()
        AddExchangeResourceStrings()    ' 171: "My devices" in Resources, the exchange tunnel and the outsider link (modern only: the net48 project lists no exchange file)
        AddExchangeEntryStrings()       ' 187 T-4: the viewer's own exchange entries - the add dialog, the groups per server, signing out
        AddAppCommandStrings()          ' L0315: the command line (APP-COMMANDS) - its setting and its answers
        AddRemoteControlStrings()
        AddExternalControlStrings()     ' FMSWIN-0387 P1: the External control window and its confirmation (WINDOW.md section 6; modern only)
        AddGestureStrings()            ' FMSWIN-0386: mouse gestures - direction names, action catalog, assignment window, settings rows (modern only: the net48 project lists no gesture file)
        AddUiKitStrings()              ' shared WPF UI kit strings (modern only)
        AddSettingsKitStrings()        ' FMSWIN-0393 20: the kit Settings window - tree, purposes, groups (modern only)
        AddExplorerMenuStrings()       ' FMSWIN-0518: Windows Explorer context menu settings and verbs (modern only)
        AddWallpaperStrings()          ' FMSWIN-1086: Windows animated desktop wallpaper host and settings dialog (modern only)
#End If
        AddFileManagerSettingsStrings()
        AddProfileResetStrings()        ' 169: Reset all viewer settings on the About page
        AddLiveBroadcastStrings()   ' 023: live broadcast consumer
        AddBroadcastStrings()       ' 016: streamsplayer broadcast resource
        AddHelpCardStrings()        ' 123: the F1 reference card - groups, fixed rows, mouse chords
        AddDialogStrings()          ' 124: named-button questions, prompts, notifications, empty and first-run states
        AddSendLogsStrings()        ' 182 L-3/L-6: a log that cannot be included, no mail program (table shared with the Share Manager)
        AddWelcomeStrings()         ' 184: the welcome wizard - six steps, the settings row, the vanished-folder message
    End Sub

End Class
