Namespace Model

    ''' <summary>A "Press a key" tester row for a Keys page: the person focuses the well and presses a chord, and the row
    ''' says what the chord does in the host's key map. Nothing is stored and nothing is bound: the row reads no value,
    ''' writes none, takes no part in a page reset or in a settings file.</summary>
    Public NotInheritable Class KeyTesterSetting
        Inherits SettingBase

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        ''' <summary>The chord as the host shows it ("Ctrl+K"); Nothing = the kit's own spelling. A host that spells its
        ''' keys in the same way as its <see cref="ShortcutSetting"/> rows passes the same function here.</summary>
        Public Property Format As Func(Of KeyChord, String)

        ''' <summary>The host's key map: what the chord does, as a sentence part ("Next file"); Nothing or "" = the key
        ''' has no action. A lookup that throws counts as "no action" and the row stays usable.</summary>
        Public Property Lookup As Func(Of KeyChord, String)

        Friend Overrides Function CreateRowModel(scope As Rows.RowScope) As Rows.RowModel
            Return New Rows.KeyTesterRowModel(Me, scope)
        End Function
    End Class

End Namespace
