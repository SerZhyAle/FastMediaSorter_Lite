#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Windows.Forms

''' <summary>Why a captured chord cannot be bound (the two refusals of the old shortcuts dialog).</summary>
Friend Enum HotkeyRefusal
    None
    ''' <summary>The system or the program keeps the chord (<c>CustomHotkeys.IsReserved</c>).</summary>
    Reserved
    ''' <summary>The key works in the viewer but has no canonical token to store (INPUT-CHORD rule 1).</summary>
    NoStandardName
End Enum

''' <summary>
''' The decisions of the shortcuts dialog over one override map (action id -> combo text, <c>"-"</c> =
''' <see cref="CustomHotkeys.NoShortcut"/>): which chord is refused and why, who owns a combo, what an
''' assignment, a clear and a reset store. Moved out of <c>Hotkeys_Form</c> so the kit page and the old
''' dialog run one implementation (FMSWIN-0393 specs/21 slice 21-A1). Pure apart from the
''' <see cref="Keys"/> type <c>CustomHotkeys</c> takes; every rule underneath is <c>CustomHotkeys</c>'.
''' </summary>
Friend NotInheritable Class HotkeyBindings

    Private ReadOnly _map As Dictionary(Of String, String)

    ''' <summary>Wraps <paramref name="bindings"/> itself (not a copy): an edit through this instance is an
    ''' edit of that map, so a window that keeps its own map can build one instance per call.</summary>
    Friend Sub New(bindings As Dictionary(Of String, String))
        _map = If(bindings, New Dictionary(Of String, String)(StringComparer.Ordinal))
    End Sub

    ''' <summary>The map this instance edits.</summary>
    Friend ReadOnly Property Map As Dictionary(Of String, String)
        Get
            Return _map
        End Get
    End Property

    Friend Shared Function FromJson(json As String) As HotkeyBindings
        Return New HotkeyBindings(CustomHotkeys.Load(json))
    End Function

    Friend Function ToJson() As String
        Return CustomHotkeys.Save(_map)
    End Function

    ''' <summary>What the action answers to now; "" when it has no shortcut (cleared, inert or none by default).</summary>
    Friend Function ComboOf(actionId As String) As String
        Dim combo As String = CustomHotkeys.EffectiveCombo(_map, CustomHotkeys.Find(actionId))
        If String.Equals(combo, CustomHotkeys.NoShortcut, StringComparison.Ordinal) Then Return String.Empty
        Return If(combo, String.Empty)
    End Function

    ''' <summary>Formats a Win32/WinForms keyData integer through <c>CustomHotkeys.FormatForBinding</c> so declaration
    ''' pages under <c>src/Ui</c> never import <c>System.Windows.Forms</c>.</summary>
    Friend Shared Function FormatKeyData(keyData As Integer) As String
        Return CustomHotkeys.FormatForBinding(CType(keyData, Keys))
    End Function

    ''' <summary>The refusal of a captured chord, or <see cref="HotkeyRefusal.None"/> when it can be bound.
    ''' Moved from <c>Hotkeys_Form.CaptureCombo</c>: an empty binding text is refused as reserved when the chord is
    ''' reserved, as unnamed when the viewer can name the key but has no canonical token for it. A press that is no
    ''' shortcut at all (a bare modifier) is <see cref="HotkeyRefusal.None"/> as well and binds nothing: the capture
    ''' ignores it without a sentence, as the old dialog did.</summary>
    Friend Function Refusal(keyData As Keys) As HotkeyRefusal
        If CustomHotkeys.FormatForBinding(keyData).Length > 0 Then Return HotkeyRefusal.None
        If CustomHotkeys.IsReserved(keyData) Then Return HotkeyRefusal.Reserved
        If CustomHotkeys.Format(keyData).Length > 0 Then Return HotkeyRefusal.NoStandardName
        Return HotkeyRefusal.None
    End Function

    ''' <summary>The action holding <paramref name="combo"/> other than <paramref name="exceptActionId"/>, or "".</summary>
    Friend Function OwnerOf(combo As String, exceptActionId As String) As String
        Dim ownerId As String = CustomHotkeys.OwnerOfCombo(_map, combo)
        If String.IsNullOrEmpty(ownerId) Then Return String.Empty
        If String.Equals(ownerId, exceptActionId, StringComparison.Ordinal) Then Return String.Empty
        Return ownerId
    End Function

    ''' <summary>Nothing means "back to the factory binding": the map holds overrides only, so an entry equal to the
    ''' factory combo is removed (moved from <c>Hotkeys_Form.Assign</c>).</summary>
    Friend Sub Assign(actionId As String, combo As String)
        Dim action As HotkeyAction = CustomHotkeys.Find(actionId)
        If action Is Nothing Then Return
        If combo Is Nothing OrElse String.Equals(combo, CustomHotkeys.Canonical(action.DefaultCombo), StringComparison.OrdinalIgnoreCase) Then
            _map.Remove(action.Id)
        Else
            _map(action.Id) = combo
        End If
    End Sub

    ''' <summary>The commit of a captured combo: nothing for a text that binds no key; otherwise the action that
    ''' holds the combo loses it (the answer «Снять у того действия») and <paramref name="actionId"/> gets it.</summary>
    Friend Sub Take(actionId As String, combo As String)
        Dim bound As String = CustomHotkeys.FormatForBinding(CustomHotkeys.Parse(combo))
        If bound.Length = 0 Then Return
        Dim ownerId As String = OwnerOf(bound, actionId)
        If ownerId.Length > 0 Then Assign(ownerId, CustomHotkeys.NoShortcut)
        Assign(actionId, bound)
    End Sub

    ''' <summary>The visible caption of an action: one placeholder names the ten move slots and one the ten copy
    ''' slots (transcribed from <c>Hotkeys_Form.ActionCaption</c>); the slot digit is <c>SlotDigit</c> for both,
    ''' so the caption never changes when the key is rebound.</summary>
    Friend Shared Function CaptionOf(action As HotkeyAction) As String
        If action Is Nothing Then Return String.Empty
        Dim slot As Integer = CustomHotkeys.RecipientSlotOf(action.Id)
        If slot > 0 Then Return Localization.TF("Переместить в папку {0}", CustomHotkeys.SlotDigit(slot))
        Dim copySlot As Integer = CustomHotkeys.CopySlotOf(action.Id)
        If copySlot > 0 Then Return Localization.TF("Копировать в папку {0}", CustomHotkeys.SlotDigit(copySlot))
        Return Localization.T(action.Caption)
    End Function

    ''' <summary>The action keeps no shortcut at all: its factory keys stop working too.</summary>
    Friend Sub Clear(actionId As String)
        Assign(actionId, CustomHotkeys.NoShortcut)
    End Sub

    ''' <summary>The action returns to its factory binding.</summary>
    Friend Sub ResetOne(actionId As String)
        Assign(actionId, Nothing)
    End Sub

    ''' <summary>True when the action currently uses its factory binding.</summary>
    Friend Function IsDefault(actionId As String) As Boolean
        Dim action As HotkeyAction = CustomHotkeys.Find(actionId)
        If action Is Nothing Then Return True
        Return String.Equals(ComboOf(actionId), CustomHotkeys.Canonical(action.DefaultCombo), StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>Every action of the catalogue returns to its factory binding; an id the catalogue does not know
    ''' (a newer producer's, INPUT-CHORD rule 3) is kept, so the next save writes it back.</summary>
    Friend Sub ResetAll()
        For Each action As HotkeyAction In CustomHotkeys.Catalog
            _map.Remove(action.Id)
        Next
    End Sub

    Friend Const AreaNavigation As String = "hotkeys.navigation"
    Friend Const AreaFiles As String = "hotkeys.files"
    Friend Const AreaView As String = "hotkeys.view"
    Friend Const AreaTools As String = "hotkeys.tools"
    Friend Const AreaVideo As String = "hotkeys.video"
    Friend Const AreaMove As String = "hotkeys.move"
    Friend Const AreaCopy As String = "hotkeys.copy"

    Private Shared ReadOnly areaTable As Dictionary(Of String, String) = BuildAreaTable()

    Private Shared Function BuildAreaTable() As Dictionary(Of String, String)
        Dim table As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Dim add As Action(Of String, String()) =
            Sub(area As String, ids As String())
                For Each id As String In ids
                    table(id) = area
                Next
            End Sub
        add(AreaNavigation, {"nextFile", "prevFile", "randomFile", "slideshow", "randomSlideshow", "firstFile", "lastFile",
                             "back10", "forward10", "back100", "forward100", "chooseFile", "jumpToNumber"})
        add(AreaFiles, {"openContent", "renameFile", "deleteFile", "deletePermanent", "undo", "mediaMenu"})
        add(AreaView, {"rotateCw", "rotateCcw", "fullScreen", "imagePanel", "zoomIn", "zoomOut", "zoomFit", "zoomActual"})
        add(AreaTools, {"ocrTranslate", "ocrAuto", "settings", "scheduledOperations", "saveSortingCheckpoint", "help"})
        add(AreaVideo, {"speedSlower", "speedFaster", "speedReset", "seekBackShort", "seekFwdShort", "seekBackMedium",
                        "seekFwdMedium", "seekBackLong", "seekFwdLong", "frameStep", "frameBack", "abLoop", "playPause",
                        "mute", "volumeUp", "volumeDown", "audioTrack", "subtitleTrack"})
        Return table
    End Function

    ''' <summary>The group of the shortcuts page an action belongs to (structure 7.2), or "" for an id the table
    ''' does not know. The ten move slots and the ten copy slots are found through their slot number.</summary>
    Friend Shared Function AreaOf(actionId As String) As String
        If String.IsNullOrEmpty(actionId) Then Return String.Empty
        If CustomHotkeys.RecipientSlotOf(actionId) > 0 Then Return AreaMove
        If CustomHotkeys.CopySlotOf(actionId) > 0 Then Return AreaCopy
        Dim area As String = Nothing
        If areaTable.TryGetValue(actionId, area) Then Return area
        Return String.Empty
    End Function

    ''' <summary>The seven group ids in page order.</summary>
    Friend Shared Function AreaIds() As String()
        Return {AreaNavigation, AreaFiles, AreaView, AreaTools, AreaVideo, AreaMove, AreaCopy}
    End Function

End Class
#End If
