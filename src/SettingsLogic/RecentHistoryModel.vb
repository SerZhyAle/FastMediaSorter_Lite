#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic

''' <summary>One entry of a recent list: the stored path, whether it is a folder, and the two halves the list shows.</summary>
Friend NotInheritable Class HistoryRow

    Friend Sub New(path As String, isFolder As Boolean)
        _path = If(path, String.Empty)
        _isFolder = isFolder
        _name = LeafOf(_path)
        _folder = FolderOf(_path)
    End Sub

    Private ReadOnly _path As String
    Private ReadOnly _isFolder As Boolean
    Private ReadOnly _name As String
    Private ReadOnly _folder As String

    Friend ReadOnly Property Path As String
        Get
            Return _path
        End Get
    End Property

    Friend ReadOnly Property IsFolder As Boolean
        Get
            Return _isFolder
        End Get
    End Property

    ''' <summary>The last part of the path (the file or folder name); the path itself for a root.</summary>
    Friend ReadOnly Property Name As String
        Get
            Return _name
        End Get
    End Property

    ''' <summary>The folder that holds the entry; "" for a root.</summary>
    Friend ReadOnly Property Folder As String
        Get
            Return _folder
        End Get
    End Property

    Private Shared Function LeafOf(path As String) As String
        Dim trimmed As String = WithoutTrailingSeparator(path)
        Dim name As String = String.Empty
        Try
            name = System.IO.Path.GetFileName(trimmed)
        Catch ex As ArgumentException
            name = String.Empty
        End Try
        Return If(String.IsNullOrEmpty(name), path, name)
    End Function

    Private Shared Function FolderOf(path As String) As String
        Dim trimmed As String = WithoutTrailingSeparator(path)
        Try
            Return If(System.IO.Path.GetDirectoryName(trimmed), String.Empty)
        Catch ex As ArgumentException
            Return String.Empty
        End Try
    End Function

    Private Shared Function WithoutTrailingSeparator(path As String) As String
        If path.Length > 3 Then Return path.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar)
        Return path
    End Function

End Class

''' <summary>
''' The two recent lists of the history dialog and page over copies of the viewer's lists: the rows newest first,
''' removal and clearing. The lists are stored the opposite way round (files newest LAST, folders newest FIRST,
''' <c>Utils.RecentNewestFirst</c>); <see cref="Files"/> and <see cref="Folders"/> hand them back in the stored order,
''' which is what <c>Main_Form.ReplaceRecentHistory</c> takes (FMSWIN-0393 specs/21 slice 21-A1).
''' </summary>
Friend NotInheritable Class RecentHistoryModel

    Private ReadOnly _files As List(Of String)
    Private ReadOnly _folders As List(Of String)

    Friend Sub New(files As IEnumerable(Of String), folders As IEnumerable(Of String))
        _files = New List(Of String)(If(files, New List(Of String)()))
        _folders = New List(Of String)(If(folders, New List(Of String)()))
    End Sub

    ''' <summary>The rows of one list, newest first.</summary>
    Friend Function Rows(folders As Boolean) As IReadOnlyList(Of HistoryRow)
        Dim ordered As List(Of String) = Utils.RecentNewestFirst(If(folders, _folders, _files), storedNewestFirst:=folders)
        Dim result As New List(Of HistoryRow)(ordered.Count)
        For Each entry As String In ordered
            result.Add(New HistoryRow(entry, folders))
        Next
        Return result.AsReadOnly()
    End Function

    ''' <summary>Removes the entries of one list; a path of the other list with the same text stays.</summary>
    Friend Sub Remove(paths As IEnumerable(Of String), folders As Boolean)
        If paths Is Nothing Then Return
        Dim list As List(Of String) = If(folders, _folders, _files)
        For Each entry As String In New List(Of String)(paths)
            list.Remove(entry)
        Next
    End Sub

    ''' <summary>Empties one list.</summary>
    Friend Sub Clear(folders As Boolean)
        If folders Then _folders.Clear() Else _files.Clear()
    End Sub

    ''' <summary>The file list in its stored order (newest last).</summary>
    Friend Function Files() As List(Of String)
        Return New List(Of String)(_files)
    End Function

    ''' <summary>The folder list in its stored order (newest first).</summary>
    Friend Function Folders() As List(Of String)
        Return New List(Of String)(_folders)
    End Function

End Class
#End If
