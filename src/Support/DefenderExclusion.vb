#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.ComponentModel
Imports System.Diagnostics
Imports System.Globalization
Imports System.IO

Friend Enum DefenderExclusionOutcome
    Added = 0
    Cancelled = 1
    InvalidFolder = 2
    PowerShellMissing = 3
    Failed = 4
End Enum

Friend NotInheritable Class DefenderExclusionResult
    Friend ReadOnly Property Outcome As DefenderExclusionOutcome
    Friend ReadOnly Property FolderPath As String
    Friend ReadOnly Property ExitCode As Integer

    Friend Sub New(outcome As DefenderExclusionOutcome, folderPath As String, Optional exitCode As Integer = 0)
        Me.Outcome = outcome
        Me.FolderPath = If(folderPath, String.Empty)
        Me.ExitCode = exitCode
    End Sub

    Friend Function ToCommandResult() As CommandResult
        Select Case Outcome
            Case DefenderExclusionOutcome.Added
                Return CommandResult.Ok(Localization.TF("Папка программы добавлена в исключения Защитника Windows: {0}",
                                                        Localization.LtrValue(FolderPath)))
            Case DefenderExclusionOutcome.Cancelled
                Return CommandResult.Warning(Localization.T("Запрос прав администратора отменён."))
            Case DefenderExclusionOutcome.InvalidFolder
                Return CommandResult.Warning(Localization.T("Не удалось определить папку программы для добавления в исключения Защитника Windows."))
            Case DefenderExclusionOutcome.PowerShellMissing
                Return CommandResult.Warning(Localization.T("Не удалось найти Windows PowerShell для настройки исключений Защитника Windows."))
            Case Else
                Return CommandResult.Warning(Localization.T("Не удалось добавить папку программы в исключения Защитника Windows. Возможно, Защитник отключён или управляется политикой системы."))
        End Select
    End Function
End Class

''' <summary>Adds the running program's installation folder to Windows Defender exclusions on explicit user request
''' via elevated Windows PowerShell (<c>Add-MpPreference -ExclusionPath</c>; FMSWIN-1178). Never runs automatically
''' and refuses drive or share roots.</summary>
Friend NotInheritable Class DefenderExclusion
    Private Const ErrorCancelled As Integer = 1223

    Private Sub New()
    End Sub

    ''' <summary>Returns the base directory of the running program; a test replaces it.</summary>
    Friend Shared ResolveBaseDirectory As Func(Of String) = Function() AppContext.BaseDirectory

    ''' <summary>Checks whether the target folder exists on disk; a test replaces it.</summary>
    Friend Shared DirectoryExists As Func(Of String, Boolean) = AddressOf Directory.Exists

    ''' <summary>Checks whether the Windows PowerShell executable exists; a test replaces it.</summary>
    Friend Shared FileExists As Func(Of String, Boolean) = AddressOf File.Exists

    ''' <summary>Resolves the full path to Windows PowerShell 5.1; a test replaces it.</summary>
    Friend Shared ResolvePowerShellPath As Func(Of String) = AddressOf DefaultPowerShellPath

    ''' <summary>Starts an elevated process and returns its exit code; a test replaces it so no UAC prompt opens.</summary>
    Friend Shared RunElevatedProcess As Func(Of String, String, Integer) = AddressOf StartElevatedAndWait

    Friend Shared Function DefaultPowerShellPath() As String
        Return Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe")
    End Function

    ''' <summary>Normalizes a rooted folder path and rejects empty, relative, quote/control-bearing, or drive/share root paths.</summary>
    Friend Shared Function NormalizeProgramFolder(rawPath As String) As String
        If String.IsNullOrWhiteSpace(rawPath) Then Return String.Empty
        Dim candidate As String = rawPath.Trim()
        If candidate.IndexOfAny(Path.GetInvalidPathChars()) >= 0 OrElse
           candidate.Contains(""""c) OrElse
           candidate.Contains(ControlChars.Cr) OrElse
           candidate.Contains(ControlChars.Lf) OrElse
           candidate.Contains(ControlChars.NullChar) Then
            Return String.Empty
        End If
        If Not Path.IsPathFullyQualified(candidate) Then Return String.Empty

        Dim fullPath As String
        Try
            fullPath = Path.GetFullPath(candidate)
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException
            Return String.Empty
        End Try

        Dim root As String = Path.GetPathRoot(fullPath)
        If String.IsNullOrEmpty(root) Then Return String.Empty
        Dim trimmed As String = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
        Dim trimmedRoot As String = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
        If String.IsNullOrEmpty(trimmed) OrElse String.Equals(trimmed, trimmedRoot, StringComparison.OrdinalIgnoreCase) Then
            Return String.Empty
        End If
        Return trimmed
    End Function

    Friend Shared Function CurrentProgramFolder() As String
        Return NormalizeProgramFolder(ResolveBaseDirectory.Invoke())
    End Function

    ''' <summary>Builds the Windows PowerShell command line using single-quoted escaping so special path characters cannot expand.</summary>
    Friend Shared Function BuildPowerShellArguments(folderPath As String) As String
        Dim normalized As String = NormalizeProgramFolder(folderPath)
        If String.IsNullOrEmpty(normalized) Then
            Throw New ArgumentException("A valid non-root program folder path is required.", NameOf(folderPath))
        End If
        ' PowerShell also closes a single-quoted string on the typographic quotes U+2018..U+201B; each is escaped by doubling.
        Dim escaped As String = normalized
        For Each quote As Char In New Char() {"'"c, ChrW(&H2018), ChrW(&H2019), ChrW(&H201A), ChrW(&H201B)}
            escaped = escaped.Replace(New String(quote, 1), New String(quote, 2))
        Next
        Return "-NoProfile -NonInteractive -WindowStyle Hidden -Command ""Add-MpPreference -ExclusionPath '" & escaped & "' -ErrorAction Stop"""
    End Function

    Friend Shared Function AddCurrentProgramFolder() As DefenderExclusionResult
        Return AddFolder(ResolveBaseDirectory.Invoke())
    End Function

    Friend Shared Function AddFolder(rawPath As String) As DefenderExclusionResult
        Dim folder As String = NormalizeProgramFolder(rawPath)
        If String.IsNullOrEmpty(folder) OrElse Not DirectoryExists.Invoke(folder) Then
            Return New DefenderExclusionResult(DefenderExclusionOutcome.InvalidFolder, folder)
        End If

        Dim powerShellPath As String = ResolvePowerShellPath.Invoke()
        If String.IsNullOrEmpty(powerShellPath) OrElse Not FileExists.Invoke(powerShellPath) Then
            Return New DefenderExclusionResult(DefenderExclusionOutcome.PowerShellMissing, folder)
        End If

        Dim arguments As String = BuildPowerShellArguments(folder)
        Try
            Dim exitCode As Integer = RunElevatedProcess.Invoke(powerShellPath, arguments)
            If exitCode = 0 Then
                Return New DefenderExclusionResult(DefenderExclusionOutcome.Added, folder, 0)
            End If
            AppFileLogger.WriteLine("DefenderExclusion: powershell exited with code " & exitCode.ToString(CultureInfo.InvariantCulture))
            Return New DefenderExclusionResult(DefenderExclusionOutcome.Failed, folder, exitCode)
        Catch ex As Win32Exception When ex.NativeErrorCode = ErrorCancelled
            Return New DefenderExclusionResult(DefenderExclusionOutcome.Cancelled, folder, ErrorCancelled)
        Catch ex As Exception
            AppFileLogger.LogException("DefenderExclusion: adding folder exclusion", ex)
            Return New DefenderExclusionResult(DefenderExclusionOutcome.Failed, folder, -1)
        End Try
    End Function

    Private Shared Function StartElevatedAndWait(fileName As String, arguments As String) As Integer
        Dim info As New ProcessStartInfo With {
            .FileName = fileName,
            .Arguments = arguments,
            .UseShellExecute = True,
            .Verb = "runas",
            .WindowStyle = ProcessWindowStyle.Hidden}
        Using proc As Process = Process.Start(info)
            If proc Is Nothing Then Return -1
            proc.WaitForExit()
            Return proc.ExitCode
        End Using
    End Function
End Class
#End If
