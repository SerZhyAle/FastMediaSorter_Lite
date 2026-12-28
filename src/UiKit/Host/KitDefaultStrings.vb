Imports System.Collections.ObjectModel
Imports System.Globalization
Imports System.IO
Imports System.Text.Json
Imports Sza.UiKit.Model

Namespace Host

    ''' <summary>Optional 13-language default implementation of <see cref="IKitStrings"/> and all five
    ''' additive kit string interfaces (<see cref="IKitRailStrings"/>, <see cref="IKitDetailsStrings"/>,
    ''' <see cref="IKitKeyTesterStrings"/>, <see cref="IKitResetStrings"/>, <see cref="IKitTransferStrings"/>).
    ''' Resolution order: explicit dictionary override -> non-empty host interface override -> active language
    ''' in embedded uikit-strings.json -> English fallback.</summary>
    Public NotInheritable Class KitDefaultStrings
        Implements IKitStrings
        Implements IKitRailStrings
        Implements IKitDetailsStrings
        Implements IKitKeyTesterStrings
        Implements IKitResetStrings
        Implements IKitTransferStrings

        Private Const ResourceName As String = "Sza.UiKit.uikit-strings.json"

        Private Shared ReadOnly _tableLock As New Object()
        Private Shared _table As Dictionary(Of String, Dictionary(Of String, String))
        Private Shared _requiredKeys As IReadOnlyList(Of String)

        Private ReadOnly _languageProvider As Func(Of String)
        Private ReadOnly _overrides As IReadOnlyDictionary(Of String, String)
        Private ReadOnly _hostStrings As IKitStrings
        Private ReadOnly _hostRail As IKitRailStrings
        Private ReadOnly _hostDetails As IKitDetailsStrings
        Private ReadOnly _hostKeyTester As IKitKeyTesterStrings
        Private ReadOnly _hostReset As IKitResetStrings
        Private ReadOnly _hostTransfer As IKitTransferStrings
        Private _languageCode As String = "en"

        ''' <summary>Raised when <see cref="LanguageCode"/> changes via the setter (normalized value differs).</summary>
        Public Event LanguageChanged As EventHandler

        Public Sub New()
            Me.New("en", Nothing, Nothing)
        End Sub

        Public Sub New(languageCode As String,
                       Optional [overrides] As IReadOnlyDictionary(Of String, String) = Nothing,
                       Optional hostStrings As IKitStrings = Nothing)
            _languageCode = KitLanguages.Normalize(languageCode)
            _overrides = CloneOverrides([overrides])
            _hostStrings = hostStrings
            _hostRail = TryCast(hostStrings, IKitRailStrings)
            _hostDetails = TryCast(hostStrings, IKitDetailsStrings)
            _hostKeyTester = TryCast(hostStrings, IKitKeyTesterStrings)
            _hostReset = TryCast(hostStrings, IKitResetStrings)
            _hostTransfer = TryCast(hostStrings, IKitTransferStrings)
        End Sub

        Public Sub New(languageCodeProvider As Func(Of String),
                       Optional [overrides] As IReadOnlyDictionary(Of String, String) = Nothing,
                       Optional hostStrings As IKitStrings = Nothing)
            If languageCodeProvider Is Nothing Then Throw New ArgumentNullException(NameOf(languageCodeProvider))
            _languageProvider = languageCodeProvider
            _languageCode = KitLanguages.Normalize(languageCodeProvider.Invoke())
            _overrides = CloneOverrides([overrides])
            _hostStrings = hostStrings
            _hostRail = TryCast(hostStrings, IKitRailStrings)
            _hostDetails = TryCast(hostStrings, IKitDetailsStrings)
            _hostKeyTester = TryCast(hostStrings, IKitKeyTesterStrings)
            _hostReset = TryCast(hostStrings, IKitResetStrings)
            _hostTransfer = TryCast(hostStrings, IKitTransferStrings)
        End Sub

        Private Shared Function CloneOverrides(source As IReadOnlyDictionary(Of String, String)) As IReadOnlyDictionary(Of String, String)
            If source Is Nothing OrElse source.Count = 0 Then Return Nothing
            Dim copy As New Dictionary(Of String, String)(source.Count, StringComparer.Ordinal)
            For Each pair As KeyValuePair(Of String, String) In source
                If Not String.IsNullOrEmpty(pair.Key) AndAlso Not String.IsNullOrEmpty(pair.Value) Then
                    copy(pair.Key) = pair.Value
                End If
            Next
            Return If(copy.Count = 0, Nothing, New ReadOnlyDictionary(Of String, String)(copy))
        End Function

        Private Shared Sub EnsureTable()
            If _table IsNot Nothing Then Return
            SyncLock _tableLock
                If _table IsNot Nothing Then Return
                Dim loaded As New Dictionary(Of String, Dictionary(Of String, String))(StringComparer.Ordinal)
                Dim asm = GetType(KitDefaultStrings).Assembly
                Using stream As Stream = asm.GetManifestResourceStream(ResourceName)
                    If stream Is Nothing Then
                        Throw New InvalidOperationException("Embedded resource missing: " & ResourceName)
                    End If
                    Using doc As JsonDocument = JsonDocument.Parse(stream)
                        Dim stringsObj As JsonElement = doc.RootElement.GetProperty("strings")
                        For Each keyProp As JsonProperty In stringsObj.EnumerateObject()
                            Dim byLang As New Dictionary(Of String, String)(13, StringComparer.OrdinalIgnoreCase)
                            For Each langProp As JsonProperty In keyProp.Value.EnumerateObject()
                                Dim val As String = langProp.Value.GetString()
                                If val IsNot Nothing Then
                                    byLang(langProp.Name) = val
                                End If
                            Next
                            loaded(keyProp.Name) = byLang
                        Next
                    End Using
                End Using
                Dim keys As List(Of String) = loaded.Keys.ToList()
                keys.Sort(StringComparer.Ordinal)
                _requiredKeys = New ReadOnlyCollection(Of String)(keys)
                _table = loaded
            End SyncLock
        End Sub

        ''' <summary>All keys embedded in the default 13-language table.</summary>
        Public Shared ReadOnly Property RequiredKeys As IReadOnlyList(Of String)
            Get
                EnsureTable()
                Return _requiredKeys
            End Get
        End Property

        ''' <summary>True when the embedded table holds a non-empty entry for <paramref name="languageCode"/> and <paramref name="key"/>.</summary>
        Public Shared Function HasKey(languageCode As String, key As String) As Boolean
            If String.IsNullOrEmpty(key) Then Return False
            EnsureTable()
            Dim byLang As Dictionary(Of String, String) = Nothing
            If Not _table.TryGetValue(key, byLang) Then Return False
            Dim value As String = Nothing
            Return byLang.TryGetValue(KitLanguages.Normalize(languageCode), value) AndAlso Not String.IsNullOrEmpty(value)
        End Function

        ''' <summary>Active normalized ISO 639-1 language code. Setting raises <see cref="LanguageChanged"/> when it changes.</summary>
        Public Property LanguageCode As String
            Get
                If _languageProvider IsNot Nothing Then
                    Return KitLanguages.Normalize(_languageProvider.Invoke())
                End If
                Return _languageCode
            End Get
            Set(value As String)
                Dim nextCode As String = KitLanguages.Normalize(value)
                If String.Equals(_languageCode, nextCode, StringComparison.Ordinal) Then Return
                _languageCode = nextCode
                RaiseEvent LanguageChanged(Me, EventArgs.Empty)
            End Set
        End Property

        Public ReadOnly Property LanguageName As String
            Get
                Return KitLanguages.NameOfCode(LanguageCode)
            End Get
        End Property

        Public ReadOnly Property UiCulture As CultureInfo
            Get
                Return KitLanguages.CultureFor(LanguageCode)
            End Get
        End Property

        Public ReadOnly Property IsRightToLeft As Boolean
            Get
                Return KitLanguages.IsRightToLeft(LanguageCode)
            End Get
        End Property

        Public ReadOnly Property FontFamilyName As String
            Get
                Return KitLanguages.FontFamilyFor(LanguageCode)
            End Get
        End Property

        ''' <summary>Resolves a string key using dictionary override, then active language, then English fallback.</summary>
        Public Function Resolve(key As String) As String
            If String.IsNullOrEmpty(key) Then Return ""
            Dim over As String = Nothing
            If _overrides IsNot Nothing AndAlso _overrides.TryGetValue(key, over) AndAlso Not String.IsNullOrEmpty(over) Then
                Return over
            End If
            Return LookupDefault(key)
        End Function

        ''' <summary>Resolves a format template key and applies <see cref="SafeFormat"/> using <see cref="UiCulture"/>.</summary>
        Public Function ResolveFormat(key As String, ParamArray args As Object()) As String
            Return SafeFormat(UiCulture, Resolve(key), args)
        End Function

        Private Function LookupDefault(key As String) As String
            EnsureTable()
            Dim byLang As Dictionary(Of String, String) = Nothing
            If _table.TryGetValue(key, byLang) Then
                Dim val As String = Nothing
                If byLang.TryGetValue(LanguageCode, val) AndAlso Not String.IsNullOrEmpty(val) Then
                    Return val
                End If
                If byLang.TryGetValue("en", val) AndAlso Not String.IsNullOrEmpty(val) Then
                    Return val
                End If
            End If
            Return key
        End Function

        Private Function GetText(key As String, hostValue As Func(Of String)) As String
            Dim over As String = Nothing
            If _overrides IsNot Nothing AndAlso _overrides.TryGetValue(key, over) AndAlso Not String.IsNullOrEmpty(over) Then
                Return over
            End If
            If hostValue IsNot Nothing Then
                Dim custom As String = hostValue.Invoke()
                If Not String.IsNullOrEmpty(custom) Then Return custom
            End If
            Return LookupDefault(key)
        End Function

        Private Function GetFormatted(key As String, hostValue As Func(Of String), ParamArray args As Object()) As String
            Dim over As String = Nothing
            If _overrides IsNot Nothing AndAlso _overrides.TryGetValue(key, over) AndAlso Not String.IsNullOrEmpty(over) Then
                Return SafeFormat(UiCulture, over, args)
            End If
            If hostValue IsNot Nothing Then
                Dim custom As String = hostValue.Invoke()
                If Not String.IsNullOrEmpty(custom) Then Return custom
            End If
            Return SafeFormat(UiCulture, LookupDefault(key), args)
        End Function

        ''' <summary>Composite formatting that never throws on missing arguments or malformed templates.</summary>
        Public Shared Function SafeFormat(culture As CultureInfo, pattern As String, ParamArray args As Object()) As String
            If pattern Is Nothing Then Return String.Empty
            Dim fmtCulture As CultureInfo = If(culture, CultureInfo.CurrentCulture)
            Dim safeArgs As Object() = If(args, Array.Empty(Of Object)())
            Try
                Return String.Format(fmtCulture, pattern, safeArgs)
            Catch ex As FormatException
            End Try

            Dim highest As Integer = HighestPlaceholder(pattern)
            If highest >= safeArgs.Length AndAlso highest < 100 Then
                Dim padded(highest) As Object
                Array.Copy(safeArgs, padded, safeArgs.Length)
                For i As Integer = safeArgs.Length To highest
                    padded(i) = String.Empty
                Next
                Try
                    Return String.Format(fmtCulture, pattern, padded)
                Catch ex As FormatException
                End Try
            End If
            Return pattern
        End Function

        Private Shared Function HighestPlaceholder(pattern As String) As Integer
            Dim highest As Integer = -1
            Dim i As Integer = 0
            While i < pattern.Length
                If pattern(i) = "{"c Then
                    If i + 1 < pattern.Length AndAlso pattern(i + 1) = "{"c Then
                        i += 2
                        Continue While
                    End If
                    Dim j As Integer = i + 1
                    Dim value As Integer = 0
                    Dim digits As Integer = 0
                    While j < pattern.Length AndAlso Char.IsDigit(pattern(j)) AndAlso digits < 6
                        value = value * 10 + (AscW(pattern(j)) - AscW("0"c))
                        digits += 1
                        j += 1
                    End While
                    If digits > 0 AndAlso value > highest Then highest = value
                    i = j
                Else
                    i += 1
                End If
            End While
            Return highest
        End Function

        Private Function PickHostText(selector As Func(Of IKitStrings, String)) As Func(Of String)
            If _hostStrings Is Nothing Then Return Nothing
            Return Function() selector.Invoke(_hostStrings)
        End Function

        Private Function PickHostReset(selector As Func(Of IKitResetStrings, String)) As Func(Of String)
            If _hostReset Is Nothing Then Return Nothing
            Return Function() selector.Invoke(_hostReset)
        End Function

        Private Function PickHostTransfer(selector As Func(Of IKitTransferStrings, String)) As Func(Of String)
            If _hostTransfer Is Nothing Then Return Nothing
            Return Function() selector.Invoke(_hostTransfer)
        End Function

        Private Function FormatCountKey(baseKey As String, oneKey As String, count As Integer, hostValue As Func(Of String)) As String
            Dim chosenKey As String = If(count = 1, oneKey, baseKey)
            Dim over As String = Nothing
            If _overrides IsNot Nothing Then
                If _overrides.TryGetValue(chosenKey, over) AndAlso Not String.IsNullOrEmpty(over) Then
                    Return SafeFormat(UiCulture, over, count)
                End If
                If count = 1 AndAlso _overrides.TryGetValue(baseKey, over) AndAlso Not String.IsNullOrEmpty(over) Then
                    Return SafeFormat(UiCulture, over, count)
                End If
            End If
            If hostValue IsNot Nothing Then
                Dim custom As String = hostValue.Invoke()
                If Not String.IsNullOrEmpty(custom) Then Return custom
            End If
            Return SafeFormat(UiCulture, LookupDefault(chosenKey), count)
        End Function

        Private Function FormatRestoredKey(baseKey As String, oneKey As String, allKey As String,
                                           restored As Integer, total As Integer, hostValue As Func(Of String)) As String
            Dim chosenKey As String
            If restored >= total Then
                chosenKey = If(total = 1, oneKey, allKey)
            Else
                chosenKey = baseKey
            End If
            Dim over As String = Nothing
            If _overrides IsNot Nothing Then
                If _overrides.TryGetValue(chosenKey, over) AndAlso Not String.IsNullOrEmpty(over) Then
                    Return SafeFormat(UiCulture, over, If(restored >= total, New Object() {total}, New Object() {restored, total}))
                End If
                If _overrides.TryGetValue(baseKey, over) AndAlso Not String.IsNullOrEmpty(over) Then
                    Return SafeFormat(UiCulture, over, restored, total)
                End If
            End If
            If hostValue IsNot Nothing Then
                Dim custom As String = hostValue.Invoke()
                If Not String.IsNullOrEmpty(custom) Then Return custom
            End If
            If restored >= total Then
                Return SafeFormat(UiCulture, LookupDefault(chosenKey), total)
            End If
            Return SafeFormat(UiCulture, LookupDefault(chosenKey), restored, total)
        End Function

        ' --- IKitStrings -----------------------------------------------------------------------

        Public ReadOnly Property Search As String Implements IKitStrings.Search
            Get
                Return GetText("Search", PickHostText(Function(h) h.Search))
            End Get
        End Property

        Public ReadOnly Property Help As String Implements IKitStrings.Help
            Get
                Return GetText("Help", PickHostText(Function(h) h.Help))
            End Get
        End Property

        Public ReadOnly Property More As String Implements IKitStrings.More
            Get
                Return GetText("More", PickHostText(Function(h) h.More))
            End Get
        End Property

        Public ReadOnly Property Loading As String Implements IKitStrings.Loading
            Get
                Return GetText("Loading", PickHostText(Function(h) h.Loading))
            End Get
        End Property

        Public ReadOnly Property Close As String Implements IKitStrings.Close
            Get
                Return GetText("Close", PickHostText(Function(h) h.Close))
            End Get
        End Property

        Public ReadOnly Property Cancel As String Implements IKitStrings.Cancel
            Get
                Return GetText("Cancel", PickHostText(Function(h) h.Cancel))
            End Get
        End Property

        Public ReadOnly Property Ok As String Implements IKitStrings.Ok
            Get
                Return GetText("Ok", PickHostText(Function(h) h.Ok))
            End Get
        End Property

        Public ReadOnly Property Apply As String Implements IKitStrings.Apply
            Get
                Return GetText("Apply", PickHostText(Function(h) h.Apply))
            End Get
        End Property

        Public ReadOnly Property Retry As String Implements IKitStrings.Retry
            Get
                Return GetText("Retry", PickHostText(Function(h) h.Retry))
            End Get
        End Property

        Public ReadOnly Property Reset As String Implements IKitStrings.Reset
            Get
                Return GetText("Reset", PickHostText(Function(h) h.Reset))
            End Get
        End Property

        Public ReadOnly Property ExpandAll As String Implements IKitStrings.ExpandAll
            Get
                Return GetText("ExpandAll", PickHostText(Function(h) h.ExpandAll))
            End Get
        End Property

        Public ReadOnly Property CollapseAll As String Implements IKitStrings.CollapseAll
            Get
                Return GetText("CollapseAll", PickHostText(Function(h) h.CollapseAll))
            End Get
        End Property

        Public ReadOnly Property Browse As String Implements IKitStrings.Browse
            Get
                Return GetText("Browse", PickHostText(Function(h) h.Browse))
            End Get
        End Property

        Public ReadOnly Property Copy As String Implements IKitStrings.Copy
            Get
                Return GetText("Copy", PickHostText(Function(h) h.Copy))
            End Get
        End Property

        Public ReadOnly Property Columns As String Implements IKitStrings.Columns
            Get
                Return GetText("Columns", PickHostText(Function(h) h.Columns))
            End Get
        End Property

        Public ReadOnly Property NothingFound As String Implements IKitStrings.NothingFound
            Get
                Return GetText("NothingFound", PickHostText(Function(h) h.NothingFound))
            End Get
        End Property

        Public ReadOnly Property OpensWindow As String Implements IKitStrings.OpensWindow
            Get
                Return GetText("OpensWindow", PickHostText(Function(h) h.OpensWindow))
            End Get
        End Property

        Public ReadOnly Property Pending As String Implements IKitStrings.Pending
            Get
                Return GetText("Pending", PickHostText(Function(h) h.Pending))
            End Get
        End Property

        Public ReadOnly Property CommandFailed As String Implements IKitStrings.CommandFailed
            Get
                Return GetText("CommandFailed", PickHostText(Function(h) h.CommandFailed))
            End Get
        End Property

        Public ReadOnly Property PageHelpTip As String Implements IKitStrings.PageHelpTip
            Get
                Return GetText("PageHelpTip", PickHostText(Function(h) h.PageHelpTip))
            End Get
        End Property

        Public ReadOnly Property SearchPrompt As String Implements IKitStrings.SearchPrompt
            Get
                Return GetText("SearchPrompt", PickHostText(Function(h) h.SearchPrompt))
            End Get
        End Property

        Public ReadOnly Property ClearSearch As String Implements IKitStrings.ClearSearch
            Get
                Return GetText("ClearSearch", PickHostText(Function(h) h.ClearSearch))
            End Get
        End Property

        Public ReadOnly Property NavigationName As String Implements IKitStrings.NavigationName
            Get
                Return GetText("NavigationName", PickHostText(Function(h) h.NavigationName))
            End Get
        End Property

        Public Function OpensWindowTip(windowTitle As String) As String Implements IKitStrings.OpensWindowTip
            Return GetFormatted("OpensWindowTip", PickHostText(Function(h) h.OpensWindowTip(windowTitle)), If(windowTitle, ""))
        End Function

        Public ReadOnly Property OptionalStep As String Implements IKitStrings.OptionalStep
            Get
                Return GetText("OptionalStep", PickHostText(Function(h) h.OptionalStep))
            End Get
        End Property

        Public ReadOnly Property ChangeShortcut As String Implements IKitStrings.ChangeShortcut
            Get
                Return GetText("ChangeShortcut", PickHostText(Function(h) h.ChangeShortcut))
            End Get
        End Property

        Public ReadOnly Property PressChord As String Implements IKitStrings.PressChord
            Get
                Return GetText("PressChord", PickHostText(Function(h) h.PressChord))
            End Get
        End Property

        Public ReadOnly Property SecretSet As String Implements IKitStrings.SecretSet
            Get
                Return GetText("SecretSet", PickHostText(Function(h) h.SecretSet))
            End Get
        End Property

        Public ReadOnly Property Clear As String Implements IKitStrings.Clear
            Get
                Return GetText("Clear", PickHostText(Function(h) h.Clear))
            End Get
        End Property

        Public ReadOnly Property OpenInExplorer As String Implements IKitStrings.OpenInExplorer
            Get
                Return GetText("OpenInExplorer", PickHostText(Function(h) h.OpenInExplorer))
            End Get
        End Property

        Public ReadOnly Property PathNotFound As String Implements IKitStrings.PathNotFound
            Get
                Return GetText("PathNotFound", PickHostText(Function(h) h.PathNotFound))
            End Get
        End Property

        Public ReadOnly Property ValueNotUnderstood As String Implements IKitStrings.ValueNotUnderstood
            Get
                Return GetText("ValueNotUnderstood", PickHostText(Function(h) h.ValueNotUnderstood))
            End Get
        End Property

        Public ReadOnly Property RevertDraft As String Implements IKitStrings.RevertDraft
            Get
                Return GetText("RevertDraft", PickHostText(Function(h) h.RevertDraft))
            End Get
        End Property

        Public ReadOnly Property StateOff As String Implements IKitStrings.StateOff
            Get
                Return GetText("StateOff", PickHostText(Function(h) h.StateOff))
            End Get
        End Property

        Public ReadOnly Property StateBroken As String Implements IKitStrings.StateBroken
            Get
                Return GetText("StateBroken", PickHostText(Function(h) h.StateBroken))
            End Get
        End Property

        Public ReadOnly Property StateRestricted As String Implements IKitStrings.StateRestricted
            Get
                Return GetText("StateRestricted", PickHostText(Function(h) h.StateRestricted))
            End Get
        End Property

        Public ReadOnly Property Refresh As String Implements IKitStrings.Refresh
            Get
                Return GetText("Refresh", PickHostText(Function(h) h.Refresh))
            End Get
        End Property

        Public ReadOnly Property Filter As String Implements IKitStrings.Filter
            Get
                Return GetText("Filter", PickHostText(Function(h) h.Filter))
            End Get
        End Property

        Public Function SelectedCount(selected As Integer, total As Integer) As String Implements IKitStrings.SelectedCount
            Return GetFormatted("SelectedCount", PickHostText(Function(h) h.SelectedCount(selected, total)), selected, total)
        End Function

        Public ReadOnly Property NothingSelected As String Implements IKitStrings.NothingSelected
            Get
                Return GetText("NothingSelected", PickHostText(Function(h) h.NothingSelected))
            End Get
        End Property

        Public Function SelectedItems(count As Integer) As String Implements IKitStrings.SelectedItems
            Return GetFormatted("SelectedItems", PickHostText(Function(h) h.SelectedItems(count)), count)
        End Function

        Public ReadOnly Property LoadFailed As String Implements IKitStrings.LoadFailed
            Get
                Return GetText("LoadFailed", PickHostText(Function(h) h.LoadFailed))
            End Get
        End Property

        Public ReadOnly Property DetailsPane As String Implements IKitStrings.DetailsPane
            Get
                Return GetText("DetailsPane", PickHostText(Function(h) h.DetailsPane))
            End Get
        End Property

        Public ReadOnly Property ViewDetails As String Implements IKitStrings.ViewDetails
            Get
                Return GetText("ViewDetails", PickHostText(Function(h) h.ViewDetails))
            End Get
        End Property

        Public ReadOnly Property ViewCompact As String Implements IKitStrings.ViewCompact
            Get
                Return GetText("ViewCompact", PickHostText(Function(h) h.ViewCompact))
            End Get
        End Property

        Public ReadOnly Property ViewTiles As String Implements IKitStrings.ViewTiles
            Get
                Return GetText("ViewTiles", PickHostText(Function(h) h.ViewTiles))
            End Get
        End Property

        Public ReadOnly Property Save As String Implements IKitStrings.Save
            Get
                Return GetText("Save", PickHostText(Function(h) h.Save))
            End Get
        End Property

        Public ReadOnly Property Back As String Implements IKitStrings.Back
            Get
                Return GetText("Back", PickHostText(Function(h) h.Back))
            End Get
        End Property

        Public ReadOnly Property [Next] As String Implements IKitStrings.[Next]
            Get
                Return GetText("Next", PickHostText(Function(h) h.[Next]))
            End Get
        End Property

        Public ReadOnly Property Finish As String Implements IKitStrings.Finish
            Get
                Return GetText("Finish", PickHostText(Function(h) h.Finish))
            End Get
        End Property

        Public ReadOnly Property Skip As String Implements IKitStrings.Skip
            Get
                Return GetText("Skip", PickHostText(Function(h) h.Skip))
            End Get
        End Property

        Public Function StepOf(index As Integer, count As Integer) As String Implements IKitStrings.StepOf
            Return GetFormatted("StepOf", PickHostText(Function(h) h.StepOf(index, count)), index, count)
        End Function

        Public ReadOnly Property SaveToFile As String Implements IKitStrings.SaveToFile
            Get
                Return GetText("SaveToFile", PickHostText(Function(h) h.SaveToFile))
            End Get
        End Property

        Public ReadOnly Property Checking As String Implements IKitStrings.Checking
            Get
                Return GetText("Checking", PickHostText(Function(h) h.Checking))
            End Get
        End Property

        Public ReadOnly Property SecretRepeat As String Implements IKitStrings.SecretRepeat
            Get
                Return GetText("SecretRepeat", PickHostText(Function(h) h.SecretRepeat))
            End Get
        End Property

        Public ReadOnly Property SecretMismatch As String Implements IKitStrings.SecretMismatch
            Get
                Return GetText("SecretMismatch", PickHostText(Function(h) h.SecretMismatch))
            End Get
        End Property

        Public Function SecretTooShort(minLength As Integer) As String Implements IKitStrings.SecretTooShort
            Return GetFormatted("SecretTooShort", PickHostText(Function(h) h.SecretTooShort(minLength)), minLength)
        End Function

        Public Function ExpiresIn(remaining As String) As String Implements IKitStrings.ExpiresIn
            Return GetFormatted("ExpiresIn", PickHostText(Function(h) h.ExpiresIn(remaining)), If(remaining, ""))
        End Function

        Public ReadOnly Property Copied As String Implements IKitStrings.Copied
            Get
                Return GetText("Copied", PickHostText(Function(h) h.Copied))
            End Get
        End Property

        ' --- IKitRailStrings -------------------------------------------------------------------

        Public ReadOnly Property RailResizeName As String Implements IKitRailStrings.RailResizeName
            Get
                Return GetText("RailResizeName", If(_hostRail IsNot Nothing, New Func(Of String)(Function() _hostRail.RailResizeName), Nothing))
            End Get
        End Property

        ' --- IKitDetailsStrings ----------------------------------------------------------------

        Public ReadOnly Property DetailsResizeName As String Implements IKitDetailsStrings.DetailsResizeName
            Get
                Return GetText("DetailsResizeName", If(_hostDetails IsNot Nothing, New Func(Of String)(Function() _hostDetails.DetailsResizeName), Nothing))
            End Get
        End Property

        ' --- IKitKeyTesterStrings --------------------------------------------------------------

        Public ReadOnly Property TesterPrompt As String Implements IKitKeyTesterStrings.TesterPrompt
            Get
                Return GetText("TesterPrompt", If(_hostKeyTester IsNot Nothing, New Func(Of String)(Function() _hostKeyTester.TesterPrompt), Nothing))
            End Get
        End Property

        Public Function TesterNothing(key As String) As String Implements IKitKeyTesterStrings.TesterNothing
            Return GetFormatted("TesterNothing", If(_hostKeyTester IsNot Nothing, New Func(Of String)(Function() _hostKeyTester.TesterNothing(key)), Nothing), If(key, ""))
        End Function

        Public ReadOnly Property TesterUnreadable As String Implements IKitKeyTesterStrings.TesterUnreadable
            Get
                Return GetText("TesterUnreadable", If(_hostKeyTester IsNot Nothing, New Func(Of String)(Function() _hostKeyTester.TesterUnreadable), Nothing))
            End Get
        End Property

        ' --- IKitResetStrings ------------------------------------------------------------------

        Public ReadOnly Property ResetPage As String Implements IKitResetStrings.ResetPage
            Get
                Return GetText("ResetPage", PickHostReset(Function(h) h.ResetPage))
            End Get
        End Property

        Public ReadOnly Property UndoReset As String Implements IKitResetStrings.UndoReset
            Get
                Return GetText("UndoReset", PickHostReset(Function(h) h.UndoReset))
            End Get
        End Property

        Public Function ResetQuestion(count As Integer) As String Implements IKitResetStrings.ResetQuestion
            Return FormatCountKey("ResetQuestion", "ResetQuestionOne", count, PickHostReset(Function(h) h.ResetQuestion(count)))
        End Function

        Public Function ResetChange(caption As String, current As String, target As String) As String Implements IKitResetStrings.ResetChange
            Return GetFormatted("ResetChange", PickHostReset(Function(h) h.ResetChange(caption, current, target)),
                                If(caption, ""), If(current, ""), If(target, ""))
        End Function

        Public ReadOnly Property ResetNothing As String Implements IKitResetStrings.ResetNothing
            Get
                Return GetText("ResetNothing", PickHostReset(Function(h) h.ResetNothing))
            End Get
        End Property

        Public Function ResetDone(count As Integer) As String Implements IKitResetStrings.ResetDone
            Return FormatCountKey("ResetDone", "ResetDoneOne", count, PickHostReset(Function(h) h.ResetDone(count)))
        End Function

        Public Function UndoDone(restored As Integer, total As Integer) As String Implements IKitResetStrings.UndoDone
            Return FormatRestoredKey("UndoDone", "UndoDoneOne", "UndoDoneAll", restored, total,
                                     PickHostReset(Function(h) h.UndoDone(restored, total)))
        End Function

        Public ReadOnly Property ValueOn As String Implements IKitResetStrings.ValueOn
            Get
                Return GetText("ValueOn", PickHostReset(Function(h) h.ValueOn))
            End Get
        End Property

        Public ReadOnly Property ValueOff As String Implements IKitResetStrings.ValueOff
            Get
                Return GetText("ValueOff", PickHostReset(Function(h) h.ValueOff))
            End Get
        End Property

        Public ReadOnly Property ValueEmpty As String Implements IKitResetStrings.ValueEmpty
            Get
                Return GetText("ValueEmpty", PickHostReset(Function(h) h.ValueEmpty))
            End Get
        End Property

        ' --- IKitTransferStrings ---------------------------------------------------------------

        Public ReadOnly Property ExportCaption As String Implements IKitTransferStrings.ExportCaption
            Get
                Return GetText("ExportCaption", PickHostTransfer(Function(h) h.ExportCaption))
            End Get
        End Property

        Public ReadOnly Property ImportCaption As String Implements IKitTransferStrings.ImportCaption
            Get
                Return GetText("ImportCaption", PickHostTransfer(Function(h) h.ImportCaption))
            End Get
        End Property

        Public ReadOnly Property UndoImportCaption As String Implements IKitTransferStrings.UndoImportCaption
            Get
                Return GetText("UndoImportCaption", PickHostTransfer(Function(h) h.UndoImportCaption))
            End Get
        End Property

        Public ReadOnly Property ExportTitle As String Implements IKitTransferStrings.ExportTitle
            Get
                Return GetText("ExportTitle", PickHostTransfer(Function(h) h.ExportTitle))
            End Get
        End Property

        Public ReadOnly Property ExportSubject As String Implements IKitTransferStrings.ExportSubject
            Get
                Return GetText("ExportSubject", PickHostTransfer(Function(h) h.ExportSubject))
            End Get
        End Property

        Public ReadOnly Property ExportNothing As String Implements IKitTransferStrings.ExportNothing
            Get
                Return GetText("ExportNothing", PickHostTransfer(Function(h) h.ExportNothing))
            End Get
        End Property

        Public Function ExportDone(count As Integer) As String Implements IKitTransferStrings.ExportDone
            Return FormatCountKey("ExportDone", "ExportDoneOne", count, PickHostTransfer(Function(h) h.ExportDone(count)))
        End Function

        Public ReadOnly Property ExportFailed As String Implements IKitTransferStrings.ExportFailed
            Get
                Return GetText("ExportFailed", PickHostTransfer(Function(h) h.ExportFailed))
            End Get
        End Property

        Public ReadOnly Property ImportPickTitle As String Implements IKitTransferStrings.ImportPickTitle
            Get
                Return GetText("ImportPickTitle", PickHostTransfer(Function(h) h.ImportPickTitle))
            End Get
        End Property

        Public ReadOnly Property ImportPickSubject As String Implements IKitTransferStrings.ImportPickSubject
            Get
                Return GetText("ImportPickSubject", PickHostTransfer(Function(h) h.ImportPickSubject))
            End Get
        End Property

        Public Function Refused(fault As SettingsDocumentFault, detail As String) As String Implements IKitTransferStrings.Refused
            Dim key As String
            Select Case fault
                Case SettingsDocumentFault.Unreadable : key = "Refused.Unreadable"
                Case SettingsDocumentFault.TooLarge : key = "Refused.TooLarge"
                Case SettingsDocumentFault.NotUtf8 : key = "Refused.NotUtf8"
                Case SettingsDocumentFault.TooDeep : key = "Refused.TooDeep"
                Case SettingsDocumentFault.DuplicateKey : key = "Refused.DuplicateKey"
                Case SettingsDocumentFault.WrongFormat : key = "Refused.WrongFormat"
                Case SettingsDocumentFault.NewerVersion : key = "Refused.NewerVersion"
                Case SettingsDocumentFault.Incomplete : key = "Refused.Incomplete"
                Case Else : key = "Refused.Other"
            End Select
            Return GetFormatted(key, PickHostTransfer(Function(h) h.Refused(fault, detail)), If(detail, ""))
        End Function

        Public ReadOnly Property ImportTitle As String Implements IKitTransferStrings.ImportTitle
            Get
                Return GetText("ImportTitle", PickHostTransfer(Function(h) h.ImportTitle))
            End Get
        End Property

        Public Function SourceLine(producer As String, exportedAt As String) As String Implements IKitTransferStrings.SourceLine
            Dim hostFn As Func(Of String) = PickHostTransfer(Function(h) h.SourceLine(producer, exportedAt))
            Dim hasProducer As Boolean = Not String.IsNullOrEmpty(producer)
            Dim hasDate As Boolean = Not String.IsNullOrEmpty(exportedAt)
            If Not hasProducer AndAlso Not hasDate Then
                Return GetText("SourceLineNone", hostFn)
            End If
            If Not hasDate Then
                Return GetFormatted("SourceLineProducer", hostFn, producer)
            End If
            If Not hasProducer Then
                Return GetFormatted("SourceLineDate", hostFn, exportedAt)
            End If
            Return GetFormatted("SourceLine", hostFn, producer, exportedAt)
        End Function

        Public ReadOnly Property ImportNothing As String Implements IKitTransferStrings.ImportNothing
            Get
                Return GetText("ImportNothing", PickHostTransfer(Function(h) h.ImportNothing))
            End Get
        End Property

        Public ReadOnly Property ModeCaption As String Implements IKitTransferStrings.ModeCaption
            Get
                Return GetText("ModeCaption", PickHostTransfer(Function(h) h.ModeCaption))
            End Get
        End Property

        Public ReadOnly Property ModeMerge As String Implements IKitTransferStrings.ModeMerge
            Get
                Return GetText("ModeMerge", PickHostTransfer(Function(h) h.ModeMerge))
            End Get
        End Property

        Public ReadOnly Property ModeReplace As String Implements IKitTransferStrings.ModeReplace
            Get
                Return GetText("ModeReplace", PickHostTransfer(Function(h) h.ModeReplace))
            End Get
        End Property

        Public ReadOnly Property PartsCaption As String Implements IKitTransferStrings.PartsCaption
            Get
                Return GetText("PartsCaption", PickHostTransfer(Function(h) h.PartsCaption))
            End Get
        End Property

        Public Function PartCaption(title As String, count As Integer) As String Implements IKitTransferStrings.PartCaption
            Return GetFormatted("PartCaption", PickHostTransfer(Function(h) h.PartCaption(title, count)), If(title, ""), count)
        End Function

        Public Function ChangeLine(caption As String, current As String, target As String) As String Implements IKitTransferStrings.ChangeLine
            Return GetFormatted("ChangeLine", PickHostTransfer(Function(h) h.ChangeLine(caption, current, target)),
                                If(caption, ""), If(current, ""), If(target, ""))
        End Function

        Public Function ReplaceOnlyLine(caption As String, current As String, target As String) As String Implements IKitTransferStrings.ReplaceOnlyLine
            Return GetFormatted("ReplaceOnlyLine", PickHostTransfer(Function(h) h.ReplaceOnlyLine(caption, current, target)),
                                If(caption, ""), If(current, ""), If(target, ""))
        End Function

        Public ReadOnly Property SkippedCaption As String Implements IKitTransferStrings.SkippedCaption
            Get
                Return GetText("SkippedCaption", PickHostTransfer(Function(h) h.SkippedCaption))
            End Get
        End Property

        Public Function SkipText(reason As SkipReason, subject As String) As String Implements IKitTransferStrings.SkipText
            Dim key As String
            Select Case reason
                Case SkipReason.OtherProduct : key = "SkipText.OtherProduct"
                Case SkipReason.UnknownSetting : key = "SkipText.UnknownSetting"
                Case SkipReason.UnknownPart : key = "SkipText.UnknownPart"
                Case SkipReason.UnknownRow : key = "SkipText.UnknownRow"
                Case SkipReason.BadValue : key = "SkipText.BadValue"
                Case Else : key = "SkipText.OutOfRange"
            End Select
            Return GetFormatted(key, PickHostTransfer(Function(h) h.SkipText(reason, subject)), If(subject, ""))
        End Function

        Public Function ImportButton(count As Integer) As String Implements IKitTransferStrings.ImportButton
            Return FormatCountKey("ImportButton", "ImportButtonOne", count, PickHostTransfer(Function(h) h.ImportButton(count)))
        End Function

        Public Function ImportDone(count As Integer) As String Implements IKitTransferStrings.ImportDone
            Return FormatCountKey("ImportDone", "ImportDoneOne", count, PickHostTransfer(Function(h) h.ImportDone(count)))
        End Function

        Public ReadOnly Property ImportFailed As String Implements IKitTransferStrings.ImportFailed
            Get
                Return GetText("ImportFailed", PickHostTransfer(Function(h) h.ImportFailed))
            End Get
        End Property

        Public Function UndoImportDone(restored As Integer, total As Integer) As String Implements IKitTransferStrings.UndoImportDone
            Return FormatRestoredKey("UndoImportDone", "UndoImportDoneOne", "UndoImportDoneAll", restored, total,
                                     PickHostTransfer(Function(h) h.UndoImportDone(restored, total)))
        End Function

    End Class

End Namespace
