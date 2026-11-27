Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Friend NotInheritable Class SceneLanguage

    Private Sub New()
    End Sub

    ''' <summary>The 13 codes of fmsl.Localization.Codes, in its order.</summary>
    Friend Shared ReadOnly Property Codes As IReadOnlyList(Of String)
        Get
            Return Global.fmsl.Localization.Codes
        End Get
    End Property

    ''' <summary>Switches the language of BOTH programs' Localization and returns a handle that restores the
    ''' two previous codes on Dispose. Always inside a Using block.</summary>
    Friend Shared Function Apply(code As String) As IDisposable
        If String.IsNullOrEmpty(code) OrElse Not ContainsOrdinal(Codes, code) Then
            Throw New ArgumentException("Unknown language code: " & If(code, "(null)"), NameOf(code))
        End If
        Dim prevViewer As String = Global.fmsl.Localization.CurrentCode
        Dim prevManager As String = Global.FastMediaSorterCompanion.Localization.CurrentCode
        Global.fmsl.Localization.CurrentCode = code
        Global.FastMediaSorterCompanion.Localization.CurrentCode = code
        Return New RestoreHandle(prevViewer, prevManager)
    End Function

    Private Shared Function ContainsOrdinal(list As IReadOnlyList(Of String), value As String) As Boolean
        For Each item As String In list
            If String.Equals(item, value, StringComparison.Ordinal) Then Return True
        Next
        Return False
    End Function

    Private NotInheritable Class RestoreHandle
        Implements IDisposable

        Private ReadOnly _prevViewer As String
        Private ReadOnly _prevManager As String
        Private _disposed As Boolean

        Friend Sub New(prevViewer As String, prevManager As String)
            _prevViewer = prevViewer
            _prevManager = prevManager
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            If _disposed Then Return
            _disposed = True
            Global.fmsl.Localization.CurrentCode = _prevViewer
            Global.FastMediaSorterCompanion.Localization.CurrentCode = _prevManager
        End Sub
    End Class

End Class
