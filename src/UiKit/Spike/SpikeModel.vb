Imports System.Windows.Media

Namespace Spike

    Public Enum SpikeListBase
        DataGrid = 0
        ListView = 1
        ColumnsPanel = 2
    End Enum

    ''' <summary>Switches of the measurement, read once from the process variable FMS_UI_SPIKE: tokens
    ''' separated by comma - "list=datagrid|listview|panel", "render=software", "text=ideal", "warmup", "h7".</summary>
    Public NotInheritable Class SpikeOptions
        Public Shared Property ListBase As SpikeListBase
        Public Shared Property SoftwareRendering As Boolean
        Public Shared Property IdealText As Boolean
        Public Shared Property WarmUp As Boolean
        Public Shared Property H7 As Boolean

        Public Shared Sub Parse(value As String)
            ListBase = SpikeListBase.DataGrid
            SoftwareRendering = False
            IdealText = False
            WarmUp = False
            H7 = False
            If String.IsNullOrWhiteSpace(value) Then Return

            Dim tokens As String() = value.Split(New Char() {","c, ";"c, " "c}, StringSplitOptions.RemoveEmptyEntries)
            For Each raw As String In tokens
                Dim token As String = raw.Trim().ToLowerInvariant()
                Select Case token
                    Case "list=datagrid" : ListBase = SpikeListBase.DataGrid
                    Case "list=listview" : ListBase = SpikeListBase.ListView
                    Case "list=panel" : ListBase = SpikeListBase.ColumnsPanel
                    Case "render=software" : SoftwareRendering = True
                    Case "text=ideal" : IdealText = True
                    Case "warmup" : WarmUp = True
                    Case "h7" : H7 = True
                End Select
            Next
        End Sub
    End Class

    Public Enum SpikeRowKind
        Bool = 0
        State = 1
        Choice = 2
        Number = 3
        [Decimal] = 4
        Action = 5
    End Enum

    Public NotInheritable Class SpikeRow
        Public Sub New(id As String, kind As SpikeRowKind, caption As Func(Of String))
            Me.Id = id
            Me.Kind = kind
            Me.Caption = caption
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Kind As SpikeRowKind
        Public ReadOnly Property Caption As Func(Of String)
        Public Property Hint As Func(Of String)
        Public Property GetValue As Func(Of Object)
        Public Property SetValue As Action(Of Object)
        Public Property Choices As Func(Of IReadOnlyList(Of KeyValuePair(Of String, String)))
        Public Property Minimum As Double
        Public Property Maximum As Double
        Public Property [Step] As Double = 1.0
        Public Property Run As Action(Of System.Windows.Window)
    End Class

    Public NotInheritable Class SpikeGroup
        Public Sub New(id As String, caption As Func(Of String))
            Me.Id = id
            Me.Caption = caption
            Me.Rows = New List(Of SpikeRow)()
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As Func(Of String)
        Public ReadOnly Property Rows As List(Of SpikeRow)
        Public Property Collapsible As Boolean = True
        Public Property StartsOpen As Boolean = True
    End Class

    Public MustInherit Class SpikeCellEditor
    End Class

    Public NotInheritable Class SpikeColumn
        Public Sub New(id As String, caption As Func(Of String), text As Func(Of Object, String))
            Me.Id = id
            Me.Caption = caption
            Me.Text = text
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As Func(Of String)
        Public ReadOnly Property Text As Func(Of Object, String)
        Public Property MinWidth As Double = 80.0
        Public Property Weight As Double = 1.0
        Public Property Priority As Integer
        Public Property Required As Boolean
        Public Property WrapLines As Integer = 1
        Public Property MiddleTrim As Boolean
        Public Property LtrValue As Boolean
        Public Property AlignEnd As Boolean
        Public Property InfoTone As Func(Of Object, Boolean)
        Public Property Editor As SpikeCellEditor
    End Class

    Public NotInheritable Class SpikeRunContext
        Public Sub New(window As System.Windows.Window, rows As IReadOnlyList(Of Object))
            Me.Window = window
            Me.Rows = If(rows, Array.Empty(Of Object)())
        End Sub

        Public ReadOnly Property Window As System.Windows.Window
        Public ReadOnly Property Rows As IReadOnlyList(Of Object)
    End Class

    Public NotInheritable Class SpikeQuestion
        Public Sub New(id As String, text As Func(Of SpikeRunContext, String), accept As Func(Of String))
            Me.Id = id
            Me.Text = text
            Me.Accept = accept
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Text As Func(Of SpikeRunContext, String)
        Public ReadOnly Property Accept As Func(Of String)
        Public Property Destructive As Boolean
    End Class

    Public Enum SpikeSelection
        None = 0
        One = 1
        OneOrMore = 2
    End Enum

    Public NotInheritable Class SpikeCommand
        Public Sub New(id As String, caption As Func(Of String), run As Action(Of SpikeRunContext))
            Me.Id = id
            Me.Caption = caption
            Me.Run = run
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As Func(Of String)
        Public ReadOnly Property Run As Action(Of SpikeRunContext)
        Public Property GlyphId As String
        Public Property Chord As Global.Fms.UiKit.Model.KeyChord
        Public Property Primary As Boolean
        Public Property Destructive As Boolean
        Public Property UnderMore As Boolean
        Public Property Selection As SpikeSelection
        Public Property Confirm As SpikeQuestion
    End Class

    Public NotInheritable Class SpikeListModel
        Public Sub New(id As String, key As Func(Of Object, String), load As Func(Of IEnumerable(Of Object)))
            Me.Id = id
            Me.Key = key
            Me.Load = load
            Me.Columns = New List(Of SpikeColumn)()
            Me.Commands = New List(Of SpikeCommand)()
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Key As Func(Of Object, String)
        Public ReadOnly Property Load As Func(Of IEnumerable(Of Object))
        Public ReadOnly Property Columns As List(Of SpikeColumn)
        Public ReadOnly Property Commands As List(Of SpikeCommand)
        Public Property DefaultCommandId As String
        Public Property MultiSelect As Boolean
        Public Property CheckCaption As Func(Of String)
        Public Property CheckGet As Func(Of Object, Boolean)
        Public Property CheckSet As Action(Of Object, Boolean)
        Public Property RowInfo As Func(Of Object, Boolean)
        Public Property GroupKey As Func(Of Object, String)
        Public Property GroupCaption As Func(Of String, String)
        Public Property Filter As Boolean
        Public Property Details As Func(Of Object, String)
        Public Property EmptyTitle As Func(Of String)
        Public Property EmptyHint As Func(Of String)
        Public Property MaxRowLines As Integer = 1

        Public Sub Refresh()
            RaiseEvent RefreshRequested(Me, EventArgs.Empty)
        End Sub

        Public Event RefreshRequested As EventHandler
    End Class

    Public NotInheritable Class SpikeView
        Public Sub New(id As String, caption As Func(Of String))
            Me.Id = id
            Me.Caption = caption
            Me.Groups = New List(Of SpikeGroup)()
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As Func(Of String)
        Public ReadOnly Property Groups As List(Of SpikeGroup)
        Public Property List As SpikeListModel
    End Class

    Public NotInheritable Class SpikePage
        Public Sub New(id As String, caption As Func(Of String))
            Me.Id = id
            Me.Caption = caption
            Me.Groups = New List(Of SpikeGroup)()
            Me.Views = New List(Of SpikeView)()
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As Func(Of String)
        Public Property GlyphId As String
        Public Property Purpose As Func(Of String)
        Public ReadOnly Property Groups As List(Of SpikeGroup)
        Public Property List As SpikeListModel
        Public ReadOnly Property Views As List(Of SpikeView)
        Public Property Closed As Action
    End Class

    Public NotInheritable Class SpikeNode
        Public Sub New(id As String, caption As Func(Of String), glyphId As String,
                       ink As Func(Of Boolean, Color), build As Func(Of SpikePage))
            Me.Id = id
            Me.Caption = caption
            Me.GlyphId = glyphId
            Me.Ink = ink
            Me.Build = build
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As Func(Of String)
        Public ReadOnly Property GlyphId As String
        Public ReadOnly Property Ink As Func(Of Boolean, Color)
        Public ReadOnly Property Build As Func(Of SpikePage)
    End Class

End Namespace
