Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

''' <summary>
''' The plain mapping between <see cref="ShareRootParams"/> and what the resource-parameters editor shows
''' (ticket FMSWIN-0400, slice 11-D1; structure sm-folders 5.1, decision DS-2). No control and no window type
''' here: the form reads and writes its controls and forwards the values.
''' </summary>
Friend NotInheritable Class ResourceParamsDraft

    Private Sub New()
    End Sub

    ''' <summary>Access choice: the folder is a copy/move destination (writable, wins over read-only).</summary>
    Friend Const AccessDestination As String = "destination"
    ''' <summary>Access choice: the server forbids changes.</summary>
    Friend Const AccessReadOnly As String = "readonly"
    ''' <summary>Access choice: the phone may add, rename and delete (the default).</summary>
    Friend Const AccessReadWrite As String = "readwrite"

    ''' <summary>Profile tokens in the order of the editor's list (FMSCFG section 3.1); the first is the default.</summary>
    Friend Shared ReadOnly ProfileTokens As String() =
        {"none", "audio_library", "video_library", "photo_storage", "documents", "all_files"}

    ''' <summary>Media-type tokens in the order of the editor's rows (FMSCFG section 3.2).</summary>
    Friend Shared ReadOnly MediaTokens As String() =
        {"image", "video", "audio", "gif", "text", "pdf", "epub", "office"}

    ' --- load ------------------------------------------------------------------

    ''' <summary>The name the editor starts with: the stored label, else the folder name.</summary>
    Friend Shared Function DisplayLabel(p As ShareRootParams, folderName As String) As String
        Return If(p.Label.Trim().Length > 0, p.Label, folderName)
    End Function

    ''' <summary>Index into <see cref="ProfileTokens"/> of the stored profile; 0 for none or an unknown token.</summary>
    Friend Shared Function ProfileIndex(p As ShareRootParams) As Integer
        Dim idx As Integer = Array.IndexOf(ProfileTokens, If(p.Profile, "none"))
        Return If(idx >= 0, idx, 0)
    End Function

    ''' <summary>Indexes into <see cref="MediaTokens"/> of the stored media types; unknown tokens are skipped.</summary>
    Friend Shared Function MediaIndexes(p As ShareRootParams) As IReadOnlyList(Of Integer)
        Dim result As New List(Of Integer)()
        If p.MediaTypes IsNot Nothing Then
            For Each t As String In p.MediaTypes
                Dim i As Integer = Array.IndexOf(MediaTokens, t)
                If i >= 0 Then result.Add(i)
            Next
        End If
        Return result
    End Function

    ''' <summary>The load mapping of DS-2: <c>IsDestination</c> -> destination, else <c>IsReadOnly</c> -> readonly,
    ''' else readwrite (destination wins, as <see cref="ShareRootParams.IsWritable"/> defines it).</summary>
    Friend Shared Function AccessChoice(p As ShareRootParams) As String
        If p.IsDestination Then Return AccessDestination
        If p.IsReadOnly Then Return AccessReadOnly
        Return AccessReadWrite
    End Function

    ''' <summary>True when <paramref name="slideSeconds"/> is a value the slideshow field can hold (1..3600).</summary>
    Friend Shared Function SlideshowInRange(slideSeconds As Integer) As Boolean
        Return slideSeconds >= 1 AndAlso slideSeconds <= 3600
    End Function

    ' --- save ------------------------------------------------------------------

    ''' <summary>The save mapping of DS-2: writes the editor's values into <paramref name="p"/> and returns a copy.
    ''' <paramref name="access"/> is one of the three access choices (anything else is readwrite):
    ''' destination -> <c>IsDestination</c> True, <c>IsReadOnly</c> False; readonly -> <c>IsReadOnly</c> True,
    ''' <c>IsDestination</c> False; readwrite -> both False. The soft hint is stored as given (greyed, never cleared,
    ''' while the destination is chosen). <c>HasDestinationColor</c> is always False: the Android app decides the chip
    ''' colour. The label is stored empty when it is empty or equals the folder name; a profile that is not a token
    ''' is stored as none; the comment and the PIN are trimmed.</summary>
    Friend Shared Function Apply(p As ShareRootParams, access As String, softRo As Boolean,
                                 label As String, folderName As String, profile As String,
                                 mediaTypes As IEnumerable(Of String),
                                 scanSubdirectories As Boolean, showSubfoldersAsItems As Boolean,
                                 showHiddenFiles As Boolean, allFiles As Boolean,
                                 comment As String, accessPin As String, slideshowSeconds As Integer) As ShareRootParams
        Dim name As String = If(label, "").Trim()
        p.Label = If(name.Length = 0 OrElse name = folderName, "", name)

        p.Profile = If(Array.IndexOf(ProfileTokens, profile) >= 0, profile, ProfileTokens(0))

        Dim media As New List(Of String)()
        If mediaTypes IsNot Nothing Then media.AddRange(mediaTypes)
        p.MediaTypes = media

        p.ScanSubdirectories = scanSubdirectories
        p.ShowSubfoldersAsItems = showSubfoldersAsItems
        p.ShowHiddenFiles = showHiddenFiles
        p.AllFiles = allFiles
        p.IsReadOnly = String.Equals(access, AccessReadOnly, StringComparison.Ordinal)
        p.SoftReadOnly = softRo
        p.IsDestination = String.Equals(access, AccessDestination, StringComparison.Ordinal)
        p.HasDestinationColor = False   ' the Android app decides the chip colour

        p.Comment = If(comment, "").Trim()
        p.AccessPin = If(accessPin, "").Trim()
        p.SlideshowInterval = slideshowSeconds

        Return p.Clone()
    End Function

End Class
