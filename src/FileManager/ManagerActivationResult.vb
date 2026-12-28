#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic

''' <summary>
''' Typed selection result from the File Manager to the Viewer (Specification 258).
''' Modern build only.
''' </summary>
Friend NotInheritable Class ManagerActivationResult

    Friend Sub New(location As ManagerLocation, entry As ManagerEntry)
        Me.Location = location
        Me.Entry = entry
    End Sub

    Friend ReadOnly Property Location As ManagerLocation
    Friend ReadOnly Property Entry As ManagerEntry

    Friend ReadOnly Property IsRemote As Boolean
        Get
            Return Location IsNot Nothing AndAlso Location.Place IsNot Nothing AndAlso Location.Place.NeedsConnection
        End Get
    End Property

    ''' <summary>The folder path containing the activated entry in the provider's spelling.</summary>
    Friend ReadOnly Property DirectoryPath As String
        Get
            If Location Is Nothing OrElse Location.Place Is Nothing Then Return ""
            Return If(Location.DirectoryPath, "")
        End Get
    End Property

    ''' <summary>The absolute path if local, else empty.</summary>
    Friend ReadOnly Property LocalPath As String
        Get
            If Location Is Nothing OrElse Location.Place Is Nothing OrElse Location.Place.NeedsConnection OrElse Entry Is Nothing Then Return ""
            Return ManagerPathRules.Combine(Location.Place.Kind, Location.DirectoryPath, Entry.Name)
        End Get
    End Property

    ''' <summary>The full path in the provider's spelling.</summary>
    Friend ReadOnly Property FullPath As String
        Get
            If Location Is Nothing OrElse Location.Place Is Nothing OrElse Entry Is Nothing Then Return ""
            Return ManagerPathRules.Combine(Location.Place.Kind, Location.DirectoryPath, Entry.Name)
        End Get
    End Property

    ''' <summary>Finds the non-directory listed entry matching <paramref name="targetRemotePath"/>
    ''' using the provider's path-equality rules (case-sensitive POSIX for SFTP, case-insensitive
    ''' for SMB and local paths).</summary>
    Friend Shared Function FindMatchingEntry(kind As ResourceKind,
                                             entries As IReadOnlyList(Of ResourceEntry),
                                             targetRemotePath As String) As ResourceEntry
        If entries Is Nothing OrElse String.IsNullOrWhiteSpace(targetRemotePath) Then Return Nothing
        For Each item As ResourceEntry In entries
            If item Is Nothing OrElse item.IsDirectory Then Continue For
            If ManagerPathRules.AreEqual(kind, item.FullPath, targetRemotePath) Then Return item
        Next
        Return Nothing
    End Function

End Class
#End If
