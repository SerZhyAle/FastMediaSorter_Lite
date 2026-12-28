Option Strict On

Imports System.IO
Imports System.Reflection
#If Not NETFRAMEWORK Then
Imports System.Runtime.Loader
#End If

''' <summary>
''' Keeps the single-file build lightweight: only managed helper assemblies and
''' small UI assets are embedded. LGPL LibVLCSharp binding assemblies stay as
''' separate loose DLLs under lib\net10\ (mainline) and lib\net48\ (fallback)
''' so they remain dynamically linked and user-replaceable (FMSWIN-1266). Heavy
''' native runtimes (OCR/VLC) are handled separately on first use by
''' <see cref="OptionalRuntimeManager"/>.
''' </summary>
Friend NotInheritable Class RuntimeBootstrap

    Private Const ResourcePrefix As String = "FmsPayload"
    Private Const ManagedPrefix As String = ResourcePrefix & "managed/"

    Private Shared ReadOnly sync As New Object()
    Private Shared ReadOnly managedCache As New Dictionary(Of String, Assembly)(StringComparer.OrdinalIgnoreCase)

    Private Shared isInitialized As Boolean = False

    Public Shared Sub Initialize()
        SyncLock sync
            If isInitialized Then Return
            isInitialized = True
#If NETFRAMEWORK Then
            ' net48 fallback: resolves loose LGPL bindings from lib\net48\ first, then
            ' falls back to FmsPayloadmanaged/*.dll embedded resources for other helpers.
            AddHandler AppDomain.CurrentDomain.AssemblyResolve, AddressOf ResolveManagedAssembly
#Else
            ' net10 mainline single-file: LibVLCSharp and LibVLCSharp.WinForms are excluded
            ' from the bundle and shipped loose under lib\net10\ so they stay separate and
            ' never collide with the net48 sibling's lib\net48\ copies in the same folder.
            AddHandler AssemblyLoadContext.Default.Resolving, AddressOf ResolveLooseManagedAssembly
#End If
        End SyncLock
    End Sub

#If Not NETFRAMEWORK Then
    Private Shared Function ResolveLooseManagedAssembly(context As AssemblyLoadContext, assemblyName As AssemblyName) As Assembly
        If assemblyName Is Nothing OrElse String.IsNullOrWhiteSpace(assemblyName.Name) Then Return Nothing
        Dim requestedName As String = assemblyName.Name
        If Not String.Equals(requestedName, "LibVLCSharp", StringComparison.OrdinalIgnoreCase) AndAlso
           Not String.Equals(requestedName, "LibVLCSharp.WinForms", StringComparison.OrdinalIgnoreCase) Then
            Return Nothing
        End If

        Dim baseDir As String = AppContext.BaseDirectory
        If String.IsNullOrEmpty(baseDir) Then Return Nothing
        Dim candidate As String = Path.Combine(baseDir, "lib", "net10", requestedName & ".dll")
        If Not File.Exists(candidate) Then Return Nothing
        Return context.LoadFromAssemblyPath(candidate)
    End Function
#End If

    Public Shared Function OpenBundledAsset(relativePath As String) As Stream
        If String.IsNullOrWhiteSpace(relativePath) Then Return Nothing

        Dim normalized As String = relativePath.Replace("\"c, "/"c).TrimStart("/"c)
        Dim resourceName As String = ResourcePrefix & normalized
        Dim asm As Assembly = Assembly.GetExecutingAssembly()
        Dim stream As Stream = asm.GetManifestResourceStream(resourceName)
        If stream Is Nothing Then Return Nothing

        Dim copy As New MemoryStream()
        stream.CopyTo(copy)
        stream.Dispose()
        copy.Position = 0
        Return copy
    End Function

    Private Shared Function ResolveManagedAssembly(sender As Object, args As ResolveEventArgs) As Assembly
        Dim requestedName As String
        Try
            requestedName = New AssemblyName(args.Name).Name
        Catch
            Return Nothing
        End Try

        If String.IsNullOrWhiteSpace(requestedName) Then Return Nothing

        SyncLock sync
            If managedCache.ContainsKey(requestedName) Then
                Return managedCache(requestedName)
            End If

            For Each loaded As Assembly In AppDomain.CurrentDomain.GetAssemblies()
                Try
                    If String.Equals(loaded.GetName().Name, requestedName, StringComparison.OrdinalIgnoreCase) Then
                        managedCache(requestedName) = loaded
                        Return loaded
                    End If
                Catch
                End Try
            Next

            Dim asm As Assembly = Assembly.GetExecutingAssembly()
            Try
                Dim exeDir As String = Path.GetDirectoryName(asm.Location)
                If Not String.IsNullOrEmpty(exeDir) Then
                    Dim loosePath As String = Path.Combine(exeDir, "lib", "net48", requestedName & ".dll")
                    If File.Exists(loosePath) Then
                        Dim looseAssembly As Assembly = Assembly.LoadFrom(loosePath)
                        managedCache(requestedName) = looseAssembly
                        Return looseAssembly
                    End If
                End If
            Catch
            End Try

            Dim resourceName As String = ManagedPrefix & requestedName & ".dll"

            Using stream As Stream = asm.GetManifestResourceStream(resourceName)
                If stream Is Nothing Then Return Nothing

                Dim bytes(CInt(stream.Length) - 1) As Byte
                Dim read As Integer = stream.Read(bytes, 0, bytes.Length)
                If read <> bytes.Length Then Return Nothing

                Dim loadedAssembly As Assembly = Assembly.Load(bytes)
                managedCache(requestedName) = loadedAssembly
                Return loadedAssembly
            End Using
        End SyncLock
    End Function

End Class
