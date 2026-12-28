Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Reflection
Imports System.Security
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Facts of ExchangeServerRows and ExchangeRemoteAdminSettings (FMSWIN-0393 15-A3a).</summary>
Public NotInheritable Class ServerAdminListTests

    <Fact>
    Public Sub Devices_rows_are_sorted_by_account_kind_name_and_clipboard_has_empty_id()
        Dim viewAlice As New ExchangeAccountsView With {
            .Reached = True,
            .DevicesOf = "alice",
            .Devices = {
                New ExchangeAdminDevice With {.DeviceId = "d2", .Name = "Tablet", .Product = "FMS_A", .Platform = "Android", .Online = False},
                New ExchangeAdminDevice With {.DeviceId = "d1", .Name = "Desktop", .Product = "FMS_Win", .Platform = "Windows", .Online = True}
            },
            .Resources = {
                New ExchangeAdminResource With {.ResourceId = "r1", .Name = "Photos", .DeviceName = "Desktop", .Channels = {"lan", "tunnel"}, .PinProtected = True, .Sealed = True}
            },
            .Broadcasts = {
                New ExchangeAdminBroadcast With {.BroadcastId = "b1", .Account = "alice", .DeviceName = "Desktop", .Kind = "camera", .ListenersCount = 2, .MaxListeners = 5, .ActiveSeconds = 90}
            },
            .ClipboardSlot = New ExchangeAdminClipboardInfo With {.Present = True, .Kind = "text", .MimeType = "text/plain", .SizeBytes = 128, .SourceDeviceName = "Desktop"}
        }
        Dim viewBob As New ExchangeAccountsView With {
            .Reached = True,
            .DevicesOf = "bob",
            .Devices = {
                New ExchangeAdminDevice With {.DeviceId = "d9", .Name = "Phone", .Product = "FMS_A", .Platform = "Android", .Online = True}
            }
        }

        Dim all = ExchangeServerRows.Devices({viewBob, viewAlice}, "")
        Assert.Equal(6, all.Count)
        Assert.Equal({"device/alice/d1", "device/alice/d2", "resource/alice/r1", "broadcast/alice/b1", "clipboard/alice/", "device/bob/d9"},
                     all.Select(Function(r) r.Key).ToArray())

        Dim clip = all.Single(Function(r) r.Kind = DeviceListKind.Clipboard)
        Assert.Equal("", clip.Id)
        Assert.Equal("alice", clip.Account)

        Dim filtered = ExchangeServerRows.Devices({viewBob, viewAlice}, "bob")
        Assert.Single(filtered)
        Assert.Equal("device/bob/d9", filtered(0).Key)
    End Sub

    <Fact>
    Public Sub Devices_rows_map_known_product_slugs_and_keep_unknown_values_even_with_parentheses()
        Dim view As New ExchangeAccountsView With {
            .Reached = True,
            .DevicesOf = "alice",
            .Devices = {
                New ExchangeAdminDevice With {.DeviceId = "d1", .Name = "MARK (FMS Share)", .Product = "fms-windows", .ProductVersion = "26.12", .Platform = "Windows", .Online = True},
                New ExchangeAdminDevice With {.DeviceId = "d2", .Name = "Box (Work)", .Product = "filedo-windows", .Platform = "Windows", .Online = True},
                New ExchangeAdminDevice With {.DeviceId = "d3", .Name = "Mystery", .Product = "CustomApp", .Platform = "Linux", .Online = False}
            },
            .Resources = {
                New ExchangeAdminResource With {.ResourceId = "r1", .Name = "Photos", .DeviceId = "d1", .DeviceName = "MARK (FMS Share)"}
            },
            .Broadcasts = {
                New ExchangeAdminBroadcast With {.BroadcastId = "b1", .Account = "alice", .DeviceId = "d2", .DeviceName = "Box (Work)"}
            },
            .ClipboardSlot = New ExchangeAdminClipboardInfo With {.Present = True, .Kind = "text", .SizeBytes = 64, .SourceDeviceId = "d1", .SourceDeviceName = "MARK (FMS Share)"}
        }

        Dim rows = ExchangeServerRows.Devices(view, "")
        Dim dev1 = rows.Single(Function(r) r.Key = "device/alice/d1")
        Assert.Contains(ProductNames.Full & " 26.12", dev1.DetailText)
        Assert.DoesNotContain("fms-windows", dev1.DetailText)
        Dim dev2 = rows.Single(Function(r) r.Key = "device/alice/d2")
        Assert.Contains("FileDO Commander", dev2.DetailText)
        Assert.DoesNotContain("filedo-windows", dev2.DetailText)
        Dim dev3 = rows.Single(Function(r) r.Key = "device/alice/d3")
        Assert.Contains("CustomApp", dev3.DetailText)
        Assert.Contains(ProductNames.Full, rows.Single(Function(r) r.Key = "resource/alice/r1").DetailText)
        Assert.Contains("FileDO Commander", rows.Single(Function(r) r.Key = "broadcast/alice/b1").Name)
        Assert.Contains(ProductNames.Full, rows.Single(Function(r) r.Key = "clipboard/alice/").DetailText)
    End Sub

    <Fact>
    Public Sub Accounts_LimitsText_lists_only_set_limits()
        Dim limits As New ExchangeAccountLimits With {
            .DevicesPerAccount = 5,
            .ClipboardMaxBytes = 1048576
        }
        Dim view As New ExchangeAccountsView With {
            .Reached = True,
            .Accounts = {
                New ExchangeAdminAccount With {.Login = "alice", .Kind = "member", .Devices = 2, .Limits = limits},
                New ExchangeAdminAccount With {.Login = "guest1", .Kind = "guest", .Devices = 1, .Limits = Nothing}
            }
        }

        Dim rows = ExchangeServerRows.Accounts(view, keptPasswords:=True, hasKeptCheck:=Function(login) login = "alice")
        Assert.Equal(2, rows.Count)
        Assert.True(rows(0).HasKeptPassword)
        Assert.False(rows(1).HasKeptPassword)
        Assert.Contains("5", rows(0).LimitsText)
        Assert.Contains("1048576", rows(0).LimitsText.Replace(" ", "").Replace(ChrW(&HA0), "").Replace(",", "").Replace(".", ""))
        Assert.DoesNotContain(Localization.T("Ресурсов на учётную запись"), rows(0).LimitsText)
        Assert.Equal("", rows(1).LimitsText)
    End Sub

    <Fact>
    Public Sub Row_classes_have_no_string_or_secure_password_or_pin_property()
        Dim rowTypes As Type() = {GetType(ExchangeAccountRow), GetType(ExchangeDeviceListRow), GetType(ExchangeInvitationRow)}
        For Each t As Type In rowTypes
            For Each p As PropertyInfo In t.GetProperties(BindingFlags.Public Or BindingFlags.NonPublic Or BindingFlags.Instance)
                Dim carriesText As Boolean = (p.PropertyType Is GetType(String) OrElse p.PropertyType Is GetType(SecureString))
                If Not carriesText Then Continue For
                Assert.False(p.Name.IndexOf("Password", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                             p.Name.IndexOf("Pin", StringComparison.OrdinalIgnoreCase) >= 0,
                             t.Name & "." & p.Name & " must not carry a password or PIN")
            Next
        Next
    End Sub

    <Fact>
    Public Sub RemoteAdminSettings_TakeBaseline_and_BrowserOffReason()
        Dim s As New ExchangeRemoteAdminSettings()
        Dim rep As New ExchangeProcess.InspectReport With {
            .Answered = True,
            .AdminOn = False,
            .AdminPasswordSet = True,
            .AdminAllowedAddresses = {"192.168.1.0/24", "10.0.0.2"},
            .AdminSessionLifetimeMinutes = 30
        }
        s.TakeBaseline(rep)
        Assert.False(s.BaselineEnabled)
        Assert.Equal("192.168.1.0/24, 10.0.0.2", s.BaselineAllowed)
        Assert.Equal(30, s.BaselineLifetimeMinutes)
        Assert.True(ExchangeRemoteAdminSettings.PasswordIsSet(rep))
        Assert.NotEmpty(ExchangeRemoteAdminSettings.BrowserOffReason(rep))
        Assert.Equal("", ExchangeRemoteAdminSettings.BrowserUrl(rep))
    End Sub

End Class
