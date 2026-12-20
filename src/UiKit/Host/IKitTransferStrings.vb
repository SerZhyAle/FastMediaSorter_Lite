Imports Sza.UiKit.Model

Namespace Host

    ''' <summary>Optional additive strings of "Export all settings" / "Import settings". A host that does not implement
    ''' this interface gets the English defaults of <see cref="KitTransferWords"/>; a host that does supplies every word
    ''' in its own language. The kit never joins these words itself: a count or a value goes through the function so the
    ''' host can inflect it. The words for On, Off and (empty) come from <see cref="IKitResetStrings"/>.</summary>
    Public Interface IKitTransferStrings
        ''' <summary>The captions of the three header commands.</summary>
        ReadOnly Property ExportCaption As String
        ReadOnly Property ImportCaption As String
        ReadOnly Property UndoImportCaption As String

        ''' <summary>The title and the first line of the file picker of the export. The line states that the file is not
        ''' encrypted and what it never holds.</summary>
        ReadOnly Property ExportTitle As String
        ReadOnly Property ExportSubject As String
        ''' <summary>Why the export command is off: no row is declared portable.</summary>
        ReadOnly Property ExportNothing As String
        Function ExportDone(count As Integer) As String
        ReadOnly Property ExportFailed As String

        ReadOnly Property ImportPickTitle As String
        ReadOnly Property ImportPickSubject As String
        ''' <summary>Why a file was refused as a whole; nothing was changed.</summary>
        Function Refused(fault As SettingsDocumentFault, detail As String) As String

        ''' <summary>The title of the preview, and the line that says where the file came from.</summary>
        ReadOnly Property ImportTitle As String
        Function SourceLine(producer As String, exportedAt As String) As String
        ''' <summary>The file holds nothing that would change a setting.</summary>
        ReadOnly Property ImportNothing As String

        ReadOnly Property ModeCaption As String
        ReadOnly Property ModeMerge As String
        ReadOnly Property ModeReplace As String
        ReadOnly Property PartsCaption As String
        ''' <summary>The tick of one page: its title and the rows a Merge writes on it.</summary>
        Function PartCaption(title As String, count As Integer) As String
        ''' <summary>One line of a page's change list.</summary>
        Function ChangeLine(caption As String, current As String, target As String) As String
        ''' <summary>The same, for a row only a Replace writes (the file does not hold it; it returns to its default).</summary>
        Function ReplaceOnlyLine(caption As String, current As String, target As String) As String
        ReadOnly Property SkippedCaption As String
        Function SkipText(reason As SkipReason, subject As String) As String

        Function ImportButton(count As Integer) As String
        Function ImportDone(count As Integer) As String
        ReadOnly Property ImportFailed As String
        Function UndoImportDone(restored As Integer, total As Integer) As String
    End Interface

    ''' <summary>The English words used when the host's strings do not implement <see cref="IKitTransferStrings"/>.</summary>
    Friend NotInheritable Class KitTransferWords
        Implements IKitTransferStrings

        Friend Shared ReadOnly Instance As IKitTransferStrings = New KitTransferWords()

        Private Sub New()
        End Sub

        Friend Shared Function [For](strings As IKitStrings) As IKitTransferStrings
            Dim own As IKitTransferStrings = TryCast(strings, IKitTransferStrings)
            Return If(own, Instance)
        End Function

        Private Shared Function N(count As Integer) As String
            Return count.ToString(Globalization.CultureInfo.CurrentCulture)
        End Function

        Public ReadOnly Property ExportCaption As String Implements IKitTransferStrings.ExportCaption
            Get
                Return "Export all settings"
            End Get
        End Property

        Public ReadOnly Property ImportCaption As String Implements IKitTransferStrings.ImportCaption
            Get
                Return "Import settings"
            End Get
        End Property

        Public ReadOnly Property UndoImportCaption As String Implements IKitTransferStrings.UndoImportCaption
            Get
                Return "Undo import"
            End Get
        End Property

        Public ReadOnly Property ExportTitle As String Implements IKitTransferStrings.ExportTitle
            Get
                Return "Export all settings"
            End Get
        End Property

        Public ReadOnly Property ExportSubject As String Implements IKitTransferStrings.ExportSubject
            Get
                Return "Choose where to save the file. It is not encrypted: it never holds passwords, window positions, caches, history or folder paths, but it does show how you have set things up."
            End Get
        End Property

        Public ReadOnly Property ExportNothing As String Implements IKitTransferStrings.ExportNothing
            Get
                Return "No setting of this program can be exported."
            End Get
        End Property

        Public Function ExportDone(count As Integer) As String Implements IKitTransferStrings.ExportDone
            Return If(count = 1, "1 setting was saved to the file.", N(count) & " settings were saved to the file.")
        End Function

        Public ReadOnly Property ExportFailed As String Implements IKitTransferStrings.ExportFailed
            Get
                Return "The file could not be written. Nothing was changed."
            End Get
        End Property

        Public ReadOnly Property ImportPickTitle As String Implements IKitTransferStrings.ImportPickTitle
            Get
                Return "Import settings"
            End Get
        End Property

        Public ReadOnly Property ImportPickSubject As String Implements IKitTransferStrings.ImportPickSubject
            Get
                Return "Choose a settings file. You will see what it would change before anything is changed."
            End Get
        End Property

        Public Function Refused(fault As SettingsDocumentFault, detail As String) As String Implements IKitTransferStrings.Refused
            Select Case fault
                Case SettingsDocumentFault.Unreadable
                    Return "The file could not be read. Nothing was changed."
                Case SettingsDocumentFault.TooLarge
                    Return "The file is too large to be a settings file (over 1 MB). Nothing was changed."
                Case SettingsDocumentFault.NotUtf8
                    Return "The file is not text in UTF-8. Nothing was changed."
                Case SettingsDocumentFault.TooDeep
                    Return "The file is nested too deeply to be a settings file. Nothing was changed."
                Case SettingsDocumentFault.DuplicateKey
                    Return "The file names the same setting twice (" & detail & "). Nothing was changed."
                Case SettingsDocumentFault.WrongFormat
                    Return "This is not a settings file of this family. Nothing was changed."
                Case SettingsDocumentFault.NewerVersion
                    Return "The file was written by a newer version of the format. Update the program to read it. Nothing was changed."
                Case SettingsDocumentFault.Incomplete
                    Return "The file is missing a required part (" & detail & "). Nothing was changed."
                Case Else
                    Return "The file is not a readable settings file. Nothing was changed."
            End Select
        End Function

        Public ReadOnly Property ImportTitle As String Implements IKitTransferStrings.ImportTitle
            Get
                Return "Import settings"
            End Get
        End Property

        Public Function SourceLine(producer As String, exportedAt As String) As String Implements IKitTransferStrings.SourceLine
            If String.IsNullOrEmpty(producer) AndAlso String.IsNullOrEmpty(exportedAt) Then Return "Written by an unnamed program."
            If String.IsNullOrEmpty(exportedAt) Then Return "Written by " & producer & "."
            If String.IsNullOrEmpty(producer) Then Return "Written on " & exportedAt & "."
            Return "Written by " & producer & " on " & exportedAt & "."
        End Function

        Public ReadOnly Property ImportNothing As String Implements IKitTransferStrings.ImportNothing
            Get
                Return "The file would not change any setting."
            End Get
        End Property

        Public ReadOnly Property ModeCaption As String Implements IKitTransferStrings.ModeCaption
            Get
                Return "How to take it in"
            End Get
        End Property

        Public ReadOnly Property ModeMerge As String Implements IKitTransferStrings.ModeMerge
            Get
                Return "Merge: keep what the file does not mention"
            End Get
        End Property

        Public ReadOnly Property ModeReplace As String Implements IKitTransferStrings.ModeReplace
            Get
                Return "Replace: what the file does not mention returns to its default"
            End Get
        End Property

        Public ReadOnly Property PartsCaption As String Implements IKitTransferStrings.PartsCaption
            Get
                Return "What to take"
            End Get
        End Property

        Public Function PartCaption(title As String, count As Integer) As String Implements IKitTransferStrings.PartCaption
            Return title & " (" & N(count) & ")"
        End Function

        Public Function ChangeLine(caption As String, current As String, target As String) As String Implements IKitTransferStrings.ChangeLine
            Return caption & ": " & current & " -> " & target
        End Function

        Public Function ReplaceOnlyLine(caption As String, current As String, target As String) As String Implements IKitTransferStrings.ReplaceOnlyLine
            Return caption & ": " & current & " -> " & target & " (Replace only)"
        End Function

        Public ReadOnly Property SkippedCaption As String Implements IKitTransferStrings.SkippedCaption
            Get
                Return "Left out"
            End Get
        End Property

        Public Function SkipText(reason As SkipReason, subject As String) As String Implements IKitTransferStrings.SkipText
            Select Case reason
                Case SkipReason.OtherProduct
                    Return "Settings of another program (" & subject & ") are left alone."
                Case SkipReason.UnknownSetting
                    Return "Not used by this program: " & subject
                Case SkipReason.UnknownPart
                    Return "No such page here: " & subject
                Case SkipReason.UnknownRow
                    Return "No such setting here: " & subject
                Case SkipReason.BadValue
                    Return "A value this setting cannot take, left as it is: " & subject
                Case Else
                    Return "A number out of range, taken at the nearest allowed value: " & subject
            End Select
        End Function

        Public Function ImportButton(count As Integer) As String Implements IKitTransferStrings.ImportButton
            Return If(count = 1, "Import 1 setting", "Import " & N(count) & " settings")
        End Function

        Public Function ImportDone(count As Integer) As String Implements IKitTransferStrings.ImportDone
            Return If(count = 1, "1 setting was imported.", N(count) & " settings were imported.")
        End Function

        Public ReadOnly Property ImportFailed As String Implements IKitTransferStrings.ImportFailed
            Get
                Return "A setting could not be written. Everything was put back as it was."
            End Get
        End Property

        Public Function UndoImportDone(restored As Integer, total As Integer) As String Implements IKitTransferStrings.UndoImportDone
            If restored >= total Then
                Return If(total = 1, "1 setting is back as it was.", N(total) & " settings are back as they were.")
            End If
            Return N(restored) & " of " & N(total) & " settings are back as they were."
        End Function
    End Class

End Namespace
