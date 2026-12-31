#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Linq

' FMSWIN-1451: what "Open files" of one of the person's computers does. Pure decision, no server, no window.

''' <summary>One folder or drive the other computer offers, or one already attached here.</summary>
Friend NotInheritable Class ViewerPeerFolderRow

    Friend Sub New(resourceId As String, name As String, isProtected As Boolean, isSupported As Boolean,
                   canAuthorize As Boolean, isAttached As Boolean)
        Me.ResourceId = If(resourceId, String.Empty)
        Me.Name = If(name, String.Empty)
        Me.IsProtected = isProtected
        Me.IsSupported = isSupported
        Me.CanAuthorize = canAuthorize
        Me.IsAttached = isAttached
    End Sub

    Friend ReadOnly Property ResourceId As String
    Friend ReadOnly Property Name As String
    Friend ReadOnly Property IsProtected As Boolean
    Friend ReadOnly Property IsSupported As Boolean
    Friend ReadOnly Property CanAuthorize As Boolean
    Friend ReadOnly Property IsAttached As Boolean

End Class

Friend Enum ViewerPeerFolderAction
    OpenDirect = 0
    Choose = 1
    Explain = 2
End Enum

Friend Enum ViewerPeerFolderReason
    None = 0
    ''' <summary>No directory could be read from the exchange server.</summary>
    NoServer = 1
    Offline = 2
    SharePaused = 3
    NoFolders = 4
    Unsupported = 5
End Enum

Friend NotInheritable Class ViewerPeerFolderDecision

    Friend Sub New(action As ViewerPeerFolderAction, reason As ViewerPeerFolderReason, rows As IReadOnlyList(Of ViewerPeerFolderRow))
        Me.Action = action
        Me.Reason = reason
        Me.Rows = rows
    End Sub

    Friend ReadOnly Property Action As ViewerPeerFolderAction
    Friend ReadOnly Property Reason As ViewerPeerFolderReason
    ''' <summary>The rows that can be opened now: one for OpenDirect, the list for Choose, none for Explain.</summary>
    Friend ReadOnly Property Rows As IReadOnlyList(Of ViewerPeerFolderRow)

End Class

Friend NotInheritable Class ViewerPeerFolderPolicy

    Private Sub New()
    End Sub

    ''' <summary>An offline computer (or an unread directory) leaves only the attached folders: they open by today's road.</summary>
    Friend Shared Function Decide(directoryKnown As Boolean, online As Boolean, sharePaused As Boolean,
                                  rows As IReadOnlyList(Of ViewerPeerFolderRow)) As ViewerPeerFolderDecision
        Dim all As IReadOnlyList(Of ViewerPeerFolderRow) = If(rows, Array.Empty(Of ViewerPeerFolderRow)())
        Dim reachable As Boolean = directoryKnown AndAlso online
        Dim usable As List(Of ViewerPeerFolderRow) = all.Where(
            Function(r) r.IsAttached OrElse (reachable AndAlso r.IsSupported AndAlso r.CanAuthorize)).ToList()

        If usable.Count = 0 Then
            Dim reason As ViewerPeerFolderReason
            If Not directoryKnown Then
                reason = ViewerPeerFolderReason.NoServer
            ElseIf sharePaused Then
                reason = ViewerPeerFolderReason.SharePaused
            ElseIf Not online Then
                reason = ViewerPeerFolderReason.Offline
            ElseIf all.Count = 0 Then
                reason = ViewerPeerFolderReason.NoFolders
            Else
                reason = ViewerPeerFolderReason.Unsupported
            End If
            Return New ViewerPeerFolderDecision(ViewerPeerFolderAction.Explain, reason, usable)
        End If

        If usable.Count = 1 AndAlso (usable(0).IsAttached OrElse Not usable(0).IsProtected) Then
            Return New ViewerPeerFolderDecision(ViewerPeerFolderAction.OpenDirect, ViewerPeerFolderReason.None, usable)
        End If
        Return New ViewerPeerFolderDecision(ViewerPeerFolderAction.Choose, ViewerPeerFolderReason.None, usable)
    End Function

End Class
#End If
