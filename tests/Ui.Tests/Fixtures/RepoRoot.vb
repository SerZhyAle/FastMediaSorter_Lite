Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO

Friend NotInheritable Class RepoRoot

    Private Shared _cached As String

    Private Sub New()
    End Sub

    ''' <summary>The repository root: the first ancestor of AppContext.BaseDirectory that holds
    ''' FastMediaSorter.sln. Not found -> InvalidOperationException.</summary>
    Friend Shared ReadOnly Property Path As String
        Get
            If _cached IsNot Nothing Then Return _cached
            Dim dir As New DirectoryInfo(AppContext.BaseDirectory)
            While dir IsNot Nothing
                If File.Exists(IO.Path.Combine(dir.FullName, "FastMediaSorter.sln")) Then
                    _cached = dir.FullName
                    Return _cached
                End If
                dir = dir.Parent
            End While
            Throw New InvalidOperationException("Repository root holding FastMediaSorter.sln was not found above " & AppContext.BaseDirectory)
        End Get
    End Property

    Friend Shared Function Combine(ParamArray parts As String()) As String
        If parts Is Nothing OrElse parts.Length = 0 Then Return Path
        Dim all(parts.Length) As String
        all(0) = Path
        Array.Copy(parts, 0, all, 1, parts.Length)
        Return IO.Path.Combine(all)
    End Function

End Class
