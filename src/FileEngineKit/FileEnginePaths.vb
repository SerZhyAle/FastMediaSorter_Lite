Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text
Imports Microsoft.Win32.SafeHandles

''' <summary>
''' Absolute-path validation, normalization, carried-marker resolution, shell-command parsing,
''' and Win32 final-path symlink/junction resolution compatible with net48, net8.0-windows, and net10.0-windows.
''' </summary>
Public Module FileEnginePaths

    Private Const FileShareRead As UInteger = &H1UI
    Private Const FileShareWrite As UInteger = &H2UI
    Private Const FileShareDelete As UInteger = &H4UI
    Private Const OpenExisting As UInteger = 3UI
    Private Const FileReadAttributes As UInteger = &H80UI
    Private Const FileFlagBackupSemantics As UInteger = &H2000000UI
    Private Const FileNameNormalized As UInteger = &H0UI

    Private Const ExtendedUncPrefix As String = "\\?\UNC\"
    Private Const ExtendedPrefix As String = "\\?\"

    <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Function CreateFileW(
        lpFileName As String,
        dwDesiredAccess As UInteger,
        dwShareMode As UInteger,
        lpSecurityAttributes As IntPtr,
        dwCreationDisposition As UInteger,
        dwFlagsAndAttributes As UInteger,
        hTemplateFile As IntPtr) As SafeFileHandle
    End Function

    <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Function GetFinalPathNameByHandleW(
        hFile As SafeFileHandle,
        lpszFilePath As StringBuilder,
        cchFilePath As UInteger,
        dwFlags As UInteger) As UInteger
    End Function

    Public Function IsAbsoluteWindowsPath(rawPath As String) As Boolean
        If String.IsNullOrWhiteSpace(rawPath) Then Return False
        Dim trimmed As String = rawPath.Trim().Trim(""""c)
        If trimmed.Length < 3 Then Return False

        ' Reject extended-length prefix for validation by inspecting its inner path.
        If trimmed.StartsWith(ExtendedUncPrefix, StringComparison.OrdinalIgnoreCase) Then
            Return IsUncPath("\\" & trimmed.Substring(ExtendedUncPrefix.Length))
        End If
        If trimmed.StartsWith(ExtendedPrefix, StringComparison.Ordinal) Then
            trimmed = trimmed.Substring(ExtendedPrefix.Length)
            If trimmed.Length < 3 Then Return False
        End If

        ' Drive-qualified absolute path: X:\ or X:/
        Dim first As Char = trimmed(0)
        If ((first >= "A"c AndAlso first <= "Z"c) OrElse (first >= "a"c AndAlso first <= "z"c)) AndAlso
           trimmed(1) = ":"c AndAlso
           (trimmed(2) = "\"c OrElse trimmed(2) = "/"c) Then
            Return True
        End If

        ' UNC path: \\server\share...
        Return IsUncPath(trimmed)
    End Function

    Private Function IsUncPath(value As String) As Boolean
        If value.Length < 5 Then Return False
        If value(0) <> "\"c OrElse value(1) <> "\"c OrElse value(2) = "\"c Then Return False
        Dim serverEnd As Integer = value.IndexOf("\"c, 2)
        If serverEnd <= 2 Then Return False
        If serverEnd + 1 >= value.Length Then Return False
        If value(serverEnd + 1) = "\"c Then Return False
        Return True
    End Function

    Public Function NormalizePath(rawPath As String) As String
        If Not IsAbsoluteWindowsPath(rawPath) Then Return ""
        Dim trimmed As String = StripExtendedLengthPrefix(rawPath.Trim().Trim(""""c))
        Try
            Return Path.GetFullPath(trimmed)
        Catch ex As ArgumentException
            Return ""
        Catch ex As NotSupportedException
            Return ""
        Catch ex As PathTooLongException
            Return ""
        End Try
    End Function

    Public Function StripExtendedLengthPrefix(pathValue As String) As String
        If String.IsNullOrEmpty(pathValue) Then Return ""
        If pathValue.StartsWith(ExtendedUncPrefix, StringComparison.OrdinalIgnoreCase) Then
            Return "\\" & pathValue.Substring(ExtendedUncPrefix.Length)
        End If
        If pathValue.StartsWith(ExtendedPrefix, StringComparison.Ordinal) Then
            Return pathValue.Substring(ExtendedPrefix.Length)
        End If
        Return pathValue
    End Function

    Public Function GetCarriedMarkerPath(exePath As String) As String
        Dim normalized As String = NormalizePath(exePath)
        If normalized.Length = 0 Then Return ""
        Dim dir As String = ""
        Dim stem As String = ""
        Try
            dir = Path.GetDirectoryName(normalized)
            stem = Path.GetFileNameWithoutExtension(normalized)
        Catch ex As ArgumentException
            Return ""
        End Try
        If String.IsNullOrEmpty(dir) OrElse String.IsNullOrEmpty(stem) Then Return ""
        Return Path.Combine(dir, stem & ".carried")
    End Function

    ''' <summary>
    ''' Extracts the executable path from a shell open command value, expands environment variables,
    ''' and returns a normalized absolute path (or empty string when invalid or relative).
    ''' </summary>
    Public Function ExtractExecutableFromShellCommand(commandText As String) As String
        If String.IsNullOrWhiteSpace(commandText) Then Return ""
        Dim trimmed As String = commandText.Trim()
        Dim candidate As String = ""
        If trimmed.StartsWith("""", StringComparison.Ordinal) Then
            Dim closingQuote As Integer = trimmed.IndexOf(""""c, 1)
            If closingQuote <= 1 Then Return ""
            candidate = trimmed.Substring(1, closingQuote - 1)
        Else
            Dim spaceIdx As Integer = trimmed.IndexOf(" "c)
            If spaceIdx > 0 Then
                Dim exePos As Integer = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase)
                Do While exePos > 0
                    Dim afterExe As Integer = exePos + 4
                    If afterExe = trimmed.Length OrElse Char.IsWhiteSpace(trimmed(afterExe)) Then
                        candidate = trimmed.Substring(0, afterExe)
                        Exit Do
                    End If
                    exePos = trimmed.IndexOf(".exe", exePos + 1, StringComparison.OrdinalIgnoreCase)
                Loop
                If candidate.Length = 0 Then candidate = trimmed.Substring(0, spaceIdx)
            Else
                candidate = trimmed
            End If
        End If
        candidate = Environment.ExpandEnvironmentVariables(candidate.Trim())
        Return NormalizePath(candidate)
    End Function

    Public Function ResolveFinalFilePath(rawPath As String) As String
        Dim normalized As String = NormalizePath(rawPath)
        If normalized.Length = 0 Then Return ""
        Try
            Using handle As SafeFileHandle = CreateFileW(
                normalized,
                FileReadAttributes,
                FileShareRead Or FileShareWrite Or FileShareDelete,
                IntPtr.Zero,
                OpenExisting,
                FileFlagBackupSemantics,
                IntPtr.Zero)
                If handle Is Nothing OrElse handle.IsInvalid Then
                    Return normalized
                End If

                Dim capacity As Integer = 260
                Dim buffer As New StringBuilder(capacity)
                Dim written As UInteger = GetFinalPathNameByHandleW(handle, buffer, CUInt(buffer.Capacity), FileNameNormalized)
                If written = 0UI Then
                    Return normalized
                End If
                If CInt(written) >= buffer.Capacity Then
                    buffer = New StringBuilder(CInt(written) + 2)
                    written = GetFinalPathNameByHandleW(handle, buffer, CUInt(buffer.Capacity), FileNameNormalized)
                    If written = 0UI OrElse CInt(written) >= buffer.Capacity Then
                        Return normalized
                    End If
                End If

                Dim resolved As String = StripExtendedLengthPrefix(buffer.ToString())
                Dim finalNormalized As String = NormalizePath(resolved)
                If finalNormalized.Length > 0 Then Return finalNormalized
                Return normalized
            End Using
        Catch ex As DllNotFoundException
            Return normalized
        Catch ex As EntryPointNotFoundException
            Return normalized
        Catch ex As UnauthorizedAccessException
            Return normalized
        Catch ex As IOException
            Return normalized
        End Try
    End Function

End Module
