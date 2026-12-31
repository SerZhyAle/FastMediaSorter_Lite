Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.ComponentModel
Imports System.Diagnostics
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Security.Principal
Imports System.Text.Json

''' <summary>Host-neutral management of the person's optional scheduled-operations service. Install the host and
''' product id first. Call mutations only in response to the person's own action, outside the UI thread;
''' call RefreshImage on a normal program start. The program routes the two helper switches before its mutex/UI.
''' Before registration is confirmed, the host explains the full-account-rights policy, including writable list/image
''' and later promotion. Maintenance explains that rights are determined at service logon (rule 31, 0.3).</summary>
Public NotInheritable Class ScheduledServiceRegistration
    Public Const RegisterSwitch As String = ScheduledServiceArguments.RegisterSwitch
    Public Const PasswordSwitch As String = ScheduledServiceArguments.PasswordSwitch
    Private Const ServiceFolderName As String = "ScheduledService"
    Private Const AppFolderName As String = "app"
    Private Const DotNetFolderName As String = "dotnet"
    Private Const HostFxrFileName As String = "hostfxr.dll"
    Private Const NoPackage As Integer = 15700
    Private Const InvalidData As Integer = 13
    Private Shared ReadOnly SharedDotNetSubtrees As String() = {
        "host\fxr",
        "shared\Microsoft.NETCore.App",
        "shared\Microsoft.WindowsDesktop.App"
    }

    Private NotInheritable Class SharedRuntimeManifest
        Friend ReadOnly AppFiles As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Friend ReadOnly RootNativeFiles As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    End Class

    <DllImport("kernel32.dll", EntryPoint:="GetCurrentPackageFullName", ExactSpelling:=True, CharSet:=CharSet.Unicode)>
    Private Shared Function GetCurrentPackageFullName(ByRef length As UInteger, name As IntPtr) As Integer
    End Function

    Private Sub New()
    End Sub

    ''' <summary>Read-only, including in an MSIX copy. An SCM access error is distinct from a missing service.</summary>
    Public Shared Function QueryStatus(Optional storeFolder As String = Nothing) As ScheduledServiceInfo
        Dim folder As String = ResolveStore(storeFolder)
        Dim record As ScheduledServiceRecord = ScheduledServiceRecord.TryRead(folder)
        If record Is Nothing AndAlso File.Exists(Path.Combine(folder, ScheduledServiceRecord.FileName)) Then
            Return New ScheduledServiceInfo(ScheduledServicePageState.Unknown, ScheduledServicePageState.Unknown, "", InvalidData)
        End If
        Dim status As ScheduledServiceStatus = QueryRecord(record)
        ' The system does not keep a refused logon in the service status; only its event log does (event 7038).
        ' An event older than the record is stale: registration and a password update rewrite service.json.
        Dim refused As Boolean = status.State = ScheduledServiceRunState.Stopped AndAlso status.QueryError = 0 AndAlso
            ScheduledServiceLogonEvents.PasswordRefused(record.ServiceName,
                File.GetLastWriteTimeUtc(Path.Combine(folder, ScheduledServiceRecord.FileName)))
        Return ScheduledServiceArguments.PageStatus(record, status, ScheduledElection.Product, refused)
    End Function

    ''' <param name="programFolder">The host's own folder name under LocalAppData\SZA, e.g. its stable program id.</param>
    ''' <param name="storeFolder">Optional shared-store override; resolved in the person's session before elevation.</param>
    ''' <param name="startupFiles">Additional relative startup payload files beside the exe, if the host uses them.
    ''' Hosts using the shared runtime layout (app\&lt;exe&gt;.deps.json + dotnet\) automatically stage their app\
    ''' dependencies, root native DLLs declared in deps.json, and dotnet\ runtime tree; startupFiles adds any extra
    ''' relative payload files.</param>
    Public Shared Function Register(programFolder As String, Optional storeFolder As String = Nothing,
                                    Optional startupFiles As IEnumerable(Of String) = Nothing) As ScheduledServiceResult
        Dim platform As ScheduledServiceResult = PlatformPreflight(requireComponent:=True)
        If Not platform.Success Then Return platform
        Try
            Dim folder As String = ResolveStore(storeFolder)
            Dim imageDirectory As String = ImageFolder(programFolder)
            Using programLock As FileStream = AcquireMutation(Path.GetDirectoryName(imageDirectory), "scheduled-service-image.lock"),
                  storeLock As FileStream = AcquireMutation(folder)
                Dim previous As ScheduledServiceRecord = ReadRecord(folder)
                Dim preflight As ScheduledServiceResult = ScheduledServiceArguments.Preflight(False, True, True, previous, QueryRecord(previous))
                If Not preflight.Success Then Return preflight
                Using identity As WindowsIdentity = WindowsIdentity.GetCurrent()
                    Dim sid As SecurityIdentifier = identity.User
                    If Not ScheduledServiceArguments.IsPersonSid(sid) Then Return New ScheduledServiceResult(50, "A person's Windows account is required.")
                    Dim serviceName As String = ScheduledServiceRecord.ServiceNameFor(ScheduledElection.Product, sid.Value)
                    Dim existing As ScheduledServiceStatus = ScheduledServiceStateQuery.Instance.Query(serviceName)
                    If Not ScheduledServiceArguments.IsGone(existing) Then
                        Return New ScheduledServiceResult(1073, "This program already has a service for your account. Remove it before registering again.")
                    End If
                    Dim origin As String = CurrentExe()
                    Dim image As String = Path.Combine(imageDirectory, Path.GetFileName(origin))
                    Dim record As New ScheduledServiceRecord With {.Product = ScheduledElection.Product,
                        .ServiceName = serviceName, .Account = sid.Value, .Image = image,
                        .Origin = origin, .RegisteredAt = DateTime.Now}
                    ' Reserve the origin before StartService: the service can enter its first engine poll immediately.
                    If Not ScheduledServiceRecord.Write(folder, record) Then Return BusyRecord()
                    Dim result As ScheduledServiceResult = Nothing
                    Try
                        CopyImage(origin, image, startupFiles)
                        result = RunElevated(HelperArguments(RegisterSwitch, record, identity.Name, folder), origin)
                        If result.Success AndAlso Not ScheduledServiceRecord.Write(folder, record) Then Return BusyRecord()
                        Return result
                    Finally
                        If (result Is Nothing OrElse Not result.Success) AndAlso
                           ScheduledServiceArguments.IsGone(ScheduledServiceStateQuery.Instance.Query(serviceName)) Then
                            ' Restore a stale record, including its unknown members. Never discard an existing service's record.
                            Dim restored As Boolean = If(previous Is Nothing, ScheduledServiceRecord.Delete(folder),
                                                         ScheduledServiceRecord.Write(folder, previous))
                            If Not restored Then AppFileLogger.WriteLine("Scheduled service: registration record rollback could not be saved")
                            If previous Is Nothing AndAlso restored Then CleanupImageFolder(imageDirectory)
                        End If
                    End Try
                End Using
            End Using
        Catch ex As Exception When IsManagementError(ex)
            Return Failure(ex, "Could not register the scheduled operations service.")
        End Try
    End Function

    ''' <summary>Stop, delete and remove the private image. The service logon right is deliberately retained.</summary>
    Public Shared Function Remove(programFolder As String, Optional storeFolder As String = Nothing) As ScheduledServiceResult
        Dim platform As ScheduledServiceResult = PlatformPreflight(requireComponent:=False)
        If Not platform.Success Then Return platform
        Try
            Dim folder As String = ResolveStore(storeFolder)
            Dim imageDirectory As String = ImageFolder(programFolder)
            If ReadRecord(folder) Is Nothing Then Return New ScheduledServiceResult(0, "The service is already removed.")
            Using programLock As FileStream = AcquireMutation(Path.GetDirectoryName(imageDirectory), "scheduled-service-image.lock"),
                  storeLock As FileStream = AcquireMutation(folder)
                Dim record As ScheduledServiceRecord = ReadRecord(folder)
                If record Is Nothing Then Return New ScheduledServiceResult(0, "The service is already removed.")
                ValidateOwnedRecord(record, imageDirectory)
                Dim status As ScheduledServiceStatus = QueryRecord(record)
                If Not ScheduledServiceArguments.IsGone(status) Then
                    ScheduledServiceScm.VerifyConfiguration(record.ServiceName, New SecurityIdentifier(record.Account),
                        ScheduledServiceArguments.ImageCommand(record.Image, folder))
                    ScheduledServiceScm.StopAndWait(record.ServiceName)
                    ScheduledServiceScm.Delete(record.ServiceName)
                End If
                DeleteImageFolder(imageDirectory)
                If Not ScheduledServiceRecord.Delete(folder) Then Return BusyRecord()
                AppFileLogger.WriteLine("Scheduled service: removed; SeServiceLogonRight remains granted")
                Return New ScheduledServiceResult(0, "The scheduled operations service was removed.")
            End Using
        Catch ex As Exception When IsManagementError(ex)
            Return Failure(ex, "Could not remove the scheduled operations service.")
        End Try
    End Function

    ''' <summary>For an uninstaller (spec 222 7.7): removes the service only when this program registered it from the
    ''' exe that is running now, so removing one copy never takes another copy's service.</summary>
    Public Shared Function RemoveForThisCopy(programFolder As String, Optional storeFolder As String = Nothing) As ScheduledServiceResult
        Try
            Dim record As ScheduledServiceRecord = ScheduledServiceRecord.TryRead(ResolveStore(storeFolder))
            If record Is Nothing OrElse Not RegisteredByCopy(record.Product, record.Origin, ScheduledElection.Product, CurrentExe()) Then
                Return New ScheduledServiceResult(0, "")
            End If
        Catch ex As Exception When IsManagementError(ex)
            Return Failure(ex, "Could not read the scheduled operations service record.")
        End Try
        Return Remove(programFolder, storeFolder)
    End Function

    Friend Shared Function RegisteredByCopy(recordProduct As String, recordOrigin As String,
                                            product As String, exe As String) As Boolean
        Return Not String.IsNullOrEmpty(recordOrigin) AndAlso
            String.Equals(recordProduct, product, StringComparison.OrdinalIgnoreCase) AndAlso
            String.Equals(recordOrigin, exe, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>One elevated password prompt. The helper validates the configured account and starts the service.</summary>
    Public Shared Function UpdatePassword(programFolder As String, Optional storeFolder As String = Nothing) As ScheduledServiceResult
        Dim platform As ScheduledServiceResult = PlatformPreflight(requireComponent:=False)
        If Not platform.Success Then Return platform
        Try
            Dim folder As String = ResolveStore(storeFolder)
            Dim imageDirectory As String = ImageFolder(programFolder)
            Using programLock As FileStream = AcquireMutation(Path.GetDirectoryName(imageDirectory), "scheduled-service-image.lock"),
                  storeLock As FileStream = AcquireMutation(folder)
                Dim record As ScheduledServiceRecord = ReadRecord(folder)
                ValidateOwnedRecord(record, imageDirectory)
                If ScheduledServiceArguments.IsGone(QueryRecord(record)) Then Return New ScheduledServiceResult(1060, "The service no longer exists.")
                Using identity As WindowsIdentity = WindowsIdentity.GetCurrent()
                    Dim result As ScheduledServiceResult = RunElevated(HelperArguments(PasswordSwitch, record, identity.Name, folder), CurrentExe())
                    ' The new write time retires the refused-logon events of the old password; a failed save is logged there.
                    If result.Success Then ScheduledServiceRecord.Write(folder, record)
                    Return result
                End Using
            End Using
        Catch ex As Exception When IsManagementError(ex)
            Return Failure(ex, "Could not update the service password.")
        End Try
    End Function

    ''' <summary>Refresh the copy only when the program is newer or the image is missing. No elevated helper is used.
    ''' A stopped service is started with the new image when the component is offered. Hosts using the shared runtime
    ''' layout (app\&lt;exe&gt;.deps.json + dotnet\) automatically refresh their app\ dependencies, root native DLLs
    ''' declared in deps.json, and dotnet\ runtime tree; startupFiles adds any extra relative payload files.</summary>
    Public Shared Function RefreshImage(programFolder As String, Optional storeFolder As String = Nothing,
                                        Optional startupFiles As IEnumerable(Of String) = Nothing) As ScheduledServiceResult
        Dim platform As ScheduledServiceResult = PlatformPreflight(requireComponent:=True)
        If Not platform.Success Then Return platform
        Try
            Dim folder As String = ResolveStore(storeFolder)
            Dim imageDirectory As String = ImageFolder(programFolder)
            Dim existing As ScheduledServiceRecord = ReadRecord(folder)
            If existing Is Nothing OrElse Not String.Equals(existing.Product, ScheduledElection.Product, StringComparison.OrdinalIgnoreCase) OrElse
               ScheduledServiceArguments.IsGone(QueryRecord(existing)) Then Return New ScheduledServiceResult(0, "")
            Using programLock As FileStream = AcquireMutation(Path.GetDirectoryName(imageDirectory), "scheduled-service-image.lock"),
                  storeLock As FileStream = AcquireMutation(folder)
                Dim record As ScheduledServiceRecord = ReadRecord(folder)
                If record Is Nothing OrElse Not String.Equals(record.Product, ScheduledElection.Product, StringComparison.OrdinalIgnoreCase) OrElse
                   ScheduledServiceArguments.IsGone(QueryRecord(record)) Then Return New ScheduledServiceResult(0, "")
                ValidateOwnedRecord(record, imageDirectory)
                Dim origin As String = CurrentExe()
                If Not NeedsRefresh(origin, record.Image) Then Return New ScheduledServiceResult(0, "")
                ScheduledServiceScm.VerifyConfiguration(record.ServiceName, New SecurityIdentifier(record.Account),
                    ScheduledServiceArguments.ImageCommand(record.Image, folder))
                ' Stage the new files before stopping the service. Only the directory swap needs the stopped image.
                Dim staged As String = StageImage(origin, record.Image, startupFiles)
                Try
                    ScheduledServiceScm.StopAndWait(record.ServiceName)
                    Try
                        InstallImage(staged, imageDirectory)
                    Catch
                        ScheduledServiceScm.Start(record.ServiceName)
                        Throw
                    End Try
                    record.Origin = origin
                    If Not ScheduledServiceRecord.Write(folder, record) Then
                        ScheduledServiceScm.Start(record.ServiceName)
                        Return BusyRecord()
                    End If
                    ScheduledServiceScm.Start(record.ServiceName)
                    Return New ScheduledServiceResult(0, "The scheduled operations service image was updated.")
                Finally
                    CleanupImageFolder(staged)
                End Try
            End Using
        Catch ex As Exception When IsManagementError(ex)
            Return Failure(ex, "Could not refresh the scheduled operations service image.")
        End Try
    End Function

    ''' <summary>Call after installing the host, before any application window or single-instance check.
    ''' True means the arguments belonged to the helper and the process must exit with exitCode.</summary>
    Public Shared Function TryRunElevated(args As String(), ByRef exitCode As Integer) As Boolean
        If args Is Nothing OrElse args.Length = 0 OrElse Not ScheduledServiceArguments.IsVerb(args(0)) Then Return False
        Dim request As ScheduledServiceArguments = Nothing
        exitCode = 87
        If Not ScheduledServiceArguments.TryParse(args, request) Then Return True
        Dim result As ScheduledServiceResult
        Try
            Dim platform As ScheduledServiceResult = PlatformPreflight(requireComponent:=False)
            If Not platform.Success Then
                result = platform
            Else
                Using identity As WindowsIdentity = WindowsIdentity.GetCurrent()
                    If Not New WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator) OrElse Not Environment.UserInteractive Then
                        Throw New Win32Exception(740, "Run this service action from your signed-in program with administrator approval.")
                    End If
                    If String.IsNullOrEmpty(request.Store) AndAlso Not identity.User.Value.Equals(request.Sid, StringComparison.Ordinal) Then
                        Throw New Win32Exception(87, "The person's store folder must be supplied when another account approves elevation.")
                    End If
                End Using
                Dim sid As New SecurityIdentifier(request.Sid)
                Dim folder As String = ResolveStore(request.Store)
                Dim record As ScheduledServiceRecord = ReadRecord(folder)
                Dim serviceName As String = ScheduledServiceRecord.ServiceNameFor(ScheduledElection.Product, sid.Value)
                If record Is Nothing OrElse record.Product <> ScheduledElection.Product OrElse record.Account <> sid.Value OrElse
                   record.ServiceName <> serviceName OrElse Not SamePath(record.Image, request.Image) OrElse Not File.Exists(record.Image) Then
                    Throw New Win32Exception(InvalidData, "The service request does not match the person's recorded list.")
                End If
                Dim command As String = ScheduledServiceArguments.ImageCommand(record.Image, folder)
                If request.Verb = RegisterSwitch Then
                    ScheduledServiceCredentials.WithVerifiedPassword(request.Account, sid,
                        Sub(account, password)
                            ScheduledServiceCredentials.GrantServiceLogon(sid)
                            ScheduledServiceScm.Register(serviceName, ScheduledKitHost.Current.ProductName &
                                " - scheduled operations (" & request.Account & ")", command, account, sid, password)
                        End Sub)
                    result = New ScheduledServiceResult(0, "Your list now runs even when you are not signed in.")
                Else
                    ScheduledServiceScm.VerifyConfiguration(serviceName, sid, command)
                    ScheduledServiceCredentials.WithVerifiedPassword(request.Account, sid,
                        Sub(account, password) ScheduledServiceScm.UpdatePassword(serviceName, sid, command, password))
                    result = New ScheduledServiceResult(0, "The service password was updated.")
                End If
            End If
        Catch ex As Exception When IsManagementError(ex)
            result = Failure(ex, "The service action could not be completed.")
        End Try
        exitCode = result.ExitCode
        Try
            ScheduledServiceArguments.WriteResult(request.ResultPath, result)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppFileLogger.WriteLine("Scheduled service: could not write the elevated result (" & ex.GetType().Name & ")")
            exitCode = 13
        End Try
        Return True
    End Function

    Private Shared Function PlatformPreflight(requireComponent As Boolean) As ScheduledServiceResult
        Dim length As UInteger
        Dim packaged As Boolean = GetCurrentPackageFullName(length, IntPtr.Zero) <> NoPackage
        Return ScheduledServiceArguments.Preflight(packaged, RuntimeInformation.ProcessArchitecture = Architecture.X64,
            Not requireComponent OrElse ScheduledKitHost.Current.FeatureOffered("scheduled"), Nothing, New ScheduledServiceStatus())
    End Function

    Private Shared Function ResolveStore(store As String) As String
        Return Path.TrimEndingDirectorySeparator(Path.GetFullPath(If(String.IsNullOrEmpty(store), ScheduledStore.DefaultFolder(), store)))
    End Function

    Private Shared Function ReadRecord(folder As String) As ScheduledServiceRecord
        If New ScheduledStore(folder).LayoutTooNew Then Throw New Win32Exception(InvalidData, "This list was saved by a newer program.")
        Dim record As ScheduledServiceRecord = ScheduledServiceRecord.TryRead(folder)
        If record Is Nothing AndAlso File.Exists(Path.Combine(folder, ScheduledServiceRecord.FileName)) Then
            Throw New Win32Exception(InvalidData, "The service registration record could not be read.")
        End If
        Return record
    End Function

    Private Shared Function QueryRecord(record As ScheduledServiceRecord) As ScheduledServiceStatus
        If record Is Nothing OrElse Not record.NamesService Then Return New ScheduledServiceStatus With {.State = ScheduledServiceRunState.Gone}
        Return ScheduledServiceStateQuery.Instance.Query(record.ServiceName)
    End Function

    Private Shared Function ImageFolder(programFolder As String) As String
        If String.IsNullOrWhiteSpace(programFolder) OrElse programFolder = "." OrElse programFolder = ".." OrElse
           programFolder.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 OrElse programFolder.EndsWith("."c) OrElse
           programFolder.EndsWith(" "c) Then Throw New ArgumentException("A single program folder name is required.")
        Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SZA", programFolder, ServiceFolderName)
    End Function

    Private Shared Function CurrentExe() As String
        Dim exe As String = Environment.ProcessPath
        If String.IsNullOrEmpty(exe) OrElse Not File.Exists(exe) Then Throw New IOException("The current program exe could not be found.")
        Return exe
    End Function

    Private Shared Function AcquireMutation(folder As String, Optional lockName As String = "service-registration.lock") As FileStream
        Directory.CreateDirectory(folder)
        Return New FileStream(Path.Combine(folder, lockName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)
    End Function

    Private Shared Sub ValidateOwnedRecord(record As ScheduledServiceRecord, imageDirectory As String)
        If record Is Nothing OrElse Not record.NamesService Then Throw New Win32Exception(1060, "No service is registered for this list.")
        Dim sid As String = ScheduledServiceRecord.CurrentSid()
        If Not String.Equals(record.Product, ScheduledElection.Product, StringComparison.OrdinalIgnoreCase) OrElse
           record.Account <> sid OrElse record.ServiceName <> ScheduledServiceRecord.ServiceNameFor(ScheduledElection.Product, sid) OrElse
           Not ScheduledServiceArguments.FullPath(record.Image) OrElse Not SamePath(Path.GetDirectoryName(record.Image), imageDirectory) Then
            Throw New Win32Exception(InvalidData, "The registered service belongs to a different program or account.")
        End If
    End Sub

    Private Shared Function SamePath(left As String, right As String) As Boolean
        Return String.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase)
    End Function

    Private Shared Function HelperArguments(verb As String, record As ScheduledServiceRecord, account As String,
                                            folder As String) As ScheduledServiceArguments
        Return New ScheduledServiceArguments With {.Verb = verb, .Sid = record.Account, .Account = account,
            .Image = record.Image, .Store = folder, .ResultPath = ScheduledServiceArguments.NewResultPath()}
    End Function

    Private Shared Function RunElevated(request As ScheduledServiceArguments, exe As String) As ScheduledServiceResult
        Try
            Dim info As New ProcessStartInfo With {.FileName = exe, .UseShellExecute = True, .Verb = "runas",
                .WorkingDirectory = Path.GetDirectoryName(exe)}
            For Each argument As String In request.ToArguments()
                info.ArgumentList.Add(argument)
            Next
            Using process As Process = Process.Start(info)
                If process Is Nothing Then Return New ScheduledServiceResult(13, "The elevated service helper could not be started.")
                process.WaitForExit()
                Return ScheduledServiceArguments.ReadResult(request.ResultPath, process.ExitCode)
            End Using
        Catch ex As Win32Exception
            Return New ScheduledServiceResult(ex.NativeErrorCode, If(ex.NativeErrorCode = 1223,
                "Administrator approval was cancelled.", "The elevated service helper could not be started."))
        Finally
            Try
                File.Delete(request.ResultPath)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                AppFileLogger.WriteLine("Scheduled service: helper result could not be removed (" & ex.GetType().Name & ")")
            End Try
        End Try
    End Function

    Friend Shared Function NeedsRefresh(origin As String, image As String) As Boolean
        If Not File.Exists(image) Then Return True
        If VersionOf(origin).CompareTo(VersionOf(image)) > 0 Then Return True
        Dim sourceDirectory As String = Path.GetDirectoryName(origin)
        If Not IsSharedRuntimeLayout(sourceDirectory, origin) Then Return False
        Try
            Dim imageDirectory As String = Path.GetDirectoryName(image)
            Dim stem As String = Path.GetFileNameWithoutExtension(origin)
            Dim originAppDir As String = Path.Combine(sourceDirectory, AppFolderName)
            Dim imageAppDir As String = Path.Combine(imageDirectory, AppFolderName)
            Dim originAppDll As String = Path.Combine(originAppDir, stem & ".dll")
            Dim imageAppDll As String = Path.Combine(imageAppDir, stem & ".dll")
            Dim originDepsPath As String = Path.Combine(originAppDir, stem & ".deps.json")
            Dim imageDepsPath As String = Path.Combine(imageAppDir, stem & ".deps.json")
            Dim imageRuntimeConfig As String = Path.Combine(imageAppDir, stem & ".runtimeconfig.json")
            If Not File.Exists(imageAppDll) OrElse Not File.Exists(imageDepsPath) OrElse Not File.Exists(imageRuntimeConfig) Then Return True
            If File.Exists(originAppDll) AndAlso VersionOf(originAppDll).CompareTo(VersionOf(imageAppDll)) > 0 Then Return True
            Dim imageDotNetDir As String = Path.Combine(imageDirectory, DotNetFolderName)
            If Not HasHostFxr(imageDotNetDir) Then Return True
            If Not HasAnyFile(Path.Combine(imageDotNetDir, "shared\Microsoft.NETCore.App")) Then Return True
            If Not HasAnyFile(Path.Combine(imageDotNetDir, "shared\Microsoft.WindowsDesktop.App")) Then Return True
            If Not File.Exists(originDepsPath) Then Return True
            Dim manifest As SharedRuntimeManifest = ReadSharedRuntimeManifest(originDepsPath, stem)
            For Each relative As String In manifest.RootNativeFiles
                Dim source As String = Path.GetFullPath(relative, sourceDirectory)
                Dim target As String = Path.GetFullPath(relative, imageDirectory)
                If Not Within(source, sourceDirectory) OrElse Not Within(target, imageDirectory) Then Return True
                If File.Exists(source) AndAlso Not File.Exists(target) Then Return True
            Next
            Return False
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is ArgumentException
            Return True
        End Try
    End Function

    Private Shared Function VersionOf(exe As String) As Version
        Dim info As FileVersionInfo = FileVersionInfo.GetVersionInfo(exe)
        Return New Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart)
    End Function

    Private Shared Sub CopyImage(origin As String, image As String, startupFiles As IEnumerable(Of String))
        Dim directory As String = StageImage(origin, image, startupFiles)
        Try
            InstallImage(directory, Path.GetDirectoryName(image))
        Finally
            CleanupImageFolder(directory)
        End Try
    End Sub

    Friend Shared Function StageImage(origin As String, image As String, startupFiles As IEnumerable(Of String)) As String
        Dim sourceDirectory As String = Path.GetDirectoryName(origin)
        Dim staged As String = Path.GetDirectoryName(image) & "." & Guid.NewGuid().ToString("N") & ".new"
        Directory.CreateDirectory(staged)
        Try
            Dim stagedTargets As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            CopyStagedFile(origin, Path.Combine(staged, Path.GetFileName(image)), stagedTargets)
            If IsSharedRuntimeLayout(sourceDirectory, origin) Then
                StageSharedRuntime(sourceDirectory, staged, origin, stagedTargets)
            End If
            If startupFiles IsNot Nothing Then
                For Each relative As String In startupFiles
                    If String.IsNullOrWhiteSpace(relative) OrElse Path.IsPathRooted(relative) Then Throw New ArgumentException("Startup files must be relative to the program exe.")
                    Dim source As String = Path.GetFullPath(relative, sourceDirectory)
                    Dim target As String = Path.GetFullPath(relative, staged)
                    If Not Within(source, sourceDirectory) OrElse Not Within(target, staged) Then Throw New ArgumentException("A startup file is outside the program folder.")
                    If Not File.Exists(source) Then Throw New FileNotFoundException("A startup file could not be found.", source)
                    CopyStagedFile(source, target, stagedTargets)
                Next
            End If
            Return staged
        Catch
            CleanupImageFolder(staged)
            Throw
        End Try
    End Function

    Private Shared Function IsSharedRuntimeLayout(sourceDirectory As String, origin As String) As Boolean
        If String.IsNullOrWhiteSpace(sourceDirectory) OrElse String.IsNullOrWhiteSpace(origin) Then Return False
        Dim stem As String = Path.GetFileNameWithoutExtension(origin)
        If String.IsNullOrWhiteSpace(stem) Then Return False
        Dim appDirectory As String = Path.Combine(sourceDirectory, AppFolderName)
        Dim hasAppDll As Boolean = File.Exists(Path.Combine(appDirectory, stem & ".dll"))
        Dim hasDeps As Boolean = File.Exists(Path.Combine(appDirectory, stem & ".deps.json"))
        Dim hasRuntimeConfig As Boolean = File.Exists(Path.Combine(appDirectory, stem & ".runtimeconfig.json"))
        If hasAppDll AndAlso (hasRuntimeConfig OrElse hasDeps) Then Return True
        Return Directory.Exists(Path.Combine(sourceDirectory, DotNetFolderName)) AndAlso
            (hasAppDll OrElse hasDeps OrElse hasRuntimeConfig)
    End Function

    Private Shared Function HasHostFxr(dotnetDirectory As String) As Boolean
        Dim fxrRoot As String = Path.Combine(dotnetDirectory, "host\fxr")
        If Not Directory.Exists(fxrRoot) Then Return False
        For Each versionDir As String In Directory.EnumerateDirectories(fxrRoot)
            If File.Exists(Path.Combine(versionDir, HostFxrFileName)) Then Return True
        Next
        Return False
    End Function

    Private Shared Function HasAnyFile(folder As String) As Boolean
        If Not Directory.Exists(folder) Then Return False
        Return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any()
    End Function

    Private Shared Function IsCompatibleWindowsX64Rid(rid As String) As Boolean
        If String.IsNullOrWhiteSpace(rid) Then Return True
        Return String.Equals(rid, "win", StringComparison.OrdinalIgnoreCase) OrElse
            String.Equals(rid, "win-x64", StringComparison.OrdinalIgnoreCase) OrElse
            (rid.StartsWith("win", StringComparison.OrdinalIgnoreCase) AndAlso rid.EndsWith("-x64", StringComparison.OrdinalIgnoreCase))
    End Function

    Private Shared Function ValidateSafeRelativePath(relative As String) As String
        If String.IsNullOrWhiteSpace(relative) Then Throw New ArgumentException("A dependency manifest path is empty.")
        Dim normalized As String = relative.Replace("/"c, "\"c)
        If Path.IsPathRooted(normalized) OrElse normalized.StartsWith("\", StringComparison.Ordinal) Then
            Throw New ArgumentException("A dependency manifest path must be relative.")
        End If
        Dim invalidChars As Char() = Path.GetInvalidFileNameChars()
        For Each segment As String In normalized.Split("\"c)
            If segment.Length = 0 OrElse segment = "." OrElse segment = ".." OrElse segment.IndexOfAny(invalidChars) >= 0 Then
                Throw New ArgumentException("A dependency manifest path is outside the program folder.")
            End If
        Next
        Return normalized
    End Function

    Private Shared Function ValidateSingleSegment(segment As String) As String
        If String.IsNullOrWhiteSpace(segment) OrElse segment = "." OrElse segment = ".." OrElse
           segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 Then
            Throw New ArgumentException("A dependency manifest locale is outside the program folder.")
        End If
        Return segment
    End Function

    Private Shared Function ReadStringProperty(element As JsonElement, name As String) As String
        Dim value As JsonElement
        If element.ValueKind = JsonValueKind.Object AndAlso element.TryGetProperty(name, value) AndAlso value.ValueKind = JsonValueKind.String Then
            Return value.GetString()
        End If
        Return Nothing
    End Function

    Private Shared Function ResolveAssetRelative(key As String, entry As JsonElement, preserveFolderWhenNoLocalPath As Boolean) As String
        Dim localPath As String = ReadStringProperty(entry, "localPath")
        If Not String.IsNullOrWhiteSpace(localPath) Then
            Dim candidate As String = localPath.Replace("/"c, "\"c)
            If String.Equals(Path.GetFileName(candidate), "_._", StringComparison.OrdinalIgnoreCase) Then Return Nothing
            Return ValidateSafeRelativePath(candidate)
        End If
        Dim normalized As String = key.Replace("/"c, "\"c)
        Dim fileName As String = Path.GetFileName(normalized)
        If String.IsNullOrEmpty(fileName) OrElse String.Equals(fileName, "_._", StringComparison.OrdinalIgnoreCase) Then Return Nothing
        Return ValidateSafeRelativePath(If(preserveFolderWhenNoLocalPath, normalized, fileName))
    End Function

    Private Shared Sub AddResourceAsset(manifest As SharedRuntimeManifest, key As String, entry As JsonElement)
        Dim locale As String = ReadStringProperty(entry, "locale")
        If Not String.IsNullOrWhiteSpace(locale) Then
            Dim safeLocale As String = ValidateSingleSegment(locale.Trim())
            Dim fileName As String = Path.GetFileName(key.Replace("/"c, "\"c))
            If String.IsNullOrEmpty(fileName) OrElse String.Equals(fileName, "_._", StringComparison.OrdinalIgnoreCase) Then Return
            manifest.AppFiles.Add(ValidateSafeRelativePath(Path.Combine(safeLocale, fileName)))
            Return
        End If
        Dim resolved As String = ResolveAssetRelative(key, entry, preserveFolderWhenNoLocalPath:=True)
        If resolved IsNot Nothing Then manifest.AppFiles.Add(resolved)
    End Sub

    Private Shared Function ReadSharedRuntimeManifest(depsPath As String, stem As String) As SharedRuntimeManifest
        Dim manifest As New SharedRuntimeManifest()
        manifest.AppFiles.Add(stem & ".dll")
        manifest.AppFiles.Add(stem & ".deps.json")
        manifest.AppFiles.Add(stem & ".runtimeconfig.json")
        Try
            Using document As JsonDocument = JsonDocument.Parse(File.ReadAllText(depsPath))
                If document.RootElement.ValueKind <> JsonValueKind.Object Then
                    Throw New InvalidDataException("The application dependency manifest is invalid.")
                End If
                Dim targets As JsonElement
                If Not document.RootElement.TryGetProperty("targets", targets) OrElse targets.ValueKind <> JsonValueKind.Object Then
                    Return manifest
                End If
                For Each targetProp As JsonProperty In targets.EnumerateObject()
                    If targetProp.Value.ValueKind <> JsonValueKind.Object Then Continue For
                    For Each libProp As JsonProperty In targetProp.Value.EnumerateObject()
                        If libProp.Value.ValueKind <> JsonValueKind.Object Then Continue For
                        Dim section As JsonElement
                        If libProp.Value.TryGetProperty("runtime", section) AndAlso section.ValueKind = JsonValueKind.Object Then
                            For Each assetProp As JsonProperty In section.EnumerateObject()
                                Dim resolved As String = ResolveAssetRelative(assetProp.Name, assetProp.Value, preserveFolderWhenNoLocalPath:=False)
                                If resolved IsNot Nothing Then manifest.AppFiles.Add(resolved)
                            Next
                        End If
                        If libProp.Value.TryGetProperty("resources", section) AndAlso section.ValueKind = JsonValueKind.Object Then
                            For Each assetProp As JsonProperty In section.EnumerateObject()
                                AddResourceAsset(manifest, assetProp.Name, assetProp.Value)
                            Next
                        End If
                        If libProp.Value.TryGetProperty("native", section) AndAlso section.ValueKind = JsonValueKind.Object Then
                            For Each assetProp As JsonProperty In section.EnumerateObject()
                                Dim resolved As String = ResolveAssetRelative(assetProp.Name, assetProp.Value, preserveFolderWhenNoLocalPath:=False)
                                If resolved IsNot Nothing Then manifest.RootNativeFiles.Add(resolved)
                            Next
                        End If
                        If libProp.Value.TryGetProperty("runtimeTargets", section) AndAlso section.ValueKind = JsonValueKind.Object Then
                            For Each assetProp As JsonProperty In section.EnumerateObject()
                                If assetProp.Value.ValueKind <> JsonValueKind.Object Then Continue For
                                Dim rid As String = ReadStringProperty(assetProp.Value, "rid")
                                If Not IsCompatibleWindowsX64Rid(rid) Then Continue For
                                Dim assetType As String = ReadStringProperty(assetProp.Value, "assetType")
                                If String.Equals(assetType, "native", StringComparison.OrdinalIgnoreCase) Then
                                    Dim resolved As String = ResolveAssetRelative(assetProp.Name, assetProp.Value, preserveFolderWhenNoLocalPath:=False)
                                    If resolved IsNot Nothing Then manifest.RootNativeFiles.Add(resolved)
                                ElseIf String.Equals(assetType, "runtime", StringComparison.OrdinalIgnoreCase) Then
                                    Dim resolved As String = ResolveAssetRelative(assetProp.Name, assetProp.Value, preserveFolderWhenNoLocalPath:=False)
                                    If resolved IsNot Nothing Then manifest.AppFiles.Add(resolved)
                                ElseIf String.Equals(assetType, "resources", StringComparison.OrdinalIgnoreCase) Then
                                    AddResourceAsset(manifest, assetProp.Name, assetProp.Value)
                                End If
                            Next
                        End If
                    Next
                Next
            End Using
        Catch ex As JsonException
            Throw New InvalidDataException("The application dependency manifest could not be read.", ex)
        End Try
        Return manifest
    End Function

    Private Shared Sub StageSharedRuntime(sourceDirectory As String, staged As String, origin As String,
                                          stagedTargets As HashSet(Of String))
        Dim stem As String = Path.GetFileNameWithoutExtension(origin)
        Dim sourceAppDir As String = Path.Combine(sourceDirectory, AppFolderName)
        Dim sourceDotNetDir As String = Path.Combine(sourceDirectory, DotNetFolderName)
        If Not Directory.Exists(sourceAppDir) Then Throw New DirectoryNotFoundException("The shared runtime app folder is missing.")
        If (File.GetAttributes(sourceAppDir) And FileAttributes.ReparsePoint) <> 0 Then Throw New IOException("The shared runtime app folder is a link.")
        If Not Directory.Exists(sourceDotNetDir) Then Throw New DirectoryNotFoundException("The shared runtime dotnet folder is missing.")
        If (File.GetAttributes(sourceDotNetDir) And FileAttributes.ReparsePoint) <> 0 Then Throw New IOException("The shared runtime dotnet folder is a link.")

        Dim coreFiles As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            stem & ".dll",
            stem & ".deps.json",
            stem & ".runtimeconfig.json"
        }
        For Each core As String In coreFiles
            Dim corePath As String = Path.Combine(sourceAppDir, core)
            If Not File.Exists(corePath) Then Throw New FileNotFoundException("A required shared runtime application file is missing.", corePath)
        Next
        If Not HasHostFxr(sourceDotNetDir) Then Throw New IOException("The shared runtime hostfxr.dll is missing.")
        If Not HasAnyFile(Path.Combine(sourceDotNetDir, "shared\Microsoft.NETCore.App")) OrElse
           Not HasAnyFile(Path.Combine(sourceDotNetDir, "shared\Microsoft.WindowsDesktop.App")) Then
            Throw New IOException("The shared runtime framework folders are incomplete.")
        End If

        Dim depsPath As String = Path.Combine(sourceAppDir, stem & ".deps.json")
        Dim manifest As SharedRuntimeManifest = ReadSharedRuntimeManifest(depsPath, stem)
        Dim stagedAppDir As String = Path.Combine(staged, AppFolderName)
        Dim stagedDotNetDir As String = Path.Combine(staged, DotNetFolderName)

        For Each relative As String In manifest.AppFiles
            Dim source As String = Path.GetFullPath(relative, sourceAppDir)
            Dim target As String = Path.GetFullPath(relative, stagedAppDir)
            If Not Within(source, sourceAppDir) OrElse Not Within(target, stagedAppDir) Then
                Throw New ArgumentException("An application dependency file is outside the app folder.")
            End If
            If File.Exists(source) Then
                CopyStagedFile(source, target, stagedTargets)
            ElseIf coreFiles.Contains(relative) Then
                Throw New FileNotFoundException("A required shared runtime application file is missing.", source)
            End If
        Next

        For Each relative As String In manifest.RootNativeFiles
            Dim rootSource As String = Path.GetFullPath(relative, sourceDirectory)
            Dim rootTarget As String = Path.GetFullPath(relative, staged)
            If Not Within(rootSource, sourceDirectory) OrElse Not Within(rootTarget, staged) Then
                Throw New ArgumentException("A native dependency file is outside the program folder.")
            End If
            If File.Exists(rootSource) Then
                CopyStagedFile(rootSource, rootTarget, stagedTargets)
            Else
                Dim appSource As String = Path.GetFullPath(relative, sourceAppDir)
                Dim appTarget As String = Path.GetFullPath(relative, stagedAppDir)
                If Not Within(appSource, sourceAppDir) OrElse Not Within(appTarget, stagedAppDir) Then
                    Throw New ArgumentException("A native dependency file is outside the app folder.")
                End If
                If File.Exists(appSource) Then CopyStagedFile(appSource, appTarget, stagedTargets)
            End If
        Next

        For Each subtree As String In SharedDotNetSubtrees
            Dim srcSubtree As String = Path.GetFullPath(subtree, sourceDotNetDir)
            Dim dstSubtree As String = Path.GetFullPath(subtree, stagedDotNetDir)
            CopyDirectoryTree(srcSubtree, dstSubtree, sourceDotNetDir, stagedDotNetDir, stagedTargets)
        Next
    End Sub

    Private Shared Sub CopyDirectoryTree(sourceDir As String, targetDir As String, sourceRoot As String,
                                         targetRoot As String, stagedTargets As HashSet(Of String))
        If Not Within(sourceDir, sourceRoot) OrElse Not Within(targetDir, targetRoot) Then
            Throw New ArgumentException("A shared runtime path is outside the dotnet folder.")
        End If
        If (File.GetAttributes(sourceDir) And FileAttributes.ReparsePoint) <> 0 Then
            Throw New IOException("The shared runtime folder contains a link.")
        End If
        Directory.CreateDirectory(targetDir)
        For Each filePath As String In Directory.EnumerateFiles(sourceDir)
            Dim fullSource As String = Path.GetFullPath(filePath)
            Dim fullTarget As String = Path.GetFullPath(Path.GetFileName(fullSource), targetDir)
            If Not Within(fullSource, sourceRoot) OrElse Not Within(fullTarget, targetRoot) Then
                Throw New ArgumentException("A shared runtime file is outside the dotnet folder.")
            End If
            CopyStagedFile(fullSource, fullTarget, stagedTargets)
        Next
        For Each subDir As String In Directory.EnumerateDirectories(sourceDir)
            Dim fullSubSource As String = Path.GetFullPath(subDir)
            Dim fullSubTarget As String = Path.GetFullPath(Path.GetFileName(fullSubSource), targetDir)
            CopyDirectoryTree(fullSubSource, fullSubTarget, sourceRoot, targetRoot, stagedTargets)
        Next
    End Sub

    Private Shared Sub CopyStagedFile(source As String, target As String, stagedTargets As HashSet(Of String))
        If (File.GetAttributes(source) And FileAttributes.ReparsePoint) <> 0 Then
            Throw New IOException("A staged file is a link.")
        End If
        Dim fullTarget As String = Path.GetFullPath(target)
        If Not stagedTargets.Add(fullTarget) Then Return
        Directory.CreateDirectory(Path.GetDirectoryName(fullTarget))
        File.Copy(source, fullTarget)
    End Sub

    Private Shared Function Within(pathValue As String, folder As String) As Boolean
        Dim prefix As String = Path.GetFullPath(folder)
        If Not prefix.EndsWith(Path.DirectorySeparatorChar) Then prefix &= Path.DirectorySeparatorChar
        Return Path.GetFullPath(pathValue).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
    End Function

    Private Shared Sub InstallImage(staged As String, destination As String)
        Dim backup As String = destination & "." & Guid.NewGuid().ToString("N") & ".old"
        If Directory.Exists(destination) Then
            If (File.GetAttributes(destination) And FileAttributes.ReparsePoint) <> 0 Then Throw New IOException("The service image folder is a link.")
            Directory.Move(destination, backup)
        End If
        Try
            Directory.Move(staged, destination)
        Catch
            If Directory.Exists(backup) Then Directory.Move(backup, destination)
            Throw
        End Try
        CleanupImageFolder(backup)
    End Sub

    Private Shared Sub DeleteImageFolder(folder As String)
        If Not Directory.Exists(folder) Then Return
        If (File.GetAttributes(folder) And FileAttributes.ReparsePoint) <> 0 Then Throw New IOException("The service image folder is a link.")
        Directory.Delete(folder, recursive:=True)
    End Sub

    Private Shared Sub CleanupImageFolder(folder As String)
        Try
            DeleteImageFolder(folder)
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            AppFileLogger.WriteLine("Scheduled service: image staging cleanup failed (" & ex.GetType().Name & ")")
        End Try
    End Sub

    Private Shared Function BusyRecord() As ScheduledServiceResult
        Return New ScheduledServiceResult(32, "The service record could not be saved. Check the service status and retry.")
    End Function

    Private Shared Function IsManagementError(ex As Exception) As Boolean
        Return TypeOf ex Is Win32Exception OrElse TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
            TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException OrElse TypeOf ex Is IdentityNotMappedException
    End Function

    Private Shared Function Failure(ex As Exception, message As String) As ScheduledServiceResult
        Dim native As Win32Exception = TryCast(ex, Win32Exception)
        Dim code As Integer = If(native Is Nothing, 13, native.NativeErrorCode)
        AppFileLogger.WriteLine("Scheduled service: management action failed (" & ex.GetType().Name & ", " & code.ToString() & ")" & If(native Is Nothing, "", " - " & native.Message))
        Return New ScheduledServiceResult(code, message)
    End Function
End Class
