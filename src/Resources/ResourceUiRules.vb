#If Not NETFRAMEWORK Then
Option Strict On

''' <summary>
''' The pure decisions behind the resource UI's shared pieces (ticket 118): the toolbar
''' button's visibility is a function of the registry count and the archive state, nothing
''' else - so "no resources, no button" is one tested rule rather than a condition repeated
''' at every trigger. The triggers themselves (registry writes, archive enter/leave, the
''' settings window closing) live in the forms; they only ever call here.
''' </summary>
Friend Module ResourceUiRules

    ''' <summary>The «Ресурс» toolbar button exists only while at least one resource is registered
    ''' and no archive is open. Hidden, never a disabled stub.</summary>
    Friend Function ResourceButtonShouldShow(registeredCount As Integer, archiveMode As Boolean) As Boolean
        Return registeredCount > 0 AndAlso Not archiveMode
    End Function

    ''' <summary>Forwards ordinary failed opens to the Settings page that started them. Cancellation
    ''' and a server-key refusal already answered by its dedicated confirmation are not notices.</summary>
    Friend Sub NotifySettingsOpenFailure(notify As Action(Of String), message As String, failure As ResourceFailure,
                                         Optional keyMismatchConfirmationShown As Boolean = False)
        If notify Is Nothing OrElse failure Is Nothing OrElse String.IsNullOrWhiteSpace(message) Then Return
        If failure.Kind = ResourceFailureKind.Cancelled OrElse keyMismatchConfirmationShown Then Return
        notify.Invoke(message)
    End Sub

    ''' <summary>Decides whether the Settings window should close automatically after opening a saved resource.</summary>
    Friend Function ShouldCloseSettingsAfterOpen(opened As Boolean, sessionCancelled As Boolean) As Boolean
        Return opened AndAlso Not sessionCancelled
    End Function

    ''' <summary>Invokes the Settings auto-close callback only when opening succeeded and the Settings session is still active.</summary>
    Friend Sub NotifySettingsOpened(onOpened As Action, Optional opened As Boolean = True,
                                    Optional sessionCancelled As Boolean = False)
        If onOpened Is Nothing OrElse Not ShouldCloseSettingsAfterOpen(opened, sessionCancelled) Then Return
        onOpened.Invoke()
    End Sub

End Module
#End If
