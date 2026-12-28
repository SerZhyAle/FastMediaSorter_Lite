#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On

Imports System
Imports System.IO
Imports Xunit

''' <summary>FMSWIN-1337: the kit's per-entry access mode (REMOTE-CONTROL 0.29 rules 32 and 35).</summary>
Public Class ExchangeKitAccessModeTests

    Private Shared Function NewFolder() As String
        Return Path.Combine(Path.GetTempPath(), "fms-kit-mode-" & Guid.NewGuid().ToString("N"))
    End Function

    <Fact>
    Public Sub Absent_value_is_strict_and_reading_creates_nothing()
        Dim folder As String = NewFolder()
        Assert.Equal(RemoteControlAccessMode.Strict, New ExchangeKitAccessModeStore(folder).Mode)
        Assert.False(Directory.Exists(folder))
    End Sub

    <Fact>
    Public Sub A_choice_replaces_the_old_one_without_a_byte_mark_and_leaves_no_temporary()
        Dim folder As String = NewFolder()
        Try
            Dim mode As New ExchangeKitAccessModeStore(folder)
            Assert.True(mode.SetLocally(RemoteControlAccessMode.Personal))
            Assert.True(mode.SetLocally(RemoteControlAccessMode.Strict))
            Dim written As String = Assert.Single(Directory.GetFiles(folder))
            Assert.Equal(New System.Text.UTF8Encoding(False).GetBytes(RemoteControlAccessModes.Token(RemoteControlAccessMode.Strict)), File.ReadAllBytes(written))
        Finally
            If Directory.Exists(folder) Then Directory.Delete(folder, True)
        End Try
    End Sub

    <Fact>
    Public Sub A_link_sets_personal_and_a_rotation_keeps_strict()
        Dim folder As String = NewFolder()
        Try
            Dim mode As New ExchangeKitAccessModeStore(folder)
            Dim store As New ExchangeKitLinkingCircleStore(New ExchangeMemoryCircleStore(), mode)
            Dim state As ExchangeCircleState = Nothing
            Assert.True(ExchangeCircleState.TryCreate(ExchangeIds.NewId(), New Byte(31) {}, 1UI, "", Array.Empty(Of String)(), state))
            Using state
                Assert.True(store.Save(state))
                Assert.Equal(RemoteControlAccessMode.Personal, mode.Mode)

                Assert.True(mode.SetLocally(RemoteControlAccessMode.Strict))
                Assert.True(store.Save(state))
                Assert.Equal(RemoteControlAccessMode.Strict, mode.Mode)

                store.Delete()
                Assert.True(store.Save(state))
                Assert.Equal(RemoteControlAccessMode.Personal, mode.Mode)
            End Using
        Finally
            If Directory.Exists(folder) Then Directory.Delete(folder, True)
        End Try
    End Sub

End Class
#End If
