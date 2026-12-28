Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.ComponentModel
Imports System.Diagnostics
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Security.Principal

''' <summary>Host-neutral management of the person's optional scheduled-operations service. Install the host and
''' product id first. Call mutations only in response to the person's own action, outside the UI thread;
''' call RefreshImage on a normal program start. The program routes the two helper switches before its mutex/UI.
''' Before registration is confirmed, the host explains the full-account-rights policy, including writable list/image
''' and later promotion. Maintenance explains that rights are determined at service logon (rule 31, 0.3).</summary>
Public NotInheritable Class ScheduledServiceRegistration
    Public Const RegisterSwitch As String = ScheduledServiceArguments.RegisterSwitch
    Public Const PasswordSwitch As String = ScheduledServiceArguments.PasswordSwitch
    Private Const ServiceFolderName As String = "ScheduledService"
    Private Const NoPackage As Integer = 15700
    Private Const InvalidData As Integer = 13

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
    ''' A published single-file host passes nothing.</param>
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
    ''' A stopped service is started with the new image when the component is offered.</summary>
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
        Return VersionOf(origin).CompareTo(VersionOf(image)) > 0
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
            File.Copy(origin, Path.Combine(staged, Path.GetFileName(image)))
            If startupFiles IsNot Nothing Then
                For Each relative As String In startupFiles
                    If String.IsNullOrWhiteSpace(relative) OrElse Path.IsPathRooted(relative) Then Throw New ArgumentException("Startup files must be relative to the program exe.")
                    Dim source As String = Path.GetFullPath(relative, sourceDirectory)
                    Dim target As String = Path.GetFullPath(relative, staged)
                    If Not Within(source, sourceDirectory) OrElse Not Within(target, staged) Then Throw New ArgumentException("A startup file is outside the program folder.")
                    Directory.CreateDirectory(Path.GetDirectoryName(target))
                    File.Copy(source, target)
                Next
            End If
            Return staged
        Catch
            CleanupImageFolder(staged)
            Throw
        End Try
    End Function

    Private Shared Function Within(pathValue As String, folder As String) As Boolean
        Return pathValue.StartsWith(Path.TrimEndingDirectorySeparator(folder) & Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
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
