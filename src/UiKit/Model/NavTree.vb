Namespace Model

    Public NotInheritable Class NavTree
        Public Property Sections As NavSection()

        ''' <summary>The tree of a SinglePage or Canvas window: one unnamed section with the one page.</summary>
        Public Shared Function [Single](page As PageNode) As NavTree
            Dim entries As NavEntry() = If(page IsNot Nothing, New NavEntry() {page}, Array.Empty(Of NavEntry)())
            Return New NavTree With {
                .Sections = New NavSection() {
                    New NavSection("", "") With {.Entries = entries}
                }
            }
        End Function
    End Class

    ''' <summary>A heading of the tree. When Collapsible is True (default), clicking or Enter/Space toggles its entries;
    ''' when False, it is static and non-focusable. A heading whose entries are all absent is not drawn.</summary>
    Public NotInheritable Class NavSection
        Public Sub New(id As String, caption As String)
            Me.Id = id
            Me.Caption = caption
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As String        ' "" = no heading drawn
        Public Property Entries As NavEntry()
        Public Property Collapsible As Boolean = True
        Public Property InitiallyOpen As Boolean = True
    End Class

    ''' <summary>What every tree row has.</summary>
    Public MustInherit Class NavEntry
        Protected Sub New(id As String, caption As String, glyph As String)
            Me.Id = id
            Me.Caption = caption
            Me.Glyph = glyph
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As String
        ''' <summary>Glyph catalog name ("app.schedule"). Mandatory: design rule 16. Drawn in the text ink in the
        ''' tree and in the identity ink in the page header.</summary>
        Public ReadOnly Property Glyph As String
        ''' <summary>Name of the navigation identity ink for the header icon; Nothing = the accent ink.</summary>
        Public Property IdentityInk As String
        ''' <summary>Part id; the entry exists only where the part is installed. Nothing = always.</summary>
        Public Property Part As String
        ''' <summary>Finer state than installed / not installed. Absent removes the row; the other states keep it.</summary>
        Public Property Availability As Func(Of Availability)
        Public Property Keywords As String()
        Public Property Badge As Func(Of String)
        Public Property BadgeTone As Func(Of Tone)
    End Class

    ''' <summary>A tree row that opens a page. Adding a page is adding one of these.</summary>
    Public NotInheritable Class PageNode
        Inherits NavEntry

        Public Sub New(id As String, caption As String, glyph As String)
            MyBase.New(id, caption, glyph)
        End Sub

        Public Property Purpose As String                 ' one sentence in the header row; mandatory (G49)
        Public Property HelpId As String                  ' Nothing = Id
        Public Property Children As PageNode()            ' one level only; children are always visible
        Public Property Content As Func(Of PageContent)   ' called on the first visit, then cached by the shell
    End Class

    ''' <summary>A tree row that opens another window at once. It has no page and is never the selected row.</summary>
    Public NotInheritable Class JumpNode
        Inherits NavEntry

        Public Sub New(id As String, caption As String, glyph As String, open As Action(Of IPageSession))
            MyBase.New(id, caption, glyph)
            Me.Open = open
        End Sub

        Public ReadOnly Property Open As Action(Of IPageSession)
        Public Property TargetWindow As String
    End Class

End Namespace
