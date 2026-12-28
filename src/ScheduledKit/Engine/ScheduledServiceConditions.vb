Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Linq
Imports System.Runtime.InteropServices

''' <summary>Conditions of the service process (rules 10 and 31). None belongs in an operation's stored halt.</summary>
Friend Module ScheduledServiceConditions
    <DllImport("kernel32.dll", EntryPoint:="GetDriveTypeW", CharSet:=CharSet.Unicode)>
    Private Function GetDriveType(root As String) As UInteger
    End Function

    Friend Function IsFixed(root As String) As Boolean
        Return GetDriveType(root) = CUInt(DriveType.Fixed)
    End Function

    Friend Function UnreachableLetter(op As ScheduledOperation, fixedVolume As Func(Of String, Boolean)) As String
        ' A backup set has no source location (SCHEDULED-OPERATIONS 0.5).
        Dim letter As String = If(op.IsBackupSet, "", UnreachableLetter(op.Source, fixedVolume))
        If letter.Length = 0 AndAlso op.NeedsDestination Then letter = UnreachableLetter(op.Destination, fixedVolume)
        Return letter
    End Function

    Private Function UnreachableLetter(location As ScheduledLocation, fixedVolume As Func(Of String, Boolean)) As String
        If location.Kind <> ScheduledLocationKind.Path Then Return ""
        Dim path As String = If(location.Path, "")
        If path.Length < 2 OrElse Not Char.IsAsciiLetter(path(0)) OrElse path(1) <> ":"c Then Return ""
        Dim letter As String = path.Substring(0, 2).ToUpperInvariant()
        Return If(fixedVolume(letter & "\"), "", letter)
    End Function

    Friend Function Capabilities(fill As Boolean, backup As Boolean, dated As Boolean, exchange As Boolean,
                                 Optional backupSet As Boolean = False, Optional backupSetDated As Boolean = False) As String()
        Dim result As New List(Of String) From {"copy", "move", "delete", "archive", "side:path", "side:resource"}
        If fill Then result.Add("fill_free_space")
        If backup Then result.Add("backup")
        If dated Then result.Add("backup_dated")
        If backupSet Then result.Add("backup_set")
        If backupSetDated Then result.Add("backup_set_dated")
        If exchange Then result.Add("side:drive")
        Return result.ToArray()
    End Function

    Friend Function Supports(op As ScheduledOperation, capabilities As String()) As Boolean
        Dim action As String = ScheduledJson.WireAction(op)
        Return capabilities.Contains(action, StringComparer.OrdinalIgnoreCase) AndAlso
            (op.IsBackupSet OrElse capabilities.Contains("side:" & op.Source.Kind.ToString().ToLowerInvariant(), StringComparer.OrdinalIgnoreCase)) AndAlso
            (Not op.NeedsDestination OrElse capabilities.Contains("side:" & op.Destination.Kind.ToString().ToLowerInvariant(), StringComparer.OrdinalIgnoreCase))
    End Function
End Module
