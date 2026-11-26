Namespace Spike

    ''' <summary>Captures one combination inside the list cell. While open it swallows every chord; Esc always
    ''' cancels and cannot be bound; a lone modifier is not a chord.</summary>
    Public NotInheritable Class SpikeShortcutEditor
        Inherits SpikeCellEditor

        Public Property Format As Func(Of Global.Fms.UiKit.Model.KeyChord, String)
        ''' <summary>Nothing = accepted; a text = the refusal or conflict line shown under the cell.</summary>
        Public Property Check As Func(Of Object, Global.Fms.UiKit.Model.KeyChord, String)
        Public Property Commit As Action(Of Object, Global.Fms.UiKit.Model.KeyChord)
    End Class

    Public NotInheritable Class SpikeChoiceEditor
        Inherits SpikeCellEditor

        Public Property Choices As Func(Of Object, IReadOnlyList(Of KeyValuePair(Of String, String)))
        Public Property Current As Func(Of Object, String)
        Public Property Commit As Action(Of Object, String)
    End Class

End Namespace
