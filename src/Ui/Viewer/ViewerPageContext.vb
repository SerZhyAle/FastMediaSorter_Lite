#If Not NETFRAMEWORK Then
Option Strict On

Friend NotInheritable Class ViewerPageContext

    Private Shared _current As ViewerPageContext

    Friend Sub New()
        Applied = Sub() Return
    End Sub

    Friend Property Preferences As Func(Of ModernViewerPreferences)
    Friend Property Applied As Action
    ''' <summary>FMSWIN-0393 20-B1: how a Settings page reaches the viewer without naming a form; a test sets a fake.</summary>
    Friend Property Host As ISettingsViewerHost
    ''' <summary>FMSWIN-0393 23-G: how the file panel reaches the viewer without naming a form; a test sets a fake.</summary>
    Friend Property Files As IViewerFileHost
    ''' <summary>FMSWIN-0393 23-H: controller of one opening of window files.</summary>
    Friend Property Panel As FilePanelController

    Friend Shared Function ForFiles(host As IViewerFileHost) As ViewerPageContext
        If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))
        Dim baseCtx As ViewerPageContext = Current
        Dim copy As New ViewerPageContext With {
            .Preferences = Function() host.Preferences(),
            .Host = baseCtx.Host,
            .Applied = baseCtx.Applied,
            .Files = host
        }
        copy.Panel = New FilePanelController(copy)
        Return copy
    End Function

    Friend Shared ReadOnly Property Current As ViewerPageContext
        Get
            If _current Is Nothing Then
                _current = New ViewerPageContext With {
                    .Preferences = AddressOf MainFormSettingsHost.CurrentPreferences,
                    .Host = New MainFormSettingsHost(),
                    .Applied = Sub() Return
                }
            End If
            Return _current
        End Get
    End Property

End Class
#End If
