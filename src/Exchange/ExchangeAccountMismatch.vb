#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic

' FMSWIN-1506: pure dormant read-only detector comparing the Share Manager's single account
' (ExchangeAccountStore) with the viewer's active non-guest circle entries (ExchangeEntryStore).
' Pure library file: net48-compatible BCL only, zero UI strings, zero logging, never creates storage.

Friend Enum ExchangeAccountMismatchKind
    None = 0
    ShareManagerNotConfigured = 1
    DifferentAccount = 2
End Enum

''' <summary>Immutable mismatch summary. ToString never includes server, login, entry id, or fingerprint.</summary>
Friend NotInheritable Class ExchangeAccountMismatchReport

    Public Shared ReadOnly NoMismatch As New ExchangeAccountMismatchReport(ExchangeAccountMismatchKind.None)

    Public ReadOnly Kind As ExchangeAccountMismatchKind
    Public ReadOnly ViewerEntryId As String
    Public ReadOnly ViewerServer As String
    Public ReadOnly ViewerLogin As String
    Public ReadOnly ManagerServer As String
    Public ReadOnly ManagerLogin As String

    Public Sub New(kind As ExchangeAccountMismatchKind,
                   Optional viewerEntryId As String = "",
                   Optional viewerServer As String = "",
                   Optional viewerLogin As String = "",
                   Optional managerServer As String = "",
                   Optional managerLogin As String = "")
        Me.Kind = kind
        Me.ViewerEntryId = If(viewerEntryId, "")
        Me.ViewerServer = If(viewerServer, "")
        Me.ViewerLogin = If(viewerLogin, "")
        Me.ManagerServer = If(managerServer, "")
        Me.ManagerLogin = If(managerLogin, "")
    End Sub

    Public Overrides Function ToString() As String
        Return "ExchangeAccountMismatchReport(" & Kind.ToString() & ")"
    End Function

End Class

''' <summary>Dormant read-only account mismatch detector between Share Manager and viewer circle entries.</summary>
Friend NotInheritable Class ExchangeAccountMismatch

    Private Sub New()
    End Sub

    ''' <summary>Pure read over stored accounts and viewer entries; creates no registry keys, folders, or files.</summary>
    Public Shared Function Detect(accounts As ExchangeAccountStore,
                                  entries As ExchangeEntryStore) As ExchangeAccountMismatchReport
        If entries Is Nothing Then Return ExchangeAccountMismatchReport.NoMismatch
        Dim viewerEntries As List(Of ExchangeEntry) = entries.Load()
        If viewerEntries Is Nothing OrElse viewerEntries.Count = 0 Then Return ExchangeAccountMismatchReport.NoMismatch
        Dim managerAccount As ExchangeAccount = If(accounts Is Nothing, Nothing, accounts.Load())
        Return Detect(managerAccount, viewerEntries,
                      Function(entryId As String) As Boolean
                          If Not ExchangeEntryStore.IsValidEntryId(entryId) Then Return False
                          Dim circleStore As IExchangeCircleStore = entries.CircleStoreFor(entryId)
                          Return circleStore IsNot Nothing AndAlso circleStore.Exists()
                      End Function)
    End Function

    ''' <summary>Pure mismatch decision over loaded account, viewer entries, and active-circle predicate.</summary>
    Public Shared Function Detect(managerAccount As ExchangeAccount,
                                  viewerEntries As IReadOnlyList(Of ExchangeEntry),
                                  hasCircleState As Func(Of String, Boolean)) As ExchangeAccountMismatchReport
        If viewerEntries Is Nothing OrElse viewerEntries.Count = 0 OrElse hasCircleState Is Nothing Then
            Return ExchangeAccountMismatchReport.NoMismatch
        End If

        Dim activeEntries As New List(Of ExchangeEntry)()
        For Each entry As ExchangeEntry In viewerEntries
            If entry Is Nothing OrElse entry.IsGuest OrElse String.IsNullOrEmpty(entry.Id) Then Continue For
            If hasCircleState.Invoke(entry.Id) Then activeEntries.Add(entry)
        Next
        If activeEntries.Count = 0 Then Return ExchangeAccountMismatchReport.NoMismatch

        Dim primary As ExchangeEntry = activeEntries(0)
        If managerAccount Is Nothing Then
            Return New ExchangeAccountMismatchReport(
                ExchangeAccountMismatchKind.ShareManagerNotConfigured,
                primary.Id, primary.Server, primary.Login, "", "")
        End If

        For Each entry As ExchangeEntry In activeEntries
            If IsSameAccount(entry, managerAccount) Then Return ExchangeAccountMismatchReport.NoMismatch
        Next

        Return New ExchangeAccountMismatchReport(
            ExchangeAccountMismatchKind.DifferentAccount,
            primary.Id, primary.Server, primary.Login, managerAccount.Server, managerAccount.Login)
    End Function

    Private Shared Function IsSameAccount(entry As ExchangeEntry, managerAccount As ExchangeAccount) As Boolean
        Dim entryIdentity As String = ExchangeEntryStore.IdentityOf(entry.Server, entry.Login)
        Dim managerIdentity As String = ExchangeEntryStore.IdentityOf(managerAccount.Server, managerAccount.Login)
        If String.Equals(entryIdentity, managerIdentity, StringComparison.Ordinal) Then Return True

        ' Prevent false mismatch when Share Manager connects via loopback against a local server while Viewer uses its public host.
        Dim entryLogin As String = If(entry.Login, "").Trim()
        Dim managerLogin As String = If(managerAccount.Login, "").Trim()
        If entryLogin.Length > 0 AndAlso
           String.Equals(entryLogin, managerLogin, StringComparison.OrdinalIgnoreCase) AndAlso
           ExchangeTrust.IsFingerprint(entry.Pin) AndAlso
           String.Equals(entry.Pin, managerAccount.Pin, StringComparison.Ordinal) Then
            Return True
        End If

        Return False
    End Function

End Class
#End If
