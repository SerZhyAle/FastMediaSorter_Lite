Imports System.Threading.Tasks

Namespace Model

    Public NotInheritable Class SecretSetting              ' no Read: a secret is never loaded into a visual
        Inherits SettingBase

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property HasValue As Func(Of Boolean)
        Public Property Write As Action(Of String)
        Public Property Clear As Action
        ''' <summary>Caption of the clear button, naming what it removes; Nothing or "" = the host word.</summary>
        Public Property ClearCaption As String
        Public Property Validate As Func(Of String, String)
    End Class

    Public NotInheritable Class ShortcutSetting
        Inherits ValueSetting(Of String)                   ' the combo text

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property Format As Func(Of KeyChord, String)   ' Nothing or "" from Format = the chord cannot be bound
        Public Property Check As Func(Of String, String)      ' a conflict warning for a pending combo, or Nothing
        Public Property Display As Func(Of String, String)    ' the combo as a person reads it; Nothing = shown as stored
        Public Property Clear As Action
        Public Property Reset As Action
        Public Property IsDefault As Func(Of Boolean)         ' True = already at its factory binding; hides per-row Reset
        ''' <summary>True when a capture starts, False when it ends; a host with a global keyboard hook suspends its hotkeys in between.</summary>
        Public Property CaptureChanged As Action(Of Boolean)

        Friend Overrides Function ResetText(value As String, words As Host.IKitResetStrings) As String
            If Display IsNot Nothing AndAlso Not String.IsNullOrEmpty(value) Then
                Dim text As String = Display.Invoke(value)
                If Not String.IsNullOrEmpty(text) Then Return text
            End If
            Return MyBase.ResetText(value, words)
        End Function
    End Class

    Public NotInheritable Class ValuePicker(Of T)
        Public Sub New(id As String, caption As String, pick As Func(Of IPageSession, T, Task(Of T)))
            Me.Id = id
            Me.Caption = caption
            Me.Pick = pick
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property Caption As String
        Public ReadOnly Property Pick As Func(Of IPageSession, T, Task(Of T))   ' Nothing returned = no change
        Public Property Glyph As String
        Public Property VisibleWhen As Func(Of Boolean)
        Public Property DisabledReason As Func(Of String)  ' Nothing or "" = enabled
    End Class

    Public MustInherit Class PickSettingBase
        Inherits SettingBase

        Protected Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property LtrValue As Boolean = True
        Public Property Placeholder As String
    End Class

    Public NotInheritable Class PickSetting(Of T As Class)
        Inherits PickSettingBase

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property Read As Func(Of T)
        Public Property Write As Action(Of T)
        Public Property Validate As Func(Of T, String)
        Public Property Display As Func(Of T, String)      ' never a secret, never an address that carries one
        Public Property Parse As Func(Of String, T)        ' Nothing = the text cannot be typed, only picked
        Public Property Pickers As ValuePicker(Of T)()

        Friend Overrides Function CreateRowModel(scope As Rows.RowScope) As Rows.RowModel
            Return New Rows.PickRowModel(Of T)(Me, scope)
        End Function
    End Class

End Namespace
