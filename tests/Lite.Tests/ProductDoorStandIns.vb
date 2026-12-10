#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On

' Two product types that linked sources name but this assembly does not link, because each pulls the viewer's
' windows and downloads with it. Linking either one replaces its stand-in here.

''' <summary>Stands for src\OptionalRuntimeManager.vb under VideoThumbnailGrabber (FMSWIN-0637): no video runtime,
''' so the grabber's interop half answers "no frame", as the link comment in the project file says it is not tested.</summary>
Friend NotInheritable Class OptionalRuntimeManager

    Private Sub New()
    End Sub

    Friend Shared Function HasVlcRuntime() As Boolean
        Return False
    End Function

    Friend Shared Function GetVlcRuntimeDir() As String
        Return String.Empty
    End Function

End Class

''' <summary>Stands for the viewer's controller half (src\ExternalControlViewerHost.vb, FMSWIN-0625) under
''' ExchangeViewerEntries: the entry's own session hooks, unwrapped.</summary>
Friend NotInheritable Class ExternalControlViewerController

    Private Sub New()
    End Sub

    Friend Shared Function Wire(entry As ExchangeEntry, inner As IExchangeSessionHooks) As IExchangeSessionHooks
        Return inner
    End Function

End Class
#End If
