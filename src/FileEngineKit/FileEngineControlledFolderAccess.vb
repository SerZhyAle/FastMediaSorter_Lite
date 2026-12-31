Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.IO
Imports System.Security
Imports Microsoft.Win32

''' <summary>
''' Controlled Folder Access check (WINDOWS-FILE-ENGINE v0.3 rule 16). In block mode a refusal the engine
''' reports as an ordinary failure is a block of the engine, so the host runs its own implementation once.
''' </summary>
Friend NotInheritable Class FileEngineControlledFolderAccess

    Private Const PolicyKey As String = "SOFTWARE\Policies\Microsoft\Windows Defender\Windows Defender Exploit Guard\Controlled Folder Access"
    Private Const LocalKey As String = "SOFTWARE\Microsoft\Windows Defender\Windows Defender Exploit Guard\Controlled Folder Access"
    Private Const ModeValue As String = "EnableControlledFolderAccess"
    Private Const BlockMode As Integer = 1

    ''' <summary>Counters of the envelope that say the run completed an item.</summary>
    Private Shared ReadOnly CompletedWorkKeys As String() = {
        "addedFiles", "addedFolders", "archivedFiles", "changed", "copiedFiles", "created", "createdFiles",
        "createdFolders", "deleted", "deletedEntries", "deletedFiles", "deletedFolders", "files", "filesChanged",
        "filesCreated", "filesDeleted", "filesWritten", "itemsCopied", "itemsMoved", "moved", "movedFiles",
        "movedFolders", "renamedFiles", "replacedFiles", "restored", "restoredCount", "resumedFiles",
        "succeededSteps", "successfulCommands", "updatedFiles", "wipedFiles", "writtenFiles"}

    Private Sub New()
    End Sub

    ''' <summary>Turns <paramref name="result"/> into a fallback when the rule applies; otherwise leaves it as it is.</summary>
    Public Shared Function Apply(result As FileEngineExecutionResult,
                                 options As FileEngineRunOptions) As FileEngineExecutionResult

        If result Is Nothing OrElse options Is Nothing Then Return result
        If Not result.UsableAnswer OrElse result.Succeeded OrElse result.ShouldFallback Then Return result
        If result.StopRequested OrElse result.OutcomeKind = FileEngineOutcomeKind.Stopped Then Return result
        If result.Verdict = FileEngineVerdict.Failed Then Return result
        If Not IsBlockShapedReason(result.Reason, options.SourceSeen) Then Return result
        If ReportsCompletedItem(result) Then Return result

        Dim probe As Func(Of Boolean) = options.ControlledFolderAccessProbe
        If probe Is Nothing Then probe = AddressOf IsBlockModeOn
        If Not probe() Then Return result

        result.ShouldFallback = True
        result.FallbackKind = FileEngineFallbackKind.BlockedOrQuarantined
        result.OutcomeKind = FileEngineOutcomeKind.FallbackRequired
        Return result
    End Function

    Private Shared Function IsBlockShapedReason(reason As String, sourceSeen As Boolean) As Boolean
        Select Case If(reason, "").Trim().ToLowerInvariant()
            Case "permission", "access-denied", "permission-denied"
                Return True
            Case "target-missing", "not-found"
                Return sourceSeen
            Case Else
                Return False
        End Select
    End Function

    Private Shared Function ReportsCompletedItem(result As FileEngineExecutionResult) As Boolean
        If result.UndoAvailable Then Return True
        If result.Counts Is Nothing Then Return False
        For Each key As String In CompletedWorkKeys
            Dim value As Long = 0L
            If result.Counts.AllNumbers.TryGetValue(key, value) AndAlso value > 0L Then Return True
        Next
        Return False
    End Function

    ''' <summary>The Policies value decides when it exists; only 1 is block mode.</summary>
    Private Shared Function IsBlockModeOn() As Boolean
        Dim mode As Integer? = ReadMode(PolicyKey)
        If Not mode.HasValue Then mode = ReadMode(LocalKey)
        Return mode.HasValue AndAlso mode.Value = BlockMode
    End Function

    Private Shared Function ReadMode(subKey As String) As Integer?
        Try
            Using hive As RegistryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
                Using key As RegistryKey = hive.OpenSubKey(subKey, writable:=False)
                    If key Is Nothing Then Return Nothing
                    Dim raw As Object = key.GetValue(ModeValue)
                    If TypeOf raw Is Integer Then Return DirectCast(raw, Integer)
                    Return Nothing
                End Using
            End Using
        Catch ex As SecurityException
            Return Nothing
        Catch ex As UnauthorizedAccessException
            Return Nothing
        Catch ex As IOException
            Return Nothing
        End Try
    End Function

End Class
