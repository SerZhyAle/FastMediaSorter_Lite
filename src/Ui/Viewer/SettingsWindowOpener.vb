#If Not NETFRAMEWORK Then
Option Strict On
Imports System.Windows.Forms

''' <summary>The one opener of the window `settings` (structure 1.4, KIT 8.2). A Module, so that Main_Form and the
''' command line (specification 30) call OpenSettings unqualified.</summary>
Friend Module SettingsWindowOpener

    ''' <summary>nodeId Nothing = the remembered page, else WindowSpec.FirstPage. rowId may be a row or a group id;
    ''' a retired id goes through SettingsWindow.Aliases (KIT 3.1). A second call activates the open window.</summary>
    Friend Sub OpenSettings(nodeId As String, Optional rowId As String = Nothing)
        Dim viewer As Main_Form = Main_Form                  ' the VB default instance, as ViewerPageContext.Current
        If viewer.InvokeRequired Then
            viewer.BeginInvoke(New MethodInvoker(Sub() OpenSettings(nodeId, rowId)))
            Return
        End If
        KitWindows.Open(viewer, ViewerUiCatalog.Settings(SettingsContext()), nodeId, rowId)
    End Sub

    ''' <summary>The Settings window's own context: the same preferences and host as ViewerPageContext.Current, but
    ''' its own Applied. The shared Current.Applied is set and reset by the 01-F hotkeys opener (spec 01, the
    ''' SpikeViewerEntry.TryOpen lines), so a hotkeys window opened while Settings is open would otherwise leave
    ''' Settings' later changes unapplied (section 6 R-23).</summary>
    Private _settingsContext As ViewerPageContext                          ' a Module: no "Shared" (BC30433)
    Friend Function SettingsContext() As ViewerPageContext                 ' Friend: the opener fact reads it
        If _settingsContext Is Nothing Then
            Dim common As ViewerPageContext = ViewerPageContext.Current   ' not "shared": a VB keyword in any case
            Dim ctx As New ViewerPageContext() With {.Preferences = common.Preferences, .Host = common.Host}
            ctx.Applied = Sub() ctx.Host.ApplyPreferences()
            _settingsContext = ctx
        End If
        Return _settingsContext
    End Function

    ''' <summary>True while the kit window is open; read by SaveSettingsNow for the stored TableOpened.</summary>
    Friend ReadOnly Property IsOpen As Boolean
        Get
            Return KitWindows.Find(SettingsWindow.Id) IsNot Nothing
        End Get
    End Property
End Module
#End If
