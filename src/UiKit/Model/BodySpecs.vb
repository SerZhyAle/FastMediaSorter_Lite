Imports System.Threading
Imports System.Threading.Tasks

Namespace Model

    Public NotInheritable Class TreeNodeSpec
        Public Sub New(id As String, caption As String, glyph As String)
            If id Is Nothing Then Throw New ArgumentNullException(NameOf(id))
            Me.Id = id
            Me.Caption = caption
            Me.Glyph = glyph
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As String
        Public ReadOnly Property Glyph As String
        Public Property HasChildren As Boolean
        Public Property State As Func(Of Availability)
        Public Property Tone As Func(Of Tone)
        Public Property IsHeading As Boolean
    End Class

    Public NotInheritable Class TreeSpec
        Public Sub New(id As String, roots As Func(Of TreeNodeSpec()),
                       children As Func(Of String, CancellationToken, Task(Of TreeNodeSpec())))
            If id Is Nothing Then Throw New ArgumentNullException(NameOf(id))
            Me.Id = id
            Me.Roots = roots
            Me.Children = children
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Roots As Func(Of TreeNodeSpec())
        Public ReadOnly Property Children As Func(Of String, CancellationToken, Task(Of TreeNodeSpec()))
        Public Property Commands As Func(Of String, KitCommand())
        Public Property Subscribe As Func(Of Action, IDisposable)
    End Class

    Public NotInheritable Class PathBarSpec
        Public Sub New(crumbs As Func(Of PathCrumb()), go As Func(Of String, Task(Of String)))
            Me.Crumbs = crumbs
            Me.Go = go
        End Sub

        Public ReadOnly Property Crumbs As Func(Of PathCrumb())
        Public ReadOnly Property Go As Func(Of String, Task(Of String))
        Public Property Siblings As Func(Of String, CancellationToken, Task(Of PathCrumb()))
        Public Property EditText As Func(Of String)
    End Class

    Public NotInheritable Class PathCrumb
        Public Sub New(path As String, caption As String)
            Me.Path = path
            Me.Caption = caption
        End Sub

        Public ReadOnly Property Path As String
        Public ReadOnly Property Caption As String
        Public Property Glyph As String
    End Class

    Public NotInheritable Class KitChip
        Public Sub New(id As String, key As String, caption As String)
            If id Is Nothing Then Throw New ArgumentNullException(NameOf(id))
            Me.Id = id
            Me.Key = key
            Me.Caption = caption
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Key As String
        Public ReadOnly Property Caption As String
        Public Property Tone As Tone
        Public Property Command As KitCommand
        Public Property ToolTip As String
    End Class

End Namespace
