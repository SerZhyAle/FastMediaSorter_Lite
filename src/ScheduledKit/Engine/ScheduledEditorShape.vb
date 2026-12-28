Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

' Scheduled file operations (ticket FMSWIN-0403, slice 14-A2) - which rows of the editor exist for which action.
'
' The visibility matrix of structure/sm-scheduled.md 5.2 as flags, taken from OnShapeChanged and ApplyConditionsVisibility of
' the old editor. Pure over its arguments: a hidden row keeps its value (the draft is not touched here).

''' <summary>The three ways a side is picked.</summary>
Friend Enum ScheduledPickerWay
    Folder = 0
    Resource = 1
    Drive = 2
End Enum

''' <summary>The matrix of structure/sm-scheduled.md 5.2 as flags; one instance per (action, side kinds, signed in).</summary>
Friend NotInheritable Class ScheduledEditorShape

    Private ReadOnly _action As ScheduledAction
    Private ReadOnly _sourceKind As ScheduledLocationKind
    Private ReadOnly _destinationKind As ScheduledLocationKind
    Private ReadOnly _driveSignedIn As Boolean

    ''' <summary>Copy, Move, Delete and Archive take the subfolder choice; a fill and a backup take the whole folder.</summary>
    Friend ReadOnly Property ShowsRecursive As Boolean
    Friend ReadOnly Property ShowsDestination As Boolean
    Friend ReadOnly Property ShowsConflict As Boolean
    Friend ReadOnly Property ShowsDeleteOriginals As Boolean
    Friend ReadOnly Property ShowsFill As Boolean
    Friend ReadOnly Property ShowsBackup As Boolean
    Friend ReadOnly Property ShowsConditions As Boolean
    Friend ReadOnly Property ShowsPreview As Boolean
    ''' <summary>A backup chooses what it takes: one folder, or a FileDO backup set (FMSWIN-1208).</summary>
    Friend ReadOnly Property ShowsBackupSource As Boolean
    Friend ReadOnly Property ShowsBackupSet As Boolean
    ''' <summary>False while a backup set is chosen: the set names its own folders.</summary>
    Friend ReadOnly Property ShowsSource As Boolean

    Private Sub New(action As ScheduledAction, sourceKind As ScheduledLocationKind, destinationKind As ScheduledLocationKind, driveSignedIn As Boolean,
                    backupSource As BackupSourceKind)
        _action = action
        _sourceKind = sourceKind
        _destinationKind = destinationKind
        _driveSignedIn = driveSignedIn
        Dim isFill As Boolean = action = ScheduledAction.FillFreeSpace
        Dim isBackup As Boolean = action = ScheduledAction.Backup
        ShowsDestination = action <> ScheduledAction.Delete AndAlso Not isFill
        ShowsConflict = action = ScheduledAction.Copy OrElse action = ScheduledAction.Move
        ShowsDeleteOriginals = action = ScheduledAction.Archive
        ShowsFill = isFill
        ShowsBackup = isBackup
        ShowsBackupSource = isBackup
        ShowsBackupSet = isBackup AndAlso backupSource = BackupSourceKind.BackupSet
        ShowsSource = Not ShowsBackupSet
        Dim selectsFiles As Boolean = Not isFill AndAlso Not isBackup
        ShowsRecursive = selectsFiles
        ShowsConditions = selectsFiles
        ShowsPreview = selectsFiles
    End Sub

    ''' <summary>Whether the picker of that way is drawn on that side. A fill takes a local folder only; an archive takes no
    ''' resource (Q10: the Archive side has no resource picker, as the editor does today); Google Drive is offered while signed in
    ''' or while the side already holds a Drive choice, and never for a delete source, a fill or a backup. A side the action does
    ''' not have offers nothing.</summary>
    Friend Function Offers(destination As Boolean, way As ScheduledPickerWay) As Boolean
        If destination AndAlso Not ShowsDestination Then Return False
        If Not destination AndAlso Not ShowsSource Then Return False
        Select Case way
            Case ScheduledPickerWay.Folder
                Return True
            Case ScheduledPickerWay.Resource
                If _action = ScheduledAction.Archive Then Return False
                If Not destination AndAlso _action = ScheduledAction.FillFreeSpace Then Return False
                Return True
            Case ScheduledPickerWay.Drive
                If _action = ScheduledAction.Backup Then Return False
                If destination Then Return _driveSignedIn OrElse _destinationKind = ScheduledLocationKind.Drive
                If _action = ScheduledAction.Delete OrElse _action = ScheduledAction.FillFreeSpace Then Return False
                Return _driveSignedIn OrElse _sourceKind = ScheduledLocationKind.Drive
            Case Else
                Return False
        End Select
    End Function

    Friend Shared Function [For](action As ScheduledAction, sourceKind As ScheduledLocationKind,
                                 destinationKind As ScheduledLocationKind, driveSignedIn As Boolean,
                                 Optional backupSource As BackupSourceKind = BackupSourceKind.Folder) As ScheduledEditorShape
        Return New ScheduledEditorShape(action, sourceKind, destinationKind, driveSignedIn, backupSource)
    End Function

    ''' <summary>SaveIsDestructive of D5: Delete, or Archive with delete-originals (today's rule, :870).</summary>
    Friend Shared Function Removes(action As ScheduledAction, deleteOriginals As Boolean) As Boolean
        Return action = ScheduledAction.Delete OrElse (action = ScheduledAction.Archive AndAlso deleteOriginals)
    End Function

End Class
