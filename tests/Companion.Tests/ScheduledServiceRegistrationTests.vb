Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Security.AccessControl
Imports System.Security.Principal
Imports System.Text.Json
Imports Xunit

Public Class ScheduledServiceRegistrationTests
    Private Const PersonSid As String = "S-1-5-21-1-2-3-1001"

    Private Shared Function Request(verb As String) As ScheduledServiceArguments
        Return New ScheduledServiceArguments With {.Verb = verb, .Sid = PersonSid, .Account = "MY PC\Anna Smith",
            .Image = "C:\Users\Anna Smith\AppData\Local\SZA\Test\ScheduledService\Test.exe",
            .Store = "C:\Users\Anna Smith\SZA\Scheduled Operations",
            .ResultPath = "C:\Users\Anna Smith\Temp\scheduled-service-result-00000000000000000000000000000001.json"}
    End Function

    <Theory>
    <InlineData("--scheduled-service-register")>
    <InlineData("--scheduled-service-password")>
    Public Sub Helper_arguments_round_trip_without_a_password(verb As String)
        Dim expected As ScheduledServiceArguments = Request(verb)
        Dim args As String() = expected.ToArguments()
        Assert.Equal(11, args.Length)
        Assert.DoesNotContain("--password", args)
        Dim actual As ScheduledServiceArguments = Nothing
        Assert.True(ScheduledServiceArguments.TryParse(args, actual))
        Assert.Equal(expected.Verb, actual.Verb)
        Assert.Equal(expected.Sid, actual.Sid)
        Assert.Equal(expected.Account, actual.Account)
        Assert.Equal(expected.Image, actual.Image)
        Assert.Equal(expected.Store, actual.Store)
        Assert.Equal(expected.ResultPath, actual.ResultPath)
        expected.Store = Nothing
        Assert.True(ScheduledServiceArguments.TryParse(expected.ToArguments(), actual))
        Assert.Null(actual.Store)
    End Sub

    <Fact>
    Public Sub Helper_refuses_unknown_duplicate_incomplete_and_nonperson_arguments()
        Dim requestData As ScheduledServiceArguments = Request(ScheduledServiceRegistration.RegisterSwitch)
        Dim parsed As ScheduledServiceArguments = Nothing
        Assert.False(ScheduledServiceArguments.TryParse(requestData.ToArguments().Concat({"--password", "example"}).ToArray(), parsed))
        Assert.False(ScheduledServiceArguments.TryParse(requestData.ToArguments().Concat({"--sid", PersonSid}).ToArray(), parsed))
        Assert.False(ScheduledServiceArguments.TryParse(requestData.ToArguments().SkipLast(1).ToArray(), parsed))
        requestData.Sid = "S-1-5-18"
        Assert.False(ScheduledServiceArguments.TryParse(requestData.ToArguments(), parsed))
        requestData.Sid = PersonSid
        requestData.Image = "relative.exe"
        Assert.False(ScheduledServiceArguments.TryParse(requestData.ToArguments(), parsed))
        requestData = Request(ScheduledServiceRegistration.RegisterSwitch)
        requestData.ResultPath = "C:\Windows\a.json"
        Assert.False(ScheduledServiceArguments.TryParse(requestData.ToArguments(), parsed))
    End Sub

    <Fact>
    Public Sub The_SCM_image_command_quotes_paths_and_a_terminal_backslash()
        Assert.Equal("""C:\Program Files\Test.exe"" --scheduled-service --store ""C:\My List""",
                     ScheduledServiceArguments.ImageCommand("C:\Program Files\Test.exe", "C:\My List"))
        Assert.Equal("""C:\Test.exe"" --scheduled-service", ScheduledServiceArguments.ImageCommand("C:\Test.exe", Nothing))
        Assert.Equal("""C:\\""", ScheduledServiceArguments.Quote("C:\"))
    End Sub

    <Fact>
    Public Sub Result_file_round_trips_and_refuses_an_exit_mismatch_or_malformed_data()
        Using tree As New ScratchTree()
            Dim pathValue As String = Path.Combine(tree.Dir("result"), "answer.json")
            ScheduledServiceArguments.WriteResult(pathValue, New ScheduledServiceResult(1069, "Password rejected"))
            Using document As JsonDocument = JsonDocument.Parse(File.ReadAllText(pathValue))
                Assert.Equal(1069, document.RootElement.GetProperty("exitCode").GetInt32())
                Assert.Equal("Password rejected", document.RootElement.GetProperty("message").GetString())
                Assert.Equal(2, document.RootElement.EnumerateObject().Count())
            End Using
            Dim result As ScheduledServiceResult = ScheduledServiceArguments.ReadResult(pathValue, 1069)
            Assert.Equal(1069, result.ExitCode)
            Assert.Equal("Password rejected", result.Message)
            Assert.False(ScheduledServiceArguments.ReadResult(pathValue, 0).Success)
            Assert.Throws(Of IOException)(Sub() ScheduledServiceArguments.WriteResult(pathValue, New ScheduledServiceResult(0, "")))
            File.WriteAllText(pathValue, "{""exitCode"":0}")
            Assert.False(ScheduledServiceArguments.ReadResult(pathValue, 0).Success)
            File.Delete(pathValue)
            Assert.False(ScheduledServiceArguments.ReadResult(pathValue, 0).Success)
        End Using
    End Sub

    <Fact>
    Public Sub The_new_DACL_grant_keeps_the_default_and_only_adds_the_requested_rights()
        Dim sid As New SecurityIdentifier(PersonSid)
        Dim descriptor As New RawSecurityDescriptor("D:(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;SY)(A;;CCLCSWLOCRRC;;;IU)")
        Dim defaultSystem As GenericAce = descriptor.DiscretionaryAcl(0)
        Dim defaultInteractive As GenericAce = descriptor.DiscretionaryAcl(1)
        Assert.Equal("(A;;CCRPWPLCLOCRSD;;;" & PersonSid & ")", ScheduledServiceScm.GrantSddl(sid))
        ScheduledServiceScm.AddGrant(descriptor, sid)
        Assert.Equal(3, descriptor.DiscretionaryAcl.Count)
        Assert.Equal(defaultSystem, descriptor.DiscretionaryAcl(0))
        Assert.Equal(defaultInteractive, descriptor.DiscretionaryAcl(1))
        Dim grant As CommonAce = DirectCast(descriptor.DiscretionaryAcl(2), CommonAce)
        Assert.Equal(sid, grant.SecurityIdentifier)
        Assert.Equal(&H101B5, grant.AccessMask)
        Assert.Equal(0, grant.AccessMask And &HC0002)
        Assert.True(ScheduledServiceScm.HasExpectedGrant(descriptor, sid))
        Dim binaryForm(descriptor.BinaryLength - 1) As Byte
        descriptor.GetBinaryForm(binaryForm, 0)
        Dim readBack As New RawSecurityDescriptor(binaryForm, 0)
        Assert.True(ScheduledServiceScm.SameAcl(descriptor.DiscretionaryAcl, readBack.DiscretionaryAcl))
        grant.AccessMask = grant.AccessMask Or &H2
        Assert.False(ScheduledServiceScm.HasExpectedGrant(descriptor, sid))
        Assert.False(ScheduledServiceScm.SameAcl(descriptor.DiscretionaryAcl, readBack.DiscretionaryAcl))
    End Sub

    <Fact>
    Public Sub Registration_refuses_Store_non_x64_off_existing_and_unknown_SCM_state()
        Dim record As New ScheduledServiceRecord With {.Product = "Other.Product", .ServiceName = "OtherScheduled"}
        Dim gone As New ScheduledServiceStatus With {.State = ScheduledServiceRunState.Gone, .QueryError = 1060}
        Dim running As New ScheduledServiceStatus With {.State = ScheduledServiceRunState.Running}
        Assert.False(ScheduledServiceArguments.Preflight(True, True, True, Nothing, gone).Success)
        Assert.False(ScheduledServiceArguments.Preflight(False, False, True, Nothing, gone).Success)
        Assert.False(ScheduledServiceArguments.Preflight(False, True, False, Nothing, gone).Success)
        Dim refusal As ScheduledServiceResult = ScheduledServiceArguments.Preflight(False, True, True, record, running)
        Assert.False(refusal.Success)
        Assert.Contains("Other.Product", refusal.Message)
        Dim denied As New ScheduledServiceStatus With {.State = ScheduledServiceRunState.Gone, .QueryError = 5}
        Assert.False(ScheduledServiceArguments.Preflight(False, True, True, record, denied).Success)
        Assert.True(ScheduledServiceArguments.Preflight(False, True, True, record, gone).Success)
    End Sub

    <Theory>
    <InlineData(PersonSid, PersonSid, True)>
    <InlineData("S-1-5-21-1-2-3-500", "S-1-5-21-1-2-3-500", True)>
    <InlineData("S-1-5-21-1-2-3-1002", PersonSid, False)>
    <InlineData("S-1-5-18", "S-1-5-18", False)>
    <InlineData("S-1-5-19", "S-1-5-19", False)>
    <InlineData("S-1-5-20", "S-1-5-20", False)>
    <InlineData(Nothing, PersonSid, False)>
    Public Sub Password_verification_requires_the_original_persons_SID(actual As String, owner As String, expected As Boolean)
        Dim actualSid As SecurityIdentifier = If(actual Is Nothing, Nothing, New SecurityIdentifier(actual))
        Assert.Equal(expected, ScheduledServiceCredentials.MatchesPersonSid(actualSid, New SecurityIdentifier(owner)))
    End Sub

    <Theory>
    <InlineData(CInt(ScheduledServiceRunState.Running), 0, 0, ScheduledServicePageState.Running)>
    <InlineData(CInt(ScheduledServiceRunState.StartPending), 0, 0, ScheduledServicePageState.Starting)>
    <InlineData(CInt(ScheduledServiceRunState.StopPending), 0, 0, ScheduledServicePageState.Stopping)>
    <InlineData(CInt(ScheduledServiceRunState.Stopped), 0, 0, ScheduledServicePageState.Stopped)>
    <InlineData(CInt(ScheduledServiceRunState.Stopped), 0, 1069, ScheduledServicePageState.CannotLogOn)>
    <InlineData(CInt(ScheduledServiceRunState.Gone), 1060, 0, ScheduledServicePageState.Gone)>
    <InlineData(CInt(ScheduledServiceRunState.Gone), 5, 0, ScheduledServicePageState.Unknown)>
    Public Sub Status_preserves_SCM_state_and_distinguishes_another_product(run As Integer, queryError As Integer,
                                                                         win32ExitCode As Integer, expected As ScheduledServicePageState)
        Dim record As New ScheduledServiceRecord With {.Product = "Test.Product", .ServiceName = "TestScheduled"}
        Dim status As New ScheduledServiceStatus With {.State = CType(run, ScheduledServiceRunState), .QueryError = queryError, .Win32ExitCode = CUInt(win32ExitCode)}
        Dim own As ScheduledServiceInfo = ScheduledServiceArguments.PageStatus(record, status, record.Product)
        Assert.Equal(expected, own.State)
        Assert.Equal(If(queryError <> 0, queryError, win32ExitCode), own.ErrorCode)
        Dim other As ScheduledServiceInfo = ScheduledServiceArguments.PageStatus(record, status, "Other.Product")
        Assert.Equal(If(expected = ScheduledServicePageState.Gone, expected, ScheduledServicePageState.OtherProgram), other.State)
        Assert.Equal(expected, other.ServiceState)
        Assert.Equal(record.Product, other.Product)
    End Sub

    <Fact>
    Public Sub A_refused_logon_in_the_system_log_marks_a_stopped_service_only()
        Dim record As New ScheduledServiceRecord With {.Product = "Test.Product", .ServiceName = "TestScheduled"}
        Dim stopped As New ScheduledServiceStatus With {.State = ScheduledServiceRunState.Stopped}
        Dim running As New ScheduledServiceStatus With {.State = ScheduledServiceRunState.Running}
        Assert.Equal(ScheduledServicePageState.CannotLogOn,
                     ScheduledServiceArguments.PageStatus(record, stopped, record.Product, True).State)
        Assert.Equal(ScheduledServicePageState.Running,
                     ScheduledServiceArguments.PageStatus(record, running, record.Product, True).State)
        Dim query As String = ScheduledServiceLogonEvents.Query("TestScheduled", New DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc))
        Assert.Contains("@SystemTime>='2026-01-02T03:04:05.000Z'", query)
        Assert.Contains("Data[@Name='param1']='TestScheduled'", query)
        Assert.Null(ScheduledServiceLogonEvents.Query("a' or '1'='1", DateTime.UtcNow))
        ' The real log accepts the query; a service that never existed has no event.
        Assert.False(ScheduledServiceLogonEvents.PasswordRefused("NoSuchScheduled_00000000", DateTime.UtcNow.AddDays(-30)))
    End Sub

    <Fact>
    Public Sub Staging_copies_only_the_exe_and_named_payload_and_refuses_escape()
        Using tree As New ScratchTree()
            Dim sourceDir As String = tree.Dir("origin")
            Dim payloadDir As String = tree.Dir("origin", "subfolder")
            Dim origin As String = Path.Combine(sourceDir, "Test.exe")
            File.WriteAllText(origin, "exe")
            File.WriteAllText(Path.Combine(payloadDir, "dependency.dll"), "dependency")
            File.WriteAllText(Path.Combine(sourceDir, "personal.txt"), "unrelated")
            Dim image As String = Path.Combine(tree.Dir("program", "ScheduledService"), "Test.exe")
            Dim staged As String = ScheduledServiceRegistration.StageImage(origin, image, {"subfolder\dependency.dll"})
            Assert.Equal("exe", File.ReadAllText(Path.Combine(staged, "Test.exe")))
            Assert.Equal("dependency", File.ReadAllText(Path.Combine(staged, "subfolder", "dependency.dll")))
            Assert.False(File.Exists(Path.Combine(staged, "personal.txt")))
            Assert.Throws(Of ArgumentException)(Sub() ScheduledServiceRegistration.StageImage(origin, image, {"..\outside.dll"}))
            Assert.True(ScheduledServiceRegistration.NeedsRefresh(origin, image))
        End Using
    End Sub

    <Fact>
    Public Sub Refresh_uses_the_program_version_instead_of_the_file_timestamp()
        Using tree As New ScratchTree()
            Dim origin As String = Environment.ProcessPath
            Dim image As String = Path.Combine(tree.Dir("image"), "Test.exe")
            File.Copy(origin, image)
            File.SetLastWriteTimeUtc(image, DateTime.UtcNow.AddYears(-1))
            Assert.False(ScheduledServiceRegistration.NeedsRefresh(origin, image))
            File.Delete(image)
            Assert.True(ScheduledServiceRegistration.NeedsRefresh(origin, image))
        End Using
    End Sub

    Private Shared Function CreateSharedRuntimeOrigin(tree As ScratchTree, name As String, depsJson As String,
                                                      Optional includeDotNet As Boolean = True,
                                                      Optional includeHostFxr As Boolean = True,
                                                      Optional includeDeps As Boolean = True) As String
        Dim originDir As String = tree.Dir(name)
        Dim appDir As String = tree.Dir(name, "app")
        Dim origin As String = Path.Combine(originDir, "HostApp.exe")
        File.Copy(Environment.ProcessPath, origin)
        File.WriteAllText(Path.Combine(appDir, "HostApp.dll"), "host-dll")
        File.WriteAllText(Path.Combine(appDir, "HostApp.runtimeconfig.json"), "{}")
        If includeDeps Then File.WriteAllText(Path.Combine(appDir, "HostApp.deps.json"), depsJson)
        File.WriteAllText(Path.Combine(appDir, "DepLib.dll"), "dep-dll")
        File.WriteAllText(Path.Combine(appDir, "WinTarget.dll"), "win-target")
        File.WriteAllText(Path.Combine(appDir, "LinuxTarget.dll"), "linux-target")
        Dim ruDir As String = tree.Dir(name, "app", "ru")
        File.WriteAllText(Path.Combine(ruDir, "DepLib.resources.dll"), "ru-res")
        File.WriteAllText(Path.Combine(appDir, "OtherViewer.dll"), "other-viewer")
        File.WriteAllText(Path.Combine(appDir, "OtherViewer.deps.json"), "{}")
        File.WriteAllText(Path.Combine(originDir, "native-lib.dll"), "native-win-x64")
        File.WriteAllText(Path.Combine(originDir, "rt-native.dll"), "rt-native-win-x64")
        File.WriteAllText(Path.Combine(originDir, "linux-native.so"), "native-linux")
        File.WriteAllText(Path.Combine(originDir, "pdfium.dll"), "other-native")
        File.WriteAllText(Path.Combine(originDir, "extra.dat"), "extra-payload")
        File.WriteAllText(Path.Combine(originDir, "personal.txt"), "unrelated")
        If includeDotNet Then
            Dim fxrDir As String = tree.Dir(name, "dotnet", "host", "fxr", "10.0.1")
            If includeHostFxr Then File.WriteAllText(Path.Combine(fxrDir, "hostfxr.dll"), "fxr")
            Dim netCoreDir As String = tree.Dir(name, "dotnet", "shared", "Microsoft.NETCore.App", "10.0.1")
            File.WriteAllText(Path.Combine(netCoreDir, "coreclr.dll"), "coreclr")
            Dim desktopDir As String = tree.Dir(name, "dotnet", "shared", "Microsoft.WindowsDesktop.App", "10.0.1")
            File.WriteAllText(Path.Combine(desktopDir, "desktop.dll"), "desktop")
        End If
        Return origin
    End Function

    Private Const ValidSharedDepsJson As String =
        "{""targets"":{"".NETCoreApp,Version=v10.0/win-x64"":{" &
        """HostApp/1.0"":{""runtime"":{""HostApp.dll"":{}}}," &
        """DepLib/1.0"":{""runtime"":{""lib/net10.0/DepLib.dll"":{}},""resources"":{""lib/net10.0/ru/DepLib.resources.dll"":{""locale"":""ru""}}," &
        """native"":{""runtimes/win-x64/native/native-lib.dll"":{""localPath"":""native-lib.dll""}}}," &
        """RtPkg/1.0"":{""runtimeTargets"":{" &
        """runtimes/win-x64/lib/net10.0/WinTarget.dll"":{""rid"":""win-x64"",""assetType"":""runtime""}," &
        """runtimes/win-x64/native/rt-native.dll"":{""rid"":""win-x64"",""assetType"":""native""}," &
        """runtimes/linux-x64/lib/net10.0/LinuxTarget.dll"":{""rid"":""linux-x64"",""assetType"":""runtime""}," &
        """runtimes/linux-x64/native/linux-native.so"":{""rid"":""linux-x64"",""assetType"":""native""}}}}}}"

    <Fact>
    Public Sub Staging_copies_shared_runtime_app_deps_dotnet_and_root_native_without_sibling_apps()
        Using tree As New ScratchTree()
            Dim origin As String = CreateSharedRuntimeOrigin(tree, "shared-origin", ValidSharedDepsJson)
            Dim image As String = Path.Combine(tree.Dir("program", "ScheduledService"), "HostApp.exe")
            Dim staged As String = ScheduledServiceRegistration.StageImage(origin, image, {"native-lib.dll", "extra.dat"})
            Assert.True(File.Exists(Path.Combine(staged, "HostApp.exe")))
            Assert.Equal("host-dll", File.ReadAllText(Path.Combine(staged, "app", "HostApp.dll")))
            Assert.True(File.Exists(Path.Combine(staged, "app", "HostApp.deps.json")))
            Assert.True(File.Exists(Path.Combine(staged, "app", "HostApp.runtimeconfig.json")))
            Assert.Equal("dep-dll", File.ReadAllText(Path.Combine(staged, "app", "DepLib.dll")))
            Assert.Equal("ru-res", File.ReadAllText(Path.Combine(staged, "app", "ru", "DepLib.resources.dll")))
            Assert.Equal("win-target", File.ReadAllText(Path.Combine(staged, "app", "WinTarget.dll")))
            Assert.Equal("native-win-x64", File.ReadAllText(Path.Combine(staged, "native-lib.dll")))
            Assert.Equal("rt-native-win-x64", File.ReadAllText(Path.Combine(staged, "rt-native.dll")))
            Assert.Equal("fxr", File.ReadAllText(Path.Combine(staged, "dotnet", "host", "fxr", "10.0.1", "hostfxr.dll")))
            Assert.Equal("coreclr", File.ReadAllText(Path.Combine(staged, "dotnet", "shared", "Microsoft.NETCore.App", "10.0.1", "coreclr.dll")))
            Assert.Equal("desktop", File.ReadAllText(Path.Combine(staged, "dotnet", "shared", "Microsoft.WindowsDesktop.App", "10.0.1", "desktop.dll")))
            Assert.Equal("extra-payload", File.ReadAllText(Path.Combine(staged, "extra.dat")))
            Assert.False(File.Exists(Path.Combine(staged, "app", "LinuxTarget.dll")))
            Assert.False(File.Exists(Path.Combine(staged, "linux-native.so")))
            Assert.False(File.Exists(Path.Combine(staged, "app", "OtherViewer.dll")))
            Assert.False(File.Exists(Path.Combine(staged, "app", "OtherViewer.deps.json")))
            Assert.False(File.Exists(Path.Combine(staged, "pdfium.dll")))
            Assert.False(File.Exists(Path.Combine(staged, "personal.txt")))
        End Using
    End Sub

    <Fact>
    Public Sub Staging_refuses_incomplete_or_escaping_shared_runtime_layout()
        Using tree As New ScratchTree()
            Dim svcParent As String = tree.Dir("program")
            Dim image As String = Path.Combine(svcParent, "ScheduledService", "HostApp.exe")

            Dim noDotNet As String = CreateSharedRuntimeOrigin(tree, "no-dotnet", ValidSharedDepsJson, includeDotNet:=False)
            Assert.Throws(Of DirectoryNotFoundException)(Sub() ScheduledServiceRegistration.StageImage(noDotNet, image, Nothing))
            Assert.Empty(Directory.GetDirectories(svcParent, "*.new"))

            Dim noFxr As String = CreateSharedRuntimeOrigin(tree, "no-fxr", ValidSharedDepsJson, includeHostFxr:=False)
            Assert.Throws(Of IOException)(Sub() ScheduledServiceRegistration.StageImage(noFxr, image, Nothing))
            Assert.Empty(Directory.GetDirectories(svcParent, "*.new"))

            Dim noDeps As String = CreateSharedRuntimeOrigin(tree, "no-deps", ValidSharedDepsJson, includeDeps:=False)
            Assert.Throws(Of FileNotFoundException)(Sub() ScheduledServiceRegistration.StageImage(noDeps, image, Nothing))
            Assert.Empty(Directory.GetDirectories(svcParent, "*.new"))

            Dim badJson As String = CreateSharedRuntimeOrigin(tree, "bad-json", "{not-json")
            Assert.Throws(Of InvalidDataException)(Sub() ScheduledServiceRegistration.StageImage(badJson, image, Nothing))
            Assert.Empty(Directory.GetDirectories(svcParent, "*.new"))

            Dim escapeLocalPath As String = "{""targets"":{"".NETCoreApp,Version=v10.0/win-x64"":{""P/1"":{""native"":{""n.dll"":{""localPath"":""..\\outside.dll""}}}}}}"
            Dim escapeOrigin As String = CreateSharedRuntimeOrigin(tree, "escape-local", escapeLocalPath)
            Assert.Throws(Of ArgumentException)(Sub() ScheduledServiceRegistration.StageImage(escapeOrigin, image, Nothing))
            Assert.Empty(Directory.GetDirectories(svcParent, "*.new"))

            Dim escapeLocale As String = "{""targets"":{"".NETCoreApp,Version=v10.0/win-x64"":{""P/1"":{""resources"":{""lib/en/r.resources.dll"":{""locale"":""..\\escape""}}}}}}"
            Dim escapeLocaleOrigin As String = CreateSharedRuntimeOrigin(tree, "escape-locale", escapeLocale)
            Assert.Throws(Of ArgumentException)(Sub() ScheduledServiceRegistration.StageImage(escapeLocaleOrigin, image, Nothing))
            Assert.Empty(Directory.GetDirectories(svcParent, "*.new"))
        End Using
    End Sub

    <Fact>
    Public Sub Refresh_detects_missing_shared_runtime_files_at_the_same_version()
        Using tree As New ScratchTree()
            Dim origin As String = CreateSharedRuntimeOrigin(tree, "refresh-origin", ValidSharedDepsJson)
            Dim imageDir As String = Path.Combine(tree.Dir("program"), "ScheduledService")
            Dim image As String = Path.Combine(imageDir, "HostApp.exe")
            Dim staged As String = ScheduledServiceRegistration.StageImage(origin, image, Nothing)
            Directory.Move(staged, imageDir)
            Assert.False(ScheduledServiceRegistration.NeedsRefresh(origin, image))

            Dim nativePath As String = Path.Combine(imageDir, "native-lib.dll")
            File.Delete(nativePath)
            Assert.True(ScheduledServiceRegistration.NeedsRefresh(origin, image))
            File.WriteAllText(nativePath, "native-win-x64")
            Assert.False(ScheduledServiceRegistration.NeedsRefresh(origin, image))

            Dim fxrPath As String = Path.Combine(imageDir, "dotnet", "host", "fxr", "10.0.1", "hostfxr.dll")
            File.Delete(fxrPath)
            Assert.True(ScheduledServiceRegistration.NeedsRefresh(origin, image))
            File.WriteAllText(fxrPath, "fxr")
            Assert.False(ScheduledServiceRegistration.NeedsRefresh(origin, image))

            Dim cfgPath As String = Path.Combine(imageDir, "app", "HostApp.runtimeconfig.json")
            File.Delete(cfgPath)
            Assert.True(ScheduledServiceRegistration.NeedsRefresh(origin, image))
        End Using
    End Sub
End Class
