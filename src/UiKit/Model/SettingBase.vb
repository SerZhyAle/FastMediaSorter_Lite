Imports System.Globalization

Namespace Model

    Public Enum ApplyMode
        AtOnce = 0   ' Write runs on every committed edit (G22: reversible options)
        Draft = 1    ' the value waits in the row until its draft set is applied
    End Enum

    ''' <summary>What every row has. Adding an option is adding one object of a derived type.</summary>
    Public MustInherit Class SettingBase
        Protected Sub New(id As String, caption As String)
            Me.Id = id
            Me.Caption = caption
        End Sub

        Public ReadOnly Property Id As String             ' today's row id (KIT_API 2.7); also the automation id and the default help anchor
        Public ReadOnly Property Caption As String
        Public Property Description As String             ' always visible, full text, under the row (G26)
        Public Property Keywords As String()              ' extra search words, already localized
        Public Property Glyph As String
        Public Property HelpAnchor As String              ' Nothing = Id
        Public Property Key As String                     ' the stored value name
        Public Property Part As String
        Public Property Availability As Func(Of Availability)
        Public Property VisibleWhen As Func(Of Boolean)
        Public Property EnabledWhen As Func(Of Boolean)
        Public Property DisabledReason As Func(Of String) ' shown in place of the description while disabled
        Public Property Apply As ApplyMode = ApplyMode.AtOnce
        Public Property DraftSet As String                ' id of a DraftSet of the page when Apply = Draft
        Public Property Command As KitCommand             ' at most ONE command on the editor line

        Friend Overridable Function DefaultText() As String
            Return ""
        End Function

        Friend Overridable Function CreateRowModel(scope As Rows.RowScope) As Rows.RowModel
            Return Nothing
        End Function
    End Class

    Public MustInherit Class ValueSetting(Of T)
        Inherits SettingBase

        Protected Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property Read As Func(Of T)                ' the storage binding: read ..
        Public Property Write As Action(Of T)             ' .. and write
        Public Property Validate As Func(Of T, String)    ' Nothing or "" = valid; otherwise the message shown at the row
        Public Property DefaultValue As Func(Of T)        ' for the inventory and a reset; Nothing = not stated

        Friend Overrides Function DefaultText() As String
            If DefaultValue Is Nothing Then Return ""
            Dim v As T = DefaultValue.Invoke()
            If v Is Nothing Then Return ""
            Return Convert.ToString(v, CultureInfo.InvariantCulture)
        End Function
    End Class

End Namespace
