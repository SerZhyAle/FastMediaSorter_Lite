Imports System.Threading.Tasks

Namespace Model

    Public Enum CommandRank
        Normal = 0
        Primary = 1
        Destructive = 2
    End Enum

    <Flags>
    Public Enum CommandPlace
        Bar = 1
        More = 2
        RowMenu = 4
    End Enum

    Public NotInheritable Class KitCommand

        Public Sub New(id As String, caption As String, run As Func(Of CommandContext, Task))
            If id Is Nothing Then Throw New ArgumentNullException(NameOf(id))
            If caption Is Nothing Then Throw New ArgumentNullException(NameOf(caption))
            Me.Id = id
            Me.Caption = caption
            Me.Run = run
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As String
        Public ReadOnly Property Run As Func(Of CommandContext, Task)
        Public Property Glyph As String
        Public Property Rank As CommandRank = CommandRank.Normal
        Public Property Place As CommandPlace = CommandPlace.Bar
        Public Property Shortcut As String
        Public Property NeedsSelection As Boolean
        Public Property SingleSelection As Boolean
        Public Property Elevated As Boolean
        Public Property Part As String
        Public Property Availability As Func(Of Availability)
        Public Property CanRun As Func(Of CommandContext, Boolean)
        Public Property DisabledReason As Func(Of CommandContext, String)
        Public Property LiveCaption As Func(Of String)
        Public Property Confirm As Func(Of CommandContext, QuestionDialog)
        Public Property HelpAnchor As String
    End Class

    ''' <summary>What a running command may use. No control, no window type.</summary>
    Public NotInheritable Class CommandContext

        Public Sub New(selectedKeys As IReadOnlyList(Of String), selectedRows As IReadOnlyList(Of Object),
                       session As IPageSession)
            Me.SelectedKeys = If(selectedKeys, Array.Empty(Of String)())
            Me.SelectedRows = If(selectedRows, Array.Empty(Of Object)())
            Me.Session = session
        End Sub

        Public ReadOnly Property SelectedKeys As IReadOnlyList(Of String)
        Public ReadOnly Property SelectedRows As IReadOnlyList(Of Object)
        Public ReadOnly Property Session As IPageSession
    End Class

End Namespace
