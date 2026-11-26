Option Strict On

Imports System.Collections.Generic
Imports System.Text.Json
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' The .fmscfg export contract (frozen - SPECIFICATION_QR_IMPORT_ANDROID.md). The
''' Android client is released against exactly this shape, so these tests guard the
''' hand-built JSON: required keys, ordered accessPaths (lan/ipv6/portforward), the
''' password-exclusion safeguard, and per-root readOnly. Built from in-memory status
''' - no worker, fully deterministic.
''' </summary>
Public Class ShareConfigBuilderTests

    Private Shared Function RunningStatus(Optional reach As WorkerReachability = Nothing) As WorkerStatus
        Return New WorkerStatus With {
            .Running = True,
            .ListenPort = 2222,
            .Username = "fms",
            .Password = "secret",
            .Fingerprint = "SHA256:8f6TQvCbXjDMOyu4A9JzKcWlEHmR5pNsGgVaU2wYqhk",
            .Roots = New List(Of ShareFolder) From {
                New ShareFolder With {.name = "Photos", .hostPath = "C:\__fms_test__" & Guid.NewGuid().ToString("N"), .readOnly = False}
            },
            .Reachability = If(reach, New WorkerReachability With {.LanAddress = "192.168.1.50"})
        }
    End Function

    <Fact>
    Public Sub Fingerprint_export_accepts_canonical_or_empty_and_refuses_malformed_values()
        Dim status As WorkerStatus = RunningStatus()
        Dim canonical As String = status.Fingerprint
        Dim result As ShareConfigResult = ShareConfigBuilder.Build(status, includeExternal:=False)
        Assert.NotNull(result)
        Using doc = JsonDocument.Parse(result.ConfigJson)
            Assert.Equal(canonical, doc.RootElement.GetProperty("hostKeyFingerprintSha256").GetString())
        End Using
        status.Fingerprint = ""
        result = ShareConfigBuilder.Build(status, includeExternal:=False)
        Assert.NotNull(result)
        Using doc = JsonDocument.Parse(result.ConfigJson)
            Assert.Equal("", doc.RootElement.GetProperty("hostKeyFingerprintSha256").GetString())
        End Using
        For Each invalid As String In {"SHA256:abc123", canonical & "=", "sha256:" & canonical.Substring(7)}
            status.Fingerprint = invalid
            Assert.Null(ShareConfigBuilder.Build(status, includeExternal:=False))
        Next
    End Sub

    <Fact>
    Public Sub Worker_protected_roots_cannot_be_exported_as_an_unlocked_config_or_public_qr()
        Dim status As WorkerStatus = RunningStatus()
        status.ResourcePinSupported = True
        status.Roots(0).pinProtected = True
        Assert.Null(ShareConfigBuilder.Build(status, includeExternal:=True))
    End Sub

    <Fact>
    Public Sub Build_ReturnsNothing_WhenNotServable()
        Assert.Null(ShareConfigBuilder.Build(Nothing, includeExternal:=True))
        Assert.Null(ShareConfigBuilder.Build(New WorkerStatus With {.Running = False}, includeExternal:=True))
        Assert.Null(ShareConfigBuilder.Build(New WorkerStatus With {.Running = True, .ListenPort = 0}, includeExternal:=True))
    End Sub

    <Fact>
    Public Sub Build_LanOnly_HasRequiredKeysAndQr()
        Dim res = ShareConfigBuilder.Build(RunningStatus(), includeExternal:=False, includePassword:=True)
        Assert.NotNull(res)
        Assert.Equal("192.168.1.50:2222", res.LanDisplay)
        Assert.False(res.HasExternal)
        Assert.False(res.HasIpv6)
        Assert.False(res.QrOverflow)
        Assert.NotNull(res.QrPng)
        Assert.True(res.QrPng.Length > 0)

        Using doc = JsonDocument.Parse(res.ConfigJson)
            Dim root = doc.RootElement
            Assert.Equal("sftp", root.GetProperty("protocol").GetString())
            Assert.Equal("fms", root.GetProperty("username").GetString())
            Assert.Equal("secret", root.GetProperty("password").GetString())
            Assert.Equal("SHA256:8f6TQvCbXjDMOyu4A9JzKcWlEHmR5pNsGgVaU2wYqhk", root.GetProperty("hostKeyFingerprintSha256").GetString())

            Dim paths = root.GetProperty("accessPaths")
            Assert.Equal(1, paths.GetArrayLength())
            Assert.Equal("lan", paths(0).GetProperty("kind").GetString())
            Assert.Equal("192.168.1.50", paths(0).GetProperty("host").GetString())
            Assert.Equal(2222, paths(0).GetProperty("port").GetInt32())

            Dim roots = root.GetProperty("roots")
            Assert.Equal(1, roots.GetArrayLength())
            Assert.Equal("/Photos", roots(0).GetProperty("virtualPath").GetString())
            Assert.Equal("Photos", roots(0).GetProperty("label").GetString())
            Assert.False(roots(0).GetProperty("readOnly").GetBoolean())  ' default folder is writable
        End Using
    End Sub

    <Fact>
    Public Sub Build_ExcludePassword_LeavesPasswordEmpty()
        Dim res = ShareConfigBuilder.Build(RunningStatus(), includeExternal:=False, includePassword:=False)
        Assert.NotNull(res)
        Using doc = JsonDocument.Parse(res.ConfigJson)
            Assert.Equal("", doc.RootElement.GetProperty("password").GetString())
            ' Username still present so the phone can prefill it.
            Assert.Equal("fms", doc.RootElement.GetProperty("username").GetString())
        End Using
    End Sub

    ''' <summary>
    ''' The default display name is a promise made to the Android product (request 197 section 3): the
    ''' compact product name, " on ", the machine. A phone shows it as a label and never matches on it
    ''' (FMSCFG matches server + user + root), but the text itself is what the request told that
    ''' product to expect, so a rename here has to be a decision and not a side effect. The
    ''' ampersand is written as a plain character - the relaxed JSON escaping keeps it out of
    ''' & - and any JSON reader returns the same string either way.
    ''' </summary>
    <Fact>
    Public Sub Build_DefaultResourceName_IsCompactProductNameOnMachine()
        Dim res = ShareConfigBuilder.Build(RunningStatus(), includeExternal:=False, includePassword:=True)
        Assert.NotNull(res)
        Dim expected As String = "Fast Media Sorter & Sharing on " & Environment.MachineName
        Using doc = JsonDocument.Parse(res.ConfigJson)
            Assert.Equal(expected, doc.RootElement.GetProperty("resourceName").GetString())
        End Using
        Assert.Contains("""resourceName"":""" & expected & """", res.ConfigJson)
    End Sub

    <Fact>
    Public Sub Build_Internet_OrdersLanThenIpv6ThenPortforward()
        Dim reach As New WorkerReachability With {
            .LanAddress = "192.168.1.50",
            .Ipv6Address = "2001:db8::1",
            .ExternalHost = "203.0.113.5",
            .ExternalPort = 2222,
            .IsCgnat = False
        }
        Dim res = ShareConfigBuilder.Build(RunningStatus(reach), includeExternal:=True)
        Assert.NotNull(res)
        Assert.True(res.HasExternal)
        Assert.True(res.HasIpv6)
        Using doc = JsonDocument.Parse(res.ConfigJson)
            Dim paths = doc.RootElement.GetProperty("accessPaths")
            Assert.Equal(3, paths.GetArrayLength())
            Assert.Equal("lan", paths(0).GetProperty("kind").GetString())
            Assert.Equal("ipv6", paths(1).GetProperty("kind").GetString())
            Assert.Equal("portforward", paths(2).GetProperty("kind").GetString())
        End Using
    End Sub

    <Fact>
    Public Sub Build_AppliesPerRecipientOverrides()
        ' The package wizard's per-recipient overrides (PIN / slideshow / soft-RO) must
        ' ride in THIS export's roots (§4.5.3), on top of the share's own defaults.
        Dim ov As New ShareExportOverrides With {.HasPin = True, .Pin = "4321", .HasSlideshow = True, .SlideshowInterval = 7, .ForceSoftReadOnly = True}
        Dim res = ShareConfigBuilder.Build(RunningStatus(), includeExternal:=False, includePassword:=True, exportOverrides:=ov)
        Assert.NotNull(res)
        Using doc = JsonDocument.Parse(res.ConfigJson)
            Dim r0 = doc.RootElement.GetProperty("roots")(0)
            Assert.True(r0.GetProperty("readOnly").GetBoolean())          ' soft RO -> advertised read-only
            Assert.Equal("4321", r0.GetProperty("accessPin").GetString()) ' PIN override
            Assert.Equal(7, r0.GetProperty("slideshowInterval").GetInt32()) ' slideshow override
            Assert.Equal(2, doc.RootElement.GetProperty("schemaVersion").GetInt32()) ' v2 fields present
        End Using
    End Sub

    <Fact>
    Public Sub Build_PerRootOverrides_AreIndependent()
        ' Each folder in ONE access code can carry its OWN PIN / read-only / slideshow
        ' (§4.5.3, the wizard's per-folder table), keyed by hostPath. A root with no map
        ' entry keeps its stored defaults - the two roots diverge in the same export.
        Dim hostA As String = "C:\__fms_test__" & Guid.NewGuid().ToString("N")
        Dim hostB As String = "C:\__fms_test__" & Guid.NewGuid().ToString("N")
        Dim st As New WorkerStatus With {
            .Running = True, .ListenPort = 2222, .Username = "fms", .Password = "secret", .Fingerprint = "SHA256:8f6TQvCbXjDMOyu4A9JzKcWlEHmR5pNsGgVaU2wYqhk",
            .Roots = New List(Of ShareFolder) From {
                New ShareFolder With {.name = "Alpha", .hostPath = hostA, .readOnly = False},
                New ShareFolder With {.name = "Bravo", .hostPath = hostB, .readOnly = False}
            },
            .Reachability = New WorkerReachability With {.LanAddress = "192.168.1.50"}
        }
        Dim perRoot As New Dictionary(Of String, ShareExportOverrides)(StringComparer.OrdinalIgnoreCase) From {
            {hostA, New ShareExportOverrides With {.HasPin = True, .Pin = "1111", .ForceSoftReadOnly = True}}
        }
        Dim res = ShareConfigBuilder.Build(st, includeExternal:=False, includePassword:=True, perRootOverrides:=perRoot)
        Assert.NotNull(res)
        Using doc = JsonDocument.Parse(res.ConfigJson)
            Dim roots = doc.RootElement.GetProperty("roots")
            Assert.Equal(2, roots.GetArrayLength())
            ' Root A (has override): PIN present + advertised read-only.
            Assert.Equal("1111", roots(0).GetProperty("accessPin").GetString())
            Assert.True(roots(0).GetProperty("readOnly").GetBoolean())
            ' Root B (no override): writable, no PIN emitted.
            Assert.False(roots(1).GetProperty("readOnly").GetBoolean())
            Dim pinB As JsonElement = Nothing
            Assert.False(roots(1).TryGetProperty("accessPin", pinB))
        End Using
    End Sub

    <Fact>
    Public Sub Build_PerRootParams_UsedAsIs()
        ' The wizard's editable grid hands the builder a FULL ShareRootParams per folder
        ' (perRootParams). That complete object is emitted as-is (highest precedence), so a
        ' recipient gets exactly the per-folder configuration the grid shows.
        Dim hostA As String = "C:\__fms_test__" & Guid.NewGuid().ToString("N")
        Dim hostB As String = "C:\__fms_test__" & Guid.NewGuid().ToString("N")
        Dim st As New WorkerStatus With {
            .Running = True, .ListenPort = 2222, .Username = "fms", .Password = "secret", .Fingerprint = "SHA256:8f6TQvCbXjDMOyu4A9JzKcWlEHmR5pNsGgVaU2wYqhk",
            .Roots = New List(Of ShareFolder) From {
                New ShareFolder With {.name = "Alpha", .hostPath = hostA, .readOnly = False},
                New ShareFolder With {.name = "Bravo", .hostPath = hostB, .readOnly = False}
            },
            .Reachability = New WorkerReachability With {.LanAddress = "192.168.1.50"}
        }
        Dim perRoot As New Dictionary(Of String, ShareRootParams)(StringComparer.OrdinalIgnoreCase) From {
            {hostA, New ShareRootParams With {.IsReadOnly = True, .AccessPin = "9999", .Profile = "photo_storage", .Label = "Отпуск"}}
        }
        Dim res = ShareConfigBuilder.Build(st, includeExternal:=False, includePassword:=True, perRootParams:=perRoot)
        Assert.NotNull(res)
        Using doc = JsonDocument.Parse(res.ConfigJson)
            Dim roots = doc.RootElement.GetProperty("roots")
            Assert.Equal(2, roots.GetArrayLength())
            ' Root A: full params applied verbatim.
            Assert.Equal("Отпуск", roots(0).GetProperty("label").GetString())
            Assert.True(roots(0).GetProperty("readOnly").GetBoolean())
            Assert.Equal("9999", roots(0).GetProperty("accessPin").GetString())
            Assert.Equal("photo_storage", roots(0).GetProperty("profile").GetString())
            ' Root B: no grid entry -> stored defaults (writable, no PIN, folder-name label).
            Assert.Equal("Bravo", roots(1).GetProperty("label").GetString())
            Assert.False(roots(1).GetProperty("readOnly").GetBoolean())
        End Using
    End Sub

    <Fact>
    Public Sub Build_LanOnlyToggle_OmitsExternalAddresses()
        ' includeExternal:=False must not leak any externally-routable address (privacy).
        Dim reach As New WorkerReachability With {
            .LanAddress = "192.168.1.50", .Ipv6Address = "2001:db8::1",
            .ExternalHost = "203.0.113.5", .ExternalPort = 2222, .IsCgnat = False
        }
        Dim res = ShareConfigBuilder.Build(RunningStatus(reach), includeExternal:=False)
        Using doc = JsonDocument.Parse(res.ConfigJson)
            Dim paths = doc.RootElement.GetProperty("accessPaths")
            Assert.Equal(1, paths.GetArrayLength())
            Assert.Equal("lan", paths(0).GetProperty("kind").GetString())
        End Using
    End Sub

    ' --- advertised writability may never be looser than the server (ticket 054 H-07) --

    ''' <summary>The wizard's per-code grid used to be exported AS-IS: an untouched grid on
    ''' a folder the server serves READ-ONLY advertised readOnly:false - exactly the
    ''' "Move deletes the original, then rm is denied" bug the FMSCFG producer rule exists
    ''' to prevent.</summary>
    <Fact>
    Public Sub Build_AWritablePromiseOnAServerReadOnlyRoot_IsClamped()
        Dim st As WorkerStatus = RunningStatus()
        st.Roots(0).readOnly = True
        Dim grid As New Dictionary(Of String, ShareRootParams) From {
            {st.Roots(0).hostPath, New ShareRootParams With {.IsReadOnly = False, .IsDestination = True}}
        }
        Dim res = ShareConfigBuilder.Build(st, includeExternal:=False, perRootParams:=grid)
        Assert.NotNull(res)
        Using doc = JsonDocument.Parse(res.ConfigJson)
            Dim root = doc.RootElement.GetProperty("roots")(0)
            Assert.True(root.GetProperty("readOnly").GetBoolean())
            ' A read-only root is never a destination either.
            Dim destination As JsonElement = Nothing
            Assert.False(root.TryGetProperty("isDestination", destination) AndAlso destination.GetBoolean())
        End Using
    End Sub

    ''' <summary>A stricter code is allowed: claiming read-only on a writable share is a
    ''' promise the phone keeps, not one the server breaks.</summary>
    <Fact>
    Public Sub Build_GridReadOnlyOnAWritableRoot_IsAdvertised()
        Dim st As WorkerStatus = RunningStatus()
        st.Roots(0).readOnly = False
        Dim grid As New Dictionary(Of String, ShareRootParams) From {
            {st.Roots(0).hostPath, New ShareRootParams With {.IsReadOnly = True}}
        }
        Dim res = ShareConfigBuilder.Build(st, includeExternal:=False, perRootParams:=grid)
        Using doc = JsonDocument.Parse(res.ConfigJson)
            Assert.True(doc.RootElement.GetProperty("roots")(0).GetProperty("readOnly").GetBoolean())
        End Using
    End Sub

    ' --- ticket 034: the FMSCFG producer against the contract ------------------------

    ''' <summary>Phase 2 - FMSCFG 2.1 amendment A resolves isDestination:true to writable, so a
    ''' soft read-only hint on a destination was exported as a state the phone reads as
    ''' writable while every surface here said read-only. A destination now ignores the hint.</summary>
    <Fact>
    Public Sub Build_SoftReadOnlyDestination_ExportsWritable()
        Dim st As WorkerStatus = RunningStatus()
        Dim grid As New Dictionary(Of String, ShareRootParams) From {
            {st.Roots(0).hostPath, New ShareRootParams With {.SoftReadOnly = True, .IsDestination = True}}
        }
        Dim res = ShareConfigBuilder.Build(st, includeExternal:=False, perRootParams:=grid)
        Assert.NotNull(res)
        Using doc = JsonDocument.Parse(res.ConfigJson)
            Dim root = doc.RootElement.GetProperty("roots")(0)
            Assert.False(root.GetProperty("readOnly").GetBoolean())
            Assert.True(root.GetProperty("isDestination").GetBoolean())
        End Using
    End Sub

    ''' <summary>Phase 1 - FMSCFG rule 6: the diagnostic log line may carry neither the
    ''' password nor any accessPin; that log is packed by "send logs to the author".</summary>
    <Fact>
    Public Sub RedactSecrets_RemovesPasswordAndEveryPin()
        Dim hostB As String = "C:\__fms_test__" & Guid.NewGuid().ToString("N")
        Dim st As WorkerStatus = RunningStatus()
        st.Password = "pa""ss\word-7731"
        st.Roots.Add(New ShareFolder With {.name = "Video", .hostPath = hostB, .readOnly = False})
        Dim grid As New Dictionary(Of String, ShareRootParams) From {
            {st.Roots(0).hostPath, New ShareRootParams With {.AccessPin = "4815"}},
            {hostB, New ShareRootParams With {.AccessPin = "1623"}}
        }
        Dim res = ShareConfigBuilder.Build(st, includeExternal:=False, perRootParams:=grid)
        Assert.NotNull(res)
        Assert.Contains("4815", res.ConfigJson)   ' the payload itself carries them by design

        Dim logged As String = ShareConfigBuilder.RedactSecrets(res.ConfigJson)
        Assert.DoesNotContain("7731", logged)
        Assert.DoesNotContain("4815", logged)
        Assert.DoesNotContain("1623", logged)
        ' Still valid JSON with the non-secret fields intact - a useful diagnostic.
        Using doc = JsonDocument.Parse(logged)
            Assert.Equal("***", doc.RootElement.GetProperty("password").GetString())
            Assert.Equal("***", doc.RootElement.GetProperty("roots")(1).GetProperty("accessPin").GetString())
            Assert.Equal("fms", doc.RootElement.GetProperty("username").GetString())
        End Using
    End Sub

    ''' <summary>Phase 1 - a saved .fmscfg is owner-only, like the reference exporter's.</summary>
    <Fact>
    Public Sub WriteConfigFile_IsOwnerOnly()
        Dim dir As String = PrivateTestFolders.Create("fms-034-") ' the writer refuses a folder others can delete from
        Try
            Dim path As String = IO.Path.Combine(dir, "t.fmscfg")
            ShareConfigBuilder.WriteConfigFile(path, "{""a"":1}")
            Assert.Equal("{""a"":1}", IO.File.ReadAllText(path))
            Dim acl = IO.FileSystemAclExtensions.GetAccessControl(New IO.FileInfo(path))
            Assert.True(acl.AreAccessRulesProtected)
            Dim meSid = Security.Principal.WindowsIdentity.GetCurrent().User
            For Each rule As Security.AccessControl.FileSystemAccessRule In acl.GetAccessRules(True, True, GetType(Security.Principal.SecurityIdentifier))
                Assert.Equal(meSid, rule.IdentityReference)
            Next
        Finally
            Try : IO.Directory.Delete(dir, recursive:=True) : Catch : End Try
        End Try
    End Sub

    ''' <summary>Phase 1 - the email hand-off's leftovers go; anything else in the folder stays.</summary>
    <Fact>
    Public Sub DeleteStaleConfigCopies_RemovesOnlyConfigCopies()
        Dim dir As String = IO.Path.Combine(IO.Path.GetTempPath(), "fms-034-" & Guid.NewGuid().ToString("N"))
        IO.Directory.CreateDirectory(IO.Path.Combine(dir, "mail-abc"))
        Try
            IO.File.WriteAllText(IO.Path.Combine(dir, "FastMediaSorter.fmscfg"), "x")
            IO.File.WriteAllText(IO.Path.Combine(dir, "mail-abc", "FastMediaSorter.fmscfg"), "x")
            IO.File.WriteAllText(IO.Path.Combine(dir, "other.zip"), "x")
            ShareConfigBuilder.DeleteStaleConfigCopies(dir)
            Assert.Empty(IO.Directory.GetFiles(dir, "*.fmscfg", IO.SearchOption.AllDirectories))
            Assert.True(IO.File.Exists(IO.Path.Combine(dir, "other.zip")))
        Finally
            Try : IO.Directory.Delete(dir, recursive:=True) : Catch : End Try
        End Try
    End Sub

    ' --- FMSCFG 2.5 producer choice (c): a path CONFIRMED closed is not exported -----------

    Private Shared Function PathKinds(configJson As String) As List(Of String)
        Dim kinds As New List(Of String)()
        Using doc = JsonDocument.Parse(configJson)
            For Each p As JsonElement In doc.RootElement.GetProperty("accessPaths").EnumerateArray()
                kinds.Add(p.GetProperty("kind").GetString())
            Next
        End Using
        Return kinds
    End Function

    ''' <summary>"A dead entry is a bug": the worker's connect-back ran (checked) and the port did
    ''' not answer (not open), so the export carries the LAN path only and the accessNote - still
    ''' non-empty - is what tells the phone's user why there is no outside address.</summary>
    <Fact>
    Public Sub Build_ConfirmedClosedPortforward_IsDropped_AndTheLanPathStays()
        Dim reach As New WorkerReachability With {
            .LanAddress = "192.168.1.50", .ExternalHost = "203.0.113.5", .ExternalPort = 2222,
            .IsCgnat = False, .ExternalPortChecked = True, .ExternalPortOpen = False
        }
        Dim res = ShareConfigBuilder.Build(RunningStatus(reach), includeExternal:=True)
        Assert.NotNull(res)
        Assert.False(res.HasExternal)
        Assert.Equal("192.168.1.50:2222", res.LanDisplay)
        Assert.NotEqual("", res.AccessNote)
        Assert.Equal(New List(Of String) From {"lan"}, PathKinds(res.ConfigJson))
        Assert.DoesNotContain("203.0.113.5", res.ConfigJson)
        Using doc = JsonDocument.Parse(res.ConfigJson)
            Assert.Equal("192.168.1.50", doc.RootElement.GetProperty("accessPaths")(0).GetProperty("host").GetString())
            Assert.Equal(res.AccessNote, doc.RootElement.GetProperty("accessNote").GetString())
        End Using
    End Sub

    ''' <summary>Only the forward is dropped: an IPv6 path is a different address on the same port and
    ''' the connect-back says nothing about it.</summary>
    <Fact>
    Public Sub Build_ConfirmedClosedPortforward_KeepsTheIpv6Path()
        Dim reach As New WorkerReachability With {
            .LanAddress = "192.168.1.50", .Ipv6Address = "2001:db8::1", .ExternalHost = "203.0.113.5", .ExternalPort = 2222,
            .IsCgnat = False, .ExternalPortChecked = True, .ExternalPortOpen = False
        }
        Dim res = ShareConfigBuilder.Build(RunningStatus(reach), includeExternal:=True)
        Assert.NotNull(res)
        Assert.True(res.HasIpv6)
        Assert.False(res.HasExternal)
        Assert.Equal(New List(Of String) From {"lan", "ipv6"}, PathKinds(res.ConfigJson))
    End Sub

    ''' <summary>"Not checked" is not "not working" (WORKER-IPC 0.13 item C): a forward the connect-back never
    ''' ran for stays in the export, in its place after lan and ipv6.</summary>
    <Fact>
    Public Sub Build_NeverCheckedPortforward_IsKept()
        Dim reach As New WorkerReachability With {
            .LanAddress = "192.168.1.50", .ExternalHost = "203.0.113.5", .ExternalPort = 2222,
            .IsCgnat = False, .ExternalPortChecked = False, .ExternalPortOpen = False
        }
        Dim res = ShareConfigBuilder.Build(RunningStatus(reach), includeExternal:=True)
        Assert.NotNull(res)
        Assert.True(res.HasExternal)
        Assert.Equal(New List(Of String) From {"lan", "portforward"}, PathKinds(res.ConfigJson))
        Using doc = JsonDocument.Parse(res.ConfigJson)
            Dim fwd = doc.RootElement.GetProperty("accessPaths")(1)
            Assert.Equal("203.0.113.5", fwd.GetProperty("host").GetString())
            Assert.Equal(2222, fwd.GetProperty("port").GetInt32())
        End Using
    End Sub

    <Fact>
    Public Sub Build_CheckedOpenPortforward_IsKept()
        Dim reach As New WorkerReachability With {
            .LanAddress = "192.168.1.50", .ExternalHost = "203.0.113.5", .ExternalPort = 2222,
            .IsCgnat = False, .ExternalPortChecked = True, .ExternalPortOpen = True
        }
        Dim res = ShareConfigBuilder.Build(RunningStatus(reach), includeExternal:=True)
        Assert.NotNull(res)
        Assert.True(res.HasExternal)
        Assert.Equal(New List(Of String) From {"lan", "portforward"}, PathKinds(res.ConfigJson))
    End Sub

    ''' <summary>The LAN-only export never carried the forward, whatever the probe said.</summary>
    <Theory>
    <InlineData(False, False)>
    <InlineData(True, False)>
    <InlineData(True, True)>
    Public Sub Build_LanOnlyExport_NeverCarriesTheForward(checked As Boolean, open As Boolean)
        Dim reach As New WorkerReachability With {
            .LanAddress = "192.168.1.50", .ExternalHost = "203.0.113.5", .ExternalPort = 2222,
            .ExternalPortChecked = checked, .ExternalPortOpen = open
        }
        Dim res = ShareConfigBuilder.Build(RunningStatus(reach), includeExternal:=False)
        Assert.NotNull(res)
        Assert.Equal(New List(Of String) From {"lan"}, PathKinds(res.ConfigJson))
    End Sub

    ' --- FMSCFG 2.5 producer choice (a): readOnly is always explicit -------------------------

    ''' <summary>Every roots[] entry carries <c>readOnly</c> as an explicit boolean, true AND false: a
    ''' writable root says false, a server-read-only or soft-read-only root says true, a destination says
    ''' false. An importer never has to apply a default to learn whether a root is writable.</summary>
    <Fact>
    Public Sub Build_ReadOnly_IsExplicitTrueAndFalse_InEveryRoot()
        Dim hostW As String = "C:\__fms_test__" & Guid.NewGuid().ToString("N")
        Dim hostSoft As String = "C:\__fms_test__" & Guid.NewGuid().ToString("N")
        Dim hostServerRo As String = "C:\__fms_test__" & Guid.NewGuid().ToString("N")
        Dim hostDest As String = "C:\__fms_test__" & Guid.NewGuid().ToString("N")
        Dim hostDefault As String = "C:\__fms_test__" & Guid.NewGuid().ToString("N")
        Dim st As New WorkerStatus With {
            .Running = True, .ListenPort = 2222, .Username = "fms", .Password = "secret", .Fingerprint = "SHA256:8f6TQvCbXjDMOyu4A9JzKcWlEHmR5pNsGgVaU2wYqhk",
            .Roots = New List(Of ShareFolder) From {
                New ShareFolder With {.name = "Writable", .hostPath = hostW, .readOnly = False},
                New ShareFolder With {.name = "Soft", .hostPath = hostSoft, .readOnly = False},
                New ShareFolder With {.name = "ServerRo", .hostPath = hostServerRo, .readOnly = True},
                New ShareFolder With {.name = "Dest", .hostPath = hostDest, .readOnly = False},
                New ShareFolder With {.name = "Default", .hostPath = hostDefault, .readOnly = False}
            },
            .Reachability = New WorkerReachability With {.LanAddress = "192.168.1.50"}
        }
        Dim grid As New Dictionary(Of String, ShareRootParams)(StringComparer.OrdinalIgnoreCase) From {
            {hostW, New ShareRootParams()},
            {hostSoft, New ShareRootParams With {.SoftReadOnly = True}},
            {hostServerRo, New ShareRootParams With {.IsDestination = True}},
            {hostDest, New ShareRootParams With {.IsDestination = True}}
        }
        Dim res = ShareConfigBuilder.Build(st, includeExternal:=False, perRootParams:=grid)
        Assert.NotNull(res)
        Using doc = JsonDocument.Parse(res.ConfigJson)
            Dim roots = doc.RootElement.GetProperty("roots")
            Assert.Equal(5, roots.GetArrayLength())
            Dim expected As Boolean() = {False, True, True, False, False}
            For i As Integer = 0 To roots.GetArrayLength() - 1
                Dim v As JsonElement = Nothing
                Assert.True(roots(i).TryGetProperty("readOnly", v), "root " & i & " has no explicit readOnly")
                Assert.True(v.ValueKind = JsonValueKind.True OrElse v.ValueKind = JsonValueKind.False, "root " & i & ": readOnly is not a boolean")
                Assert.Equal(expected(i), v.GetBoolean())
            Next
        End Using
        ' Both values were actually written, not just one of them.
        Assert.Contains("""readOnly"":true", res.ConfigJson)
        Assert.Contains("""readOnly"":false", res.ConfigJson)
    End Sub

End Class
