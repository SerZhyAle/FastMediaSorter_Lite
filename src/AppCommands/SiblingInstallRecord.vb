Option Strict On
Option Explicit On
Option Compare Binary
Option Infer On

Imports System.Diagnostics
Imports System.IO
Imports System.Runtime.InteropServices
Imports Microsoft.Win32

' SIBLING-INVOCATION 0.1 rule 1 (FMSWIN-0907): one per-user install record per program under
' HKCU\Software\SZA\Programs\<ProductId> with the string values Exe, Channel, Version and ManifestVersion.
' The installers (publishing/installer/*.iss) write it and their uninstallers remove it; this module is the
' first-start writer for a hand-copied copy and for the MSIX build, which declares an execution alias per program
' (publishing/msix/AppxManifest.xml, FMSWIN-0952) and records the alias, not the exe inside the package. Windows
' keeps a package's HKCU writes private, so a finder outside the package is expected to find the Store copy by
' its alias on PATH (rule 2). The record holds no secret (rule 6).
Namespace AppCommands

    Friend Module SiblingInstallRecord

        Friend Const RegistryRoot As String = "Software\SZA\Programs"
        ''' <summary>The viewer's frozen install identity: its winget PackageIdentifier.</summary>
        Friend Const ViewerProductId As String = "SerZhyAle.FastMediaSorter"
        ''' <summary>The Share Manager has no winget package of its own; its id extends the package it ships in.</summary>
        Friend Const ShareManagerProductId As String = "SerZhyAle.FastMediaSorter.ShareManager"
        Friend Const ChannelCopy As String = "copy"
        Friend Const ChannelMsix As String = "msix"

        Private Const APPMODEL_ERROR_NO_PACKAGE As Integer = 15700

        <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=False)>
        Private Function GetCurrentPackageFamilyName(ByRef packageFamilyNameLength As Integer, <Out> packageFamilyName As Char()) As Integer
        End Function

        ''' <summary>Pure decision: write a first-start record only when other programs have a path to start this copy,
        ''' and when no record exists or the recorded Exe is gone. An installer's record that still points at an
        ''' existing file is never overwritten.</summary>
        Friend Function ShouldWriteAtFirstStart(startPath As String, recordedExe As String, recordedExeExists As Boolean) As Boolean
            If String.IsNullOrEmpty(startPath) Then Return False
            If String.IsNullOrEmpty(recordedExe) Then Return True
            Return Not recordedExeExists
        End Function

        ''' <summary>The per-package execution alias of a packaged program. It names this package's copy only and
        ''' stays the same across package updates, unlike the exe's own path under WindowsApps.</summary>
        Friend Function AliasPath(localAppData As String, packageFamilyName As String, exeName As String) As String
            Return Path.Combine(localAppData, "Microsoft", "WindowsApps", packageFamilyName, exeName)
        End Function

        ''' <summary>Writes the record at start when <see cref="ShouldWriteAtFirstStart"/> says so. Never throws.</summary>
        Friend Sub EnsureAtFirstStart(productId As String, manifestVersion As String)
            Try
                Dim exe As String = Path.GetFullPath(Process.GetCurrentProcess().MainModule.FileName)
                Dim family As String = PackageFamily()
                Dim startPath As String = exe
                If family IsNot Nothing Then
                    startPath = Nothing
                    If family.Length > 0 Then
                        Dim aliasFile As String = AliasPath(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), family, Path.GetFileName(exe))
                        ' Absent when the package declares no alias or the user switched it off.
                        If File.Exists(aliasFile) Then startPath = aliasFile
                    End If
                End If
                Dim keyPath As String = RegistryRoot & "\" & productId
                Dim recorded As String = Nothing
                Using k As RegistryKey = Registry.CurrentUser.OpenSubKey(keyPath, writable:=False)
                    If k IsNot Nothing Then recorded = TryCast(k.GetValue("Exe"), String)
                End Using
                Dim exists As Boolean = Not String.IsNullOrEmpty(recorded) AndAlso File.Exists(recorded)
                If Not ShouldWriteAtFirstStart(startPath, recorded, exists) Then Return
                Dim version As String = If(FileVersionInfo.GetVersionInfo(exe).FileVersion, String.Empty)
                Using k As RegistryKey = Registry.CurrentUser.CreateSubKey(keyPath)
                    k.SetValue("Exe", startPath, RegistryValueKind.String)
                    k.SetValue("Channel", If(family Is Nothing, ChannelCopy, ChannelMsix), RegistryValueKind.String)
                    k.SetValue("Version", version, RegistryValueKind.String)
                    k.SetValue("ManifestVersion", manifestVersion, RegistryValueKind.String)
                End Using
            Catch
                ' A missing record only means a finder falls back to the later steps of rule 2.
            End Try
        End Sub

        ''' <summary>Nothing for an unpackaged process; the package family name, or "" when it cannot be read.</summary>
        Private Function PackageFamily() As String
            Try
                Dim buffer(255) As Char
                Dim length As Integer = buffer.Length
                Dim result As Integer = GetCurrentPackageFamilyName(length, buffer)
                If result = APPMODEL_ERROR_NO_PACKAGE Then Return Nothing
                If result <> 0 Then Return String.Empty
                Return New String(buffer, 0, Math.Max(0, length - 1))
            Catch
                ' Windows 7 has no such export: no packages there.
                Return Nothing
            End Try
        End Function

    End Module

End Namespace
