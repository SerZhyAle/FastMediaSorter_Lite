#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO

Friend NotInheritable Class ManagerArchiveRules
    Private Sub New()
    End Sub

    Friend Shared Function Allowed(extract As Boolean, copyAllowed As Boolean, entries As IReadOnlyList(Of ManagerEntry),
                                   destinationWritable As Boolean) As Boolean
        If Not copyAllowed Then Return False
        If Not extract Then Return True
        Return destinationWritable AndAlso HasSingleArchive(entries)
    End Function

    Friend Shared Function ExtractRefusal(entries As IReadOnlyList(Of ManagerEntry)) As String
        Return If(HasSingleArchive(entries), Nothing, Localization.T("Выберите один архив"))
    End Function

    Private Shared Function HasSingleArchive(entries As IReadOnlyList(Of ManagerEntry)) As Boolean
        Return entries.Count = 1 AndAlso Not entries(0).IsDirectory AndAlso
            ArchiveEntryFilter.Archive_Extensions.Contains(Path.GetExtension(entries(0).Name))
    End Function

    Friend Shared Function DefaultName(now As DateTime) As String
        Return "Archive-" & now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) & ".zip"
    End Function

    Friend Shared Function ValidName(kind As ResourceKind, name As String) As String
        If ManagerCommandPlanner.ValidLeaf(kind, name) AndAlso name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) Then Return Nothing
        Return ManagerCommandPlanner.ReasonText(ManagerFailure.InvalidName)
    End Function
End Class
#End If
