Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Collections.ObjectModel
Imports System.IO
Imports System.Text

''' <summary>
''' State isolation and history-privacy settings per WINDOWS-FILE-ENGINE v0.1 rule 6.
''' </summary>
Public NotInheritable Class FileEngineIsolationOptions
    Public Property ProductName As String = ""
    Public Property StateDirectory As String = ""
    Public Property UseIsolatedStateForVd As Boolean = False
    Public Property UseSharedState As Boolean = False
    Public Property SuppressHistory As Boolean = True
End Class

''' <summary>
''' Finalized CLI arguments and child environment variables prepared for one FileDO invocation.
''' </summary>
Public NotInheritable Class FileEngineLaunchPlan
    Public ReadOnly Property Arguments As IReadOnlyList(Of String)
    Public ReadOnly Property EnvironmentVariables As IReadOnlyDictionary(Of String, String)
    Public ReadOnly Property IsolatedStateDirectory As String
    Public ReadOnly Property IncludesNoHist As Boolean
    Public ReadOnly Property IsVirtualDiskOperation As Boolean
    Public ReadOnly Property OmittedStateRedirectForVd As Boolean

    Friend Sub New(
        arguments As List(Of String),
        environmentVariables As Dictionary(Of String, String),
        isolatedStateDirectory As String,
        includesNoHist As Boolean,
        isVirtualDiskOperation As Boolean,
        omittedStateRedirectForVd As Boolean)
        Me.Arguments = arguments.AsReadOnly()
        Me.EnvironmentVariables = New ReadOnlyDictionary(Of String, String)(environmentVariables)
        Me.IsolatedStateDirectory = If(isolatedStateDirectory, "")
        Me.IncludesNoHist = includesNoHist
        Me.IsVirtualDiskOperation = isVirtualDiskOperation
        Me.OmittedStateRedirectForVd = omittedStateRedirectForVd
    End Sub
End Class

''' <summary>
''' Builds isolated launch plans for FileDO CLI calls (WINDOWS-FILE-ENGINE v0.1 rule 6):
''' sets host-isolated FILEDO_STATE_DIR and manifest-advertised nohist on non-vd calls,
''' omits private FILEDO_STATE_DIR redirect for Disk-Manager vd calls, and always sets
''' FILEDO_AUTO_CONFIRM=1 and FILEDO_NO_UI=1.
''' </summary>
Public NotInheritable Class FileEngineIsolation

    Public Const StateDirEnvVar As String = "FILEDO_STATE_DIR"
    Public Const AutoConfirmEnvVar As String = "FILEDO_AUTO_CONFIRM"
    Public Const NoUiEnvVar As String = "FILEDO_NO_UI"
    Public Const NoRecycleEnvVar As String = "FILEDO_NO_RECYCLE"
    Private Const StateSubFolderName As String = "filedo-state"
    Private Const DefaultProductSegment As String = "SZA-FileEngine"

    Private Sub New()
    End Sub

    Public Shared Function IsVirtualDiskOperation(
        operationName As String,
        Optional manifest As FileEngineManifest = Nothing) As Boolean
        Dim opText As String = If(operationName, "").Trim()
        If opText.Length = 0 Then Return False
        If String.Equals(opText, "vd", StringComparison.OrdinalIgnoreCase) OrElse
           opText.StartsWith("vd ", StringComparison.OrdinalIgnoreCase) Then
            Return True
        End If
        If manifest IsNot Nothing Then
            Dim opInfo As FileEngineOperationInfo = Nothing
            If manifest.TryGetOperation(opText, opInfo) AndAlso opInfo IsNot Nothing Then
                Return String.Equals(opInfo.Family, "vd", StringComparison.OrdinalIgnoreCase)
            End If
        End If
        Return False
    End Function

    Public Shared Function ResolveDefaultStateDirectory(
        productName As String,
        Optional localAppDataDir As String = Nothing) As String
        Dim baseDir As String = ""
        If localAppDataDir IsNot Nothing Then
            baseDir = FileEnginePaths.NormalizePath(localAppDataDir)
        Else
            Try
                Dim folder As String = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
                baseDir = FileEnginePaths.NormalizePath(folder)
            Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is PlatformNotSupportedException
                baseDir = ""
            End Try
        End If
        If baseDir.Length = 0 Then Return ""
        Dim sanitized As String = SanitizeProductSegment(productName)
        Return FileEnginePaths.NormalizePath(Path.Combine(baseDir, sanitized, StateSubFolderName))
    End Function

    Public Shared Function BuildLaunchPlan(
        operationName As String,
        rawArgs As IEnumerable(Of String),
        manifest As FileEngineManifest,
        isolation As FileEngineIsolationOptions,
        Optional eventsPath As String = "",
        Optional stopFilePath As String = "",
        Optional extraEnvironment As IDictionary(Of String, String) = Nothing,
        Optional ensureJsonFlag As Boolean = True) As FileEngineLaunchPlan

        Dim opts As FileEngineIsolationOptions = If(isolation, New FileEngineIsolationOptions())
        Dim isVd As Boolean = IsVirtualDiskOperation(operationName, manifest)
        Dim omitStateForVd As Boolean = isVd AndAlso Not opts.UseIsolatedStateForVd
        Dim omitStateRedirect As Boolean = omitStateForVd OrElse opts.UseSharedState

        Dim args As New List(Of String)()
        If rawArgs IsNot Nothing Then
            For Each item As String In rawArgs
                If item IsNot Nothing Then args.Add(item)
            Next
        End If

        If ensureJsonFlag AndAlso Not ContainsTokenOrdinalIgnoreCase(args, "--json") Then
            args.Add("--json")
        End If

        Dim eventsNorm As String = If(eventsPath, "").Trim()
        If eventsNorm.Length > 0 AndAlso Not HasOptionWithValue(args, "--events") Then
            args.Add("--events")
            args.Add(eventsNorm)
        End If

        Dim stopNorm As String = If(stopFilePath, "").Trim()
        If stopNorm.Length > 0 AndAlso Not HasOptionWithValue(args, "--stop-file") Then
            args.Add("--stop-file")
            args.Add(stopNorm)
        End If

        Dim includesNoHist As Boolean = ContainsTokenOrdinalIgnoreCase(args, "nohist")
        If Not omitStateForVd AndAlso opts.SuppressHistory AndAlso Not includesNoHist Then
            If manifest IsNot Nothing AndAlso manifest.SupportsNoHist(operationName) Then
                args.Add("nohist")
                includesNoHist = True
            End If
        End If

        Dim env As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        If extraEnvironment IsNot Nothing Then
            For Each kv As KeyValuePair(Of String, String) In extraEnvironment
                If String.IsNullOrWhiteSpace(kv.Key) Then Continue For
                If String.Equals(kv.Key, AutoConfirmEnvVar, StringComparison.OrdinalIgnoreCase) OrElse
                   String.Equals(kv.Key, NoUiEnvVar, StringComparison.OrdinalIgnoreCase) Then
                    Continue For
                End If
                If omitStateRedirect AndAlso String.Equals(kv.Key, StateDirEnvVar, StringComparison.OrdinalIgnoreCase) Then
                    Continue For
                End If
                env(kv.Key) = If(kv.Value, "")
            Next
        End If

        env(AutoConfirmEnvVar) = "1"
        env(NoUiEnvVar) = "1"
        ' FileDO deletes and replaces permanently when it inherits an AI agent's environment. The host already says
        ' which it wants (--permanent), so a child of this application never takes that from the shell it came from.
        If Not env.ContainsKey(NoRecycleEnvVar) Then env(NoRecycleEnvVar) = "0"

        Dim isolatedStateDir As String = ""
        If Not omitStateRedirect Then
            Dim explicitState As String = FileEnginePaths.NormalizePath(opts.StateDirectory)
            isolatedStateDir = If(explicitState.Length > 0, explicitState, ResolveDefaultStateDirectory(opts.ProductName))
            If isolatedStateDir.Length > 0 Then
                env(StateDirEnvVar) = isolatedStateDir
            End If
        Else
            env.Remove(StateDirEnvVar)
        End If

        Return New FileEngineLaunchPlan(args, env, isolatedStateDir, includesNoHist, isVd, omitStateForVd)
    End Function

    Private Shared Function ContainsTokenOrdinalIgnoreCase(args As List(Of String), token As String) As Boolean
        For i As Integer = 0 To args.Count - 1
            If String.Equals(args(i), token, StringComparison.OrdinalIgnoreCase) Then
                Return True
            End If
        Next
        Return False
    End Function

    Private Shared Function HasOptionWithValue(args As List(Of String), optionName As String) As Boolean
        Dim prefix As String = optionName & "="
        For i As Integer = 0 To args.Count - 1
            Dim item As String = args(i)
            If String.Equals(item, optionName, StringComparison.OrdinalIgnoreCase) OrElse
               item.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) Then
                Return True
            End If
        Next
        Return False
    End Function

    Private Shared Function SanitizeProductSegment(productName As String) As String
        Dim raw As String = If(productName, "").Trim()
        If raw.Length = 0 Then Return DefaultProductSegment
        Dim invalid As Char() = Path.GetInvalidFileNameChars()
        Dim sb As New StringBuilder(raw.Length)
        For i As Integer = 0 To raw.Length - 1
            Dim ch As Char = raw(i)
            If Array.IndexOf(invalid, ch) >= 0 OrElse ch = "\"c OrElse ch = "/"c OrElse ch = ":"c Then
                sb.Append("-"c)
            Else
                sb.Append(ch)
            End If
        Next
        Dim cleaned As String = sb.ToString().Trim().Trim("."c, " "c)
        If cleaned.Length = 0 Then Return DefaultProductSegment
        Return cleaned
    End Function

End Class
