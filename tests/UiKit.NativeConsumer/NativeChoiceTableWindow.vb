Option Strict On

Imports System.Windows
Imports System.Windows.Controls
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Model

Namespace NativeConsumer

    ''' <summary>A minimal native WPF host that consumes the packaged choice table API.</summary>
    Public NotInheritable Class NativeChoiceTableWindow
        Inherits Window

        Public Sub New(groups As SettingGroup(), Optional session As IPageSession = Nothing)
            RowsControl = New KitRows(groups, session)
            ScrollHost = New ScrollViewer With {
                .VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                .Content = RowsControl
            }
            Content = ScrollHost
        End Sub

        Public ReadOnly Property RowsControl As KitRows

        Public ReadOnly Property ScrollHost As ScrollViewer

        Public Sub RefreshInPlace()
            RowsControl.RefreshInPlace()
        End Sub

    End Class

End Namespace
