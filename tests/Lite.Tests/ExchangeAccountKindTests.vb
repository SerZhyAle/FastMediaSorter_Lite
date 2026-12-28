#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports Xunit

' FMSWIN-1202: `accountKind` is additive - a record without it reads as non-guest, and "guest" survives a write and a read.
Public Class ExchangeAccountKindTests

    Private NotInheritable Class Settings
        Implements IExchangeSettingsPort

        Public ReadOnly Values As New Dictionary(Of String, String)(StringComparer.Ordinal)

        Public Function GetValue(name As String) As String Implements IExchangeSettingsPort.GetValue
            Dim v As String = Nothing
            Return If(Values.TryGetValue(name, v), v, "")
        End Function

        Public Sub SetValue(name As String, value As String) Implements IExchangeSettingsPort.SetValue
            Values(name) = value
        End Sub

        Public Sub DeleteValue(name As String) Implements IExchangeSettingsPort.DeleteValue
            Values.Remove(name)
        End Sub
    End Class

    <Fact>
    Public Sub Entry_without_the_member_is_not_a_guest_and_a_guest_round_trips()
        Dim settings As New Settings()
        Dim store As New ExchangeEntryStore(settings, Path.Combine(Path.GetTempPath(), "fms-kind-" & Guid.NewGuid().ToString("N")))
        Dim entry As ExchangeEntry = store.Propose("example.org:22022", "alice", "", "PC")
        Assert.True(store.Upsert(entry))
        Assert.DoesNotContain("accountKind", settings.Values(ExchangeEntryStore.ValueName))
        Assert.False(store.Find(entry.Id).IsGuest)

        store.RecordAccountKind(entry.Id, "guest")
        Assert.True(store.Find(entry.Id).IsGuest)
        Assert.True(store.Find(entry.Id).WithName("x").IsGuest)

        store.RecordAccountKind(entry.Id, "")
        Assert.False(store.Find(entry.Id).IsGuest)
    End Sub

    <Fact>
    Public Sub Account_kind_is_stored_only_when_named_and_forgotten_with_the_account()
        Dim settings As New Settings()
        Dim store As New ExchangeAccountStore(settings)
        Dim deviceId As String = ExchangeIds.NewId()
        store.Save(New ExchangeAccount("example.org:22022", "alice", "", ExchangeCertificateKind.CaSigned, deviceId, "PC"))
        Assert.False(settings.Values.ContainsKey(ExchangeAccountStore.AccountKindName))
        Assert.False(store.Load().IsGuest)

        store.RecordAccountKind(deviceId, "guest")
        Assert.True(store.Load().IsGuest)
        Assert.True(store.Load().WithDeviceName("other").IsGuest)

        store.Forget()
        Assert.False(settings.Values.ContainsKey(ExchangeAccountStore.AccountKindName))
    End Sub

    <Fact>
    Public Sub External_control_entry_defaults_to_non_guest()
        Dim plain As New ExternalControlEntry("a", "b", Nothing, Nothing, Nothing)
        Assert.Null(plain.IsGuest)
        Dim guest As New ExternalControlEntry("a", "b", Nothing, Nothing, Nothing, isGuest:=Function() True)
        Assert.True(guest.IsGuest.Invoke())
    End Sub

End Class
#End If
