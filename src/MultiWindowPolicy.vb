Option Strict On

Imports Microsoft.VisualBasic

''' <summary>
''' Decides the process-wide multi-window policy before any form exists. The value is
''' deliberately read once: changing the checkbox affects only processes started after
''' the change, while the mutex decides whether this process is primary or secondary.
''' </summary>
Friend Module MultiWindowPolicy

    Private allowNewWindowsValue As Boolean
    Private allowNewWindowsRead As Boolean
    Private secondaryInstanceValue As Boolean
    Private instanceRoleMarked As Boolean

    Friend Function AllowNewWindows() As Boolean
#If NETFRAMEWORK Then
        Return False
#Else
        If Not allowNewWindowsRead Then
            allowNewWindowsValue = Interaction.GetSetting(App_name, Second_App_Name, "AllowNewWindows", "0") = "1"
            allowNewWindowsRead = True
        End If
        Return allowNewWindowsValue
#End If
    End Function

    Friend Sub MarkInstanceRole(createdNew As Boolean)
#If Not NETFRAMEWORK Then
        secondaryInstanceValue = Not createdNew
        instanceRoleMarked = True
#End If
    End Sub

    Friend Function IsSecondaryInstance() As Boolean
#If NETFRAMEWORK Then
        Return False
#Else
        Return instanceRoleMarked AndAlso secondaryInstanceValue
#End If
    End Function

    Friend Function InstanceRoleName() As String
        Return If(IsSecondaryInstance(), "secondary", "primary")
    End Function
End Module

#If Not NETFRAMEWORK Then
''' <summary>
''' Isolated offscreen startup verification mode (FMSWIN-1484) driven by <c>scripts/Test-ViewerStartGate.ps1</c>.
''' Activated by <c>FMS_START_CHECK=1</c> with <c>FMS_START_CHECK_OUT=&lt;path&gt;</c>; both variables are cleared
''' on read so child processes never inherit them. Skips single-instance locks, registry saves, saved-folder
''' restore, and user prompts, verifies the empty-state startup path twice, writes JSON, and exits.
''' </summary>
Friend Module ViewerStartCheck

    Friend Const EnableEnvVar As String = "FMS_START_CHECK"
    Friend Const OutputEnvVar As String = "FMS_START_CHECK_OUT"

    Private initialized As Boolean
    Private exceptionModeApplied As Boolean
    Private isActiveValue As Boolean
    Private outputPathValue As String = String.Empty
    Private resultWritten As Boolean

    Friend ReadOnly Property IsActive As Boolean
        Get
            Return isActiveValue
        End Get
    End Property

    Friend ReadOnly Property OutputPath As String
        Get
            Return outputPathValue
        End Get
    End Property

    Friend Sub Initialize()
        If initialized Then Return
        Dim flag As String = String.Empty
        Dim outPath As String = String.Empty
        Try
            flag = If(System.Environment.GetEnvironmentVariable(EnableEnvVar), String.Empty)
            outPath = If(System.Environment.GetEnvironmentVariable(OutputEnvVar), String.Empty)
            System.Environment.SetEnvironmentVariable(EnableEnvVar, Nothing)
            System.Environment.SetEnvironmentVariable(OutputEnvVar, Nothing)
        Catch
            flag = String.Empty
            outPath = String.Empty
        End Try
        isActiveValue = String.Equals(flag.Trim(), "1", System.StringComparison.Ordinal)
        outputPathValue = outPath.Trim()
        resultWritten = False
        exceptionModeApplied = False
        initialized = True
    End Sub

    Friend Sub ResetForTesting()
        initialized = False
        isActiveValue = False
        outputPathValue = String.Empty
        resultWritten = False
        exceptionModeApplied = False
    End Sub

    Friend Function ApplyUnhandledExceptionMode() As Boolean
        If exceptionModeApplied Then Return True
        Try
            System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.CatchException)
            exceptionModeApplied = True
            Return True
        Catch ex As System.InvalidOperationException
            Return False
        End Try
    End Function

    Friend Function FormatFaultDetail(ex As System.Exception, fallbackDetail As String) As String
        If ex Is Nothing Then
            Return If(String.IsNullOrEmpty(fallbackDetail), "unknown startup fault", fallbackDetail)
        End If
        Return ex.GetType().Name & ": " & ex.Message
    End Function

    Friend Sub WriteResult(status As String, version As String, emptyStateActionCount As Integer,
                           shown As Boolean, Optional detail As String = "")
        If resultWritten OrElse String.IsNullOrEmpty(outputPathValue) Then Return
        resultWritten = True
        Try
            Dim payload = New With {
                Key .status = If(status, String.Empty),
                Key .version = If(version, String.Empty),
                Key .shown = shown,
                Key .emptyStateActionCount = emptyStateActionCount,
                Key .detail = If(detail, String.Empty)
            }
            Dim json As String = System.Text.Json.JsonSerializer.Serialize(payload)
            Dim dir As String = System.IO.Path.GetDirectoryName(outputPathValue)
            If Not String.IsNullOrEmpty(dir) AndAlso Not System.IO.Directory.Exists(dir) Then
                System.IO.Directory.CreateDirectory(dir)
            End If
            System.IO.File.WriteAllText(outputPathValue, json, System.Text.Encoding.UTF8)
        Catch
        End Try
    End Sub

End Module
#End If
