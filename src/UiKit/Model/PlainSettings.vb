Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows

Namespace Model

    Public NotInheritable Class InfoSetting
        Inherits SettingBase

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property Value As Func(Of String)
        Public Property Compute As Func(Of CancellationToken, Task(Of String))
        Public Property Tone As Func(Of Tone)
        Public Property IsData As Boolean                  ' allows a data ellipsis with a tooltip
        Public Property LtrValue As Boolean                ' whole-value left-to-right flow (e.g. English licence text)
        ''' <summary>Draws the info value in a monospace font (K-D12).</summary>
        Public Property Monospace As Boolean
    End Class

    Public NotInheritable Class StateSetting
        Inherits SettingBase

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property State As Func(Of Availability)
        Public Property Text As Func(Of String)
        Public Property Tone As Func(Of Tone)
        Public Property Busy As Func(Of Boolean)
        Public Property TargetPage As String
        Public Property TargetRow As String                ' a row id or a group id of TargetPage
        Public Property TargetWindow As String             ' a window id of the catalog; excludes TargetPage
        ''' <summary>The row link for a target the program opens by itself (a window outside the catalog). When set it
        ''' wins over TargetPage and TargetWindow.</summary>
        Public Property FollowAction As Action(Of IPageSession)
    End Class

    Public NotInheritable Class StepSetting
        Inherits SettingBase

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property Done As Func(Of Boolean)
        Public Property [Optional] As Boolean
    End Class

    Public NotInheritable Class ActionSetting
        Inherits SettingBase

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property Commands As KitCommand()
        Public Property MenuCaption As String
        ''' <summary>Keep the caption for search and accessibility while omitting it from the drawn row.</summary>
        Public Property SearchOnlyCaption As Boolean
    End Class

    Public NotInheritable Class LinkSetting
        Inherits SettingBase

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property TargetPage As String
        Public Property TargetRow As String
    End Class

    Public NotInheritable Class ListSetting
        Inherits SettingBase

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property List As ListSpec
        Public Property MaxRows As Integer = 8
        ''' <summary>Keep the caption for search and accessibility while omitting it from the drawn row.</summary>
        Public Property SearchOnlyCaption As Boolean
    End Class

    ''' <summary>Read-only level meter (UI-32): a progress bar paired with its current value in words.</summary>
    Public NotInheritable Class LevelMeterSetting
        Inherits SettingBase

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property Level As Func(Of Double)
        Public Property ValueText As Func(Of Double, String)
        Public Property RefreshEvery As TimeSpan = TimeSpan.FromMilliseconds(100)
    End Class

    Public Enum CustomRowArrangement
        Wide = 0
        Inline = 1
    End Enum

    Public NotInheritable Class CustomSetting
        Inherits SettingBase

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property Create As Func(Of FrameworkElement)
        ''' <summary>Wide puts the editor below the caption. Inline uses the ordinary caption and editor columns.</summary>
        Public Property Arrangement As CustomRowArrangement = CustomRowArrangement.Wide
    End Class

    Public Interface IValueSlot(Of T)
        ReadOnly Property Value As T                       ' the pending value in a draft, else Read()
        Sub Commit(value As T)                             ' validate, then Write or the draft
        ReadOnly Property IsEnabled As Boolean
        Event Changed As EventHandler                      ' the value or IsEnabled changed from outside the editor
        ReadOnly Property Session As IPageSession
    End Interface

    Public NotInheritable Class CustomValueSetting(Of T)
        Inherits ValueSetting(Of T)

        Public Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property Create As Func(Of IValueSlot(Of T), FrameworkElement)
        ''' <summary>Wide puts the editor below the caption. Inline uses the ordinary caption and editor columns.</summary>
        Public Property Arrangement As CustomRowArrangement = CustomRowArrangement.Wide
        Public Property Scenes As ProbeSceneSpec()

        ''' <summary>A custom editor holds what the kit cannot name: it never takes part in a settings file.</summary>
        Friend Overrides Function TransferAdapter() As TransferAdapter
            Return Nothing
        End Function

        Friend Overrides Function CreateRowModel(scope As Rows.RowScope) As Rows.RowModel
            Return New Rows.CustomValueRowModel(Of T)(Me, scope)
        End Function
    End Class

End Namespace
