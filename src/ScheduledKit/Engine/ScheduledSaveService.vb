Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Runtime.InteropServices
Imports System.Security

' Scheduled file operations (ticket FMSWIN-0403, slice 14-A3) - the save transaction of the editor.
'
' The transaction of Scheduled_Operation_Form.OnSaveClicked as a service with a result object, so the old editor and the
' kit's editor save the same way: the refusals that need no store first (a sealed backup with no password, a trivial
' password), then ScheduledEngine.Upsert (validation, the definition, the arming), then the DPAPI file of a sealed backup.
' No System.Windows.Forms and no System.Windows reference; the password is never logged, stored in the result or kept.

''' <summary>What a save did (14-A3). <see cref="Issues"/> empty means the operation was stored.</summary>
Friend NotInheritable Class ScheduledSaveResult

    Private Shared ReadOnly NoIssues As IReadOnlyList(Of ScheduledIssue) = New List(Of ScheduledIssue)().AsReadOnly()

    ''' <summary>The refusals, in the order the transaction found them; empty = saved.</summary>
    Friend ReadOnly Property Issues As IReadOnlyList(Of ScheduledIssue)
    ''' <summary>The id the operation is stored under; "" when nothing was saved.</summary>
    Friend ReadOnly Property SavedId As String
    ''' <summary>The new password is the not-a-code kind (structure 5.3); nothing was saved.</summary>
    Friend ReadOnly Property TrivialPassword As Boolean
    ''' <summary>The password could not be written on this PC (D3 of 7.6); the operation IS saved.</summary>
    Friend ReadOnly Property PasswordStoreFailed As Boolean

    Friend Sub New(issues As IReadOnlyList(Of ScheduledIssue), savedId As String, trivialPassword As Boolean, passwordStoreFailed As Boolean)
        Me.Issues = If(issues, NoIssues)
        Me.SavedId = If(savedId, "")
        Me.TrivialPassword = trivialPassword
        Me.PasswordStoreFailed = passwordStoreFailed
    End Sub

    ''' <summary>True when the operation was stored (the password may still have failed, see <see cref="PasswordStoreFailed"/>).</summary>
    Friend ReadOnly Property Saved As Boolean
        Get
            Return Issues.Count = 0 AndAlso Not TrivialPassword
        End Get
    End Property

End Class

Friend NotInheritable Class ScheduledSaveService

    Private Sub New()
    End Sub

    ''' <summary>The transaction of OnSaveClicked: trivial-password check first (nothing is saved),
    ''' engine.Upsert(op, storedId), then the DPAPI write or delete. password = Nothing keeps what is stored.
    ''' The caller wipes its own copy; this method never logs or returns the password.</summary>
    Friend Shared Function Save(draft As ScheduledOperationDraft, basis As ScheduledOperation,
                                password As SecureString, engine As ScheduledEngine) As ScheduledSaveResult
        Return Save(draft, basis, password, engine, engine.StoreInstance.BackupCredentials)
    End Function

    ''' <summary>The same with the credential store given (the facts pass one that cannot write).</summary>
    Friend Shared Function Save(draft As ScheduledOperationDraft, basis As ScheduledOperation,
                                password As SecureString, engine As ScheduledEngine,
                                credentials As ScheduledBackupCredentialStore) As ScheduledSaveResult
        Dim op As ScheduledOperation = draft.ToOperation(basis)
        Dim sealedBackup As Boolean = op.Action = ScheduledAction.Backup AndAlso op.BackupSealed
        ' The string lives only in this method; no field, result or log ever holds it.
        Dim plain As String = If(sealedBackup, PlainOf(password), "")
        If sealedBackup Then
            Dim storedId As String = If(basis Is Nothing, "", If(basis.Id, ""))
            If plain.Length = 0 AndAlso Not credentials.Has(storedId) Then
                Return Refused(New ScheduledIssue(ScheduledIssueCode.BackupPasswordMissing))
            End If
            If plain.Length > 0 AndAlso ScheduledBackupCredentialStore.IsTrivial(plain) Then
                Return New ScheduledSaveResult(Nothing, "", trivialPassword:=True, passwordStoreFailed:=False)
            End If
        End If

        Dim savedId As String = ""
        Dim issues As List(Of ScheduledIssue) = engine.Upsert(op, savedId)
        If issues.Count > 0 Then
            Return New ScheduledSaveResult(issues, "", trivialPassword:=False, passwordStoreFailed:=False)
        End If
        If basis IsNot Nothing Then
            basis.Id = savedId
            basis.Revision = op.Revision
            basis.IsStored = True
        End If

        Dim storeFailed As Boolean = False
        If Not sealedBackup Then
            ' Nothing sealed any more: the password has no use and is not kept.
            credentials.Delete(savedId)
        ElseIf plain.Length > 0 AndAlso Not credentials.Write(savedId, plain) Then
            ' The definition is saved; its runs wait at the "no password" wall until a password can be stored.
            storeFailed = True
        End If
        Return New ScheduledSaveResult(Nothing, savedId, trivialPassword:=False, passwordStoreFailed:=storeFailed)
    End Function

    Private Shared Function Refused(issue As ScheduledIssue) As ScheduledSaveResult
        Return New ScheduledSaveResult(New List(Of ScheduledIssue) From {issue}, "", trivialPassword:=False, passwordStoreFailed:=False)
    End Function

    ''' <summary>The characters of a SecureString as a string, "" for Nothing or an empty one. The unmanaged copy is zeroed.</summary>
    Private Shared Function PlainOf(password As SecureString) As String
        If password Is Nothing OrElse password.Length = 0 Then Return ""
        Dim pointer As IntPtr = IntPtr.Zero
        Try
            pointer = Marshal.SecureStringToGlobalAllocUnicode(password)
            Return If(Marshal.PtrToStringUni(pointer), "")
        Finally
            If pointer <> IntPtr.Zero Then Marshal.ZeroFreeGlobalAllocUnicode(pointer)
        End Try
    End Function

End Class
