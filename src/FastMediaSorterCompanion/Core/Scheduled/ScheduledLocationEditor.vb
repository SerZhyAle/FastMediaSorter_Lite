Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq

' Scheduled file operations (ticket FMSWIN-0403, slice 14-A2) - what the editor does with the two sides of an operation.
'
' ScheduledLocationEditor turns a location into the text a box shows and back, and builds the location a picker's answer
' means. ScheduledSidePickerModel holds the defaults and the choice lists of the resource and Google Drive pickers. Both are
' pure: no control, no dialog, no registry; a secret is never part of what they return.

Friend NotInheritable Class ScheduledLocationEditor

    Private Sub New()
    End Sub

    ''' <summary>The text box shows a path, or - for a resource or Google Drive - its name and folder (ShowLocation, :916).
    ''' Never a secret: a location holds a resource id and a name, not a credential.</summary>
    Friend Shared Function Display(location As ScheduledLocation) As String
        If location Is Nothing Then Return ""
        If location.Kind = ScheduledLocationKind.Resource Then Return location.Describe()
        If location.Kind = ScheduledLocationKind.Drive Then Return ScheduledText.ShortLocation(location)
        Return location.Path
    End Function

    ''' <summary>True when the box is typed into: a folder of this PC. A resource or Drive choice is read-only text.</summary>
    Friend Shared Function IsTypeable(location As ScheduledLocation) As Boolean
        Return location Is Nothing OrElse location.Kind = ScheduledLocationKind.Path
    End Function

    ''' <summary>What typed text means: a folder of this PC, trimmed (ReadLocation, :930).</summary>
    Friend Shared Function Parse(text As String, recursive As Boolean) As ScheduledLocation
        Return New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = If(text, "").Trim(), .Recursive = recursive}
    End Function

    ''' <summary>A folder of this PC; it replaces a resource or Google Drive choice made before.</summary>
    Friend Shared Function WithFolder(path As String, recursive As Boolean) As ScheduledLocation
        Return New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = If(path, ""), .Recursive = recursive}
    End Function

    ''' <summary>A registered resource and a folder inside it.</summary>
    Friend Shared Function WithResource(descriptor As ResourceDescriptor, folder As String, recursive As Boolean) As ScheduledLocation
        Return New ScheduledLocation With {.Kind = ScheduledLocationKind.Resource, .ResourceId = If(descriptor.Id, ""),
            .ResourceName = If(descriptor.DisplayName, ""), .Path = If(folder, ""), .Recursive = recursive}
    End Function

    ''' <summary>"Through Google Drive": the device, its resource and the label the row shows; no folder.</summary>
    Friend Shared Function WithDrive(choice As ScheduledDriveChoice) As ScheduledLocation
        Return New ScheduledLocation With {.Kind = ScheduledLocationKind.Drive, .ResourceId = choice.DeviceId, .ResourceName = choice.Label,
            .DriveResourceId = choice.ResourceId, .DriveDeviceName = choice.DeviceName, .Path = ""}
    End Function

End Class

Friend NotInheritable Class ScheduledSidePickerModel

    Private Sub New()
    End Sub

    ''' <summary>The resource the picker starts on: the one the side holds now (ids compared without case), else the first
    ''' offered; Nothing when nothing is offered.</summary>
    Friend Shared Function DefaultResource(offered As IReadOnlyList(Of ResourceDescriptor), current As ScheduledLocation) As ResourceDescriptor
        If offered Is Nothing OrElse offered.Count = 0 Then Return Nothing
        For Each descriptor As ResourceDescriptor In offered
            If current IsNot Nothing AndAlso String.Equals(descriptor.Id, current.ResourceId, StringComparison.OrdinalIgnoreCase) Then Return descriptor
        Next
        Return offered(0)
    End Function

    ''' <summary>The folder the picker starts with: the side's own folder when chosen is the resource it holds, else the resource's root.</summary>
    Friend Shared Function DefaultFolder(chosen As ResourceDescriptor, current As ScheduledLocation) As String
        If chosen Is Nothing Then Return ""
        If current IsNot Nothing AndAlso current.Path.Length > 0 AndAlso String.Equals(chosen.Id, current.ResourceId, StringComparison.OrdinalIgnoreCase) Then
            Return current.Path
        End If
        Return chosen.RootPath
    End Function

    ''' <summary>The listed choices, plus - at the end - the one the side holds when its device is not listed: opening the dialog
    ''' does not lose a choice made earlier.</summary>
    Friend Shared Function DriveChoices(listed As IReadOnlyList(Of ScheduledDriveChoice), current As ScheduledLocation) As IReadOnlyList(Of ScheduledDriveChoice)
        Dim result As New List(Of ScheduledDriveChoice)()
        If listed IsNot Nothing Then result.AddRange(listed)
        If current IsNot Nothing AndAlso current.Kind = ScheduledLocationKind.Drive AndAlso current.ResourceId.Length > 0 AndAlso
           Not result.Any(Function(c As ScheduledDriveChoice) SameChoice(c, current)) Then
            result.Add(New ScheduledDriveChoice(current.ResourceId, current.DriveDeviceName, current.DriveResourceId, current.ResourceName))
        End If
        Return result
    End Function

    ''' <summary>Choice id for 14-E's keyed ChoiceSetting: DeviceId &amp; "|" &amp; ResourceId ("|" for the no-device row).</summary>
    Friend Shared Function DriveChoiceId(choice As ScheduledDriveChoice) As String
        Return choice.DeviceId & "|" & choice.ResourceId
    End Function

    ''' <summary>The id of the choice SameChoice (Scheduled_Drive_Picker_Form.vb:90-94) matches for current; else the first
    ''' choice's id; "" for an empty list.</summary>
    Friend Shared Function DriveChoiceId(current As ScheduledLocation, choices As IReadOnlyList(Of ScheduledDriveChoice)) As String
        If choices Is Nothing OrElse choices.Count = 0 Then Return ""
        For Each choice As ScheduledDriveChoice In choices
            If SameChoice(choice, current) Then Return DriveChoiceId(choice)
        Next
        Return DriveChoiceId(choices(0))
    End Function

    ''' <summary>choice.Label; for "" the verbatim texts of :59: «Что другие устройства присылают на этот ПК» (side "source") /
    ''' «Любое из моих устройств» (side "destination").</summary>
    Friend Shared Function DriveChoiceText(choice As ScheduledDriveChoice, side As String) As String
        If choice.Label.Length > 0 Then Return choice.Label
        Return If(String.Equals(side, "source", StringComparison.Ordinal),
                  Localization.T("Что другие устройства присылают на этот ПК"),
                  Localization.T("Любое из моих устройств"))
    End Function

    Private Shared Function SameChoice(choice As ScheduledDriveChoice, current As ScheduledLocation) As Boolean
        If current Is Nothing OrElse current.Kind <> ScheduledLocationKind.Drive Then Return False
        Return String.Equals(choice.DeviceId, current.ResourceId, StringComparison.Ordinal) AndAlso
               String.Equals(choice.ResourceId, current.DriveResourceId, StringComparison.Ordinal)
    End Function

End Class
