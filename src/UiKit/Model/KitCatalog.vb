Namespace Model

    Public NotInheritable Class DialogScene
        Public Sub New(id As String, windowId As String, build As Func(Of String, DialogSpec))
            If String.IsNullOrWhiteSpace(id) Then Throw New ArgumentException("Dialog id is required.", NameOf(id))
            Me.Id = id
            Me.WindowId = windowId
            Me.Build = build
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property WindowId As String
        Public ReadOnly Property Build As Func(Of String, DialogSpec)
        Public Property States As String()

        ''' <summary>Builds a fresh, scripted dialog for a state reached by answering it. Return Nothing for
        ''' other states. All callbacks in this fixture must be local and must not call real services.</summary>
        Public Property BuildAfterAnswer As Func(Of String, DialogSpec)
    End Class

    Public NotInheritable Class KitCatalog
        Public Sub New(programId As String, windows As WindowSpec(), dialogs As DialogScene())
            Me.ProgramId = If(programId, "")
            Me.Windows = If(windows, Array.Empty(Of WindowSpec)())
            Me.Dialogs = If(dialogs, Array.Empty(Of DialogScene)())
        End Sub

        Public ReadOnly Property ProgramId As String
        Public ReadOnly Property Windows As WindowSpec()
        Public ReadOnly Property Dialogs As DialogScene()

        ''' <summary>The window with that id, or Nothing. Ordinal comparison.</summary>
        Public Function Find(windowId As String) As WindowSpec
            If String.IsNullOrEmpty(windowId) Then Return Nothing
            For Each w As WindowSpec In Windows
                If w IsNot Nothing AndAlso String.Equals(w.Id, windowId, StringComparison.Ordinal) Then
                    Return w
                End If
            Next
            Return Nothing
        End Function
    End Class

End Namespace
