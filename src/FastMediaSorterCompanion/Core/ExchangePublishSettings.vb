Option Strict On

Imports System.Collections.Generic
Imports System.Text.Json

' Ticket 170 rules 1 and 7. The two choices of the producer, both OFF by default and both read from one place:
'   "Publish my shares to my exchange account"                               Exchange_AgentPublishShares
'   "Let other SFTP programs (WinSCP, FileZilla) reach my shares through the server"   Exchange_AgentThirdPartyPort
'   Per-folder explicit publication list (when PublishShares is off)         Exchange_AgentPublishedFolders
'
' Enrolling an account publishes nothing: a value that is absent is "off". The names start with "Exchange_Agent" so that the dual-mode
' baseline of ticket 204 (the value pattern in DualModeFixtures) would catch one leaking into a profile that never configured an
' account, and they are NEVER added to the log package's allow-list (a new setting is withheld from a report until added on purpose).
'
' A value is a plain "1" or absent; reading never creates a key. Leaving the account ("Disconnect: keep nothing") removes all values, so a
' later enrollment into another account publishes nothing until the user chooses again.

Friend NotInheritable Class ExchangePublishSettings

    Friend Const PublishName As String = "Exchange_AgentPublishShares"
    Friend Const ThirdPartyName As String = "Exchange_AgentThirdPartyPort"
    Friend Const PublishedFoldersName As String = "Exchange_AgentPublishedFolders"

    ''' <summary>Every value this class owns, so a test can assert that a dormant run wrote none of them.</summary>
    Friend Shared ReadOnly AllNames As String() = {PublishName, ThirdPartyName, PublishedFoldersName}

    Private ReadOnly _port As IExchangeSettingsPort

    Public Sub New(port As IExchangeSettingsPort)
        _port = If(port, New ExchangeRegistrySettings())
    End Sub

    Public Shared Function CreateDefault() As ExchangePublishSettings
        Return New ExchangePublishSettings(New ExchangeRegistrySettings())
    End Function

    ''' <summary>"Publish my shares" - off unless the value is exactly "1".</summary>
    Public Function PublishShares() As Boolean
        Return String.Equals(_port.GetValue(PublishName), "1", StringComparison.Ordinal)
    End Function

    ''' <summary>"Let other SFTP programs reach my shares through the server" - off unless the value is exactly "1".</summary>
    Public Function ThirdPartyPort() As Boolean
        Return String.Equals(_port.GetValue(ThirdPartyName), "1", StringComparison.Ordinal)
    End Function

    Public Sub SetPublishShares(on_ As Boolean)
        If on_ Then _port.SetValue(PublishName, "1") Else _port.DeleteValue(PublishName)
    End Sub

    Public Sub SetThirdPartyPort(on_ As Boolean)
        If on_ Then _port.SetValue(ThirdPartyName, "1") Else _port.DeleteValue(ThirdPartyName)
    End Sub

    ''' <summary>Folders approved for explicit publication while <see cref="PublishShares"/> is off (dormant read: writes nothing).</summary>
    Public Function PublishedFolders() As IReadOnlyList(Of String)
        Dim raw As String = _port.GetValue(PublishedFoldersName)
        If String.IsNullOrWhiteSpace(raw) Then Return Array.Empty(Of String)()
        Try
            Dim parsed As List(Of String) = JsonSerializer.Deserialize(Of List(Of String))(raw)
            If parsed Is Nothing OrElse parsed.Count = 0 Then Return Array.Empty(Of String)()
            Dim list As New List(Of String)(parsed.Count)
            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            For Each item As String In parsed
                Dim cleaned As String = FolderPaths.Clean(item)
                If cleaned.Length > 0 AndAlso seen.Add(cleaned) Then list.Add(cleaned)
            Next
            Return list.AsReadOnly()
        Catch ex As JsonException
            Return Array.Empty(Of String)()
        End Try
    End Function

    Public Function IsFolderPublished(hostPath As String) As Boolean
        Dim cleaned As String = FolderPaths.Clean(hostPath)
        If cleaned.Length = 0 Then Return False
        For Each item As String In PublishedFolders()
            If String.Equals(item, cleaned, StringComparison.OrdinalIgnoreCase) Then Return True
        Next
        Return False
    End Function

    Public Function HasAnyPublishedFolders() As Boolean
        Return PublishedFolders().Count > 0
    End Function

    ''' <summary>Records one folder for explicit publication without turning on <see cref="PublishShares"/>.</summary>
    Public Sub AddPublishedFolder(hostPath As String)
        Dim cleaned As String = FolderPaths.Clean(hostPath)
        If cleaned.Length = 0 Then Return
        Dim list As New List(Of String)(PublishedFolders())
        For Each item As String In list
            If String.Equals(item, cleaned, StringComparison.OrdinalIgnoreCase) Then Return
        Next
        list.Add(cleaned)
        _port.SetValue(PublishedFoldersName, JsonSerializer.Serialize(list))
    End Sub

    ''' <summary>Removes one folder from explicit publication (no-op with zero writes when absent).</summary>
    Public Sub RemovePublishedFolder(hostPath As String)
        Dim raw As String = _port.GetValue(PublishedFoldersName)
        If String.IsNullOrWhiteSpace(raw) Then Return
        Dim cleaned As String = FolderPaths.Clean(hostPath)
        If cleaned.Length = 0 Then Return
        Dim list As New List(Of String)()
        Dim removed As Boolean = False
        For Each item As String In PublishedFolders()
            If String.Equals(item, cleaned, StringComparison.OrdinalIgnoreCase) Then
                removed = True
            Else
                list.Add(item)
            End If
        Next
        If Not removed Then Return
        If list.Count = 0 Then
            _port.DeleteValue(PublishedFoldersName)
        Else
            _port.SetValue(PublishedFoldersName, JsonSerializer.Serialize(list))
        End If
    End Sub

    ''' <summary>"Keep nothing": all choices go back to off and the values are removed.</summary>
    Public Sub Reset()
        _port.DeleteValue(PublishName)
        _port.DeleteValue(ThirdPartyName)
        _port.DeleteValue(PublishedFoldersName)
    End Sub

End Class
