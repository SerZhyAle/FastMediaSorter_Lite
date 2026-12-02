Namespace Model

    ''' <summary>What the user is leaving while a page still holds a draft that is not applied.</summary>
    Public Enum DraftLeaveKind
        PageChange = 0
        Close = 1
    End Enum

    ''' <summary>One page named by a <see cref="DraftLeave"/>.</summary>
    Public NotInheritable Class DraftPage

        Friend Sub New(id As String, caption As String)
            Me.Id = id
            Me.Caption = caption
        End Sub

        Public ReadOnly Property Id As String

        ''' <summary>The page caption as plain text.</summary>
        Public ReadOnly Property Caption As String

    End Class

    ''' <summary>The argument of <see cref="WindowSpec.DraftQuestion"/>.</summary>
    Public NotInheritable Class DraftLeave

        Friend Sub New(kind As DraftLeaveKind, pages As IReadOnlyList(Of DraftPage), left As DraftPage)
            If pages Is Nothing Then Throw New ArgumentNullException(NameOf(pages))
            Me.Kind = kind
            Me.Pages = pages
            Me.Left = left

            Dim captions(pages.Count - 1) As String
            For i As Integer = 0 To pages.Count - 1
                captions(i) = pages(i).Caption
            Next
            PageCaptions = captions
        End Sub

        Public ReadOnly Property Kind As DraftLeaveKind

        ''' <summary>The pages whose drafts the answers act on: on a page change the page being left, on a close
        ''' every page with a pending draft, in rail order.</summary>
        Public ReadOnly Property Pages As IReadOnlyList(Of DraftPage)

        ''' <summary>The open page.</summary>
        Public ReadOnly Property Left As DraftPage

        ''' <summary>The captions of <see cref="Pages"/>, in the same order.</summary>
        Public ReadOnly Property PageCaptions As IReadOnlyList(Of String)

    End Class

End Namespace
