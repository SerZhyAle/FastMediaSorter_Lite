Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Net
Imports System.Text
Imports System.Text.Json.Nodes

''' <summary>
''' The producer side of PROGRAM-STATE 0.1: <c>program-state.json</c> with the one fact <c>shared</c> - how many folders
''' are shared now and how many devices are connected. Counts and fixed wording only (rule 7); written on change, atomically
''' (rule 4); removed on a clean exit (rule 5).
''' </summary>
Friend NotInheritable Class ProgramStateFile
    Friend Const FolderName As String = "FastMediaSorterCompanion"
    Friend Const FileName As String = "program-state.json"

    Private ReadOnly _path As String
    Private ReadOnly _processId As Integer
    Private _folders As Integer = -1
    Private _devices As Integer = -1

    Friend Sub New(path As String, processId As Integer)
        _path = path
        _processId = processId
    End Sub

    ''' <summary>Rule 1: the per-user data folder; a packaged producer writes the package's own path explicitly, built from
    ''' the unvirtualized <c>%LOCALAPPDATA%</c>, and one without a readable family name writes the unpackaged path.</summary>
    Friend Shared Function PathFor(localAppData As String, packageFamilyName As String) As String
        If String.IsNullOrEmpty(packageFamilyName) Then Return Path.Combine(localAppData, FolderName, FileName)
        Return Path.Combine(localAppData, "Packages", packageFamilyName, "LocalCache", "Local", FolderName, FileName)
    End Function

    ''' <summary>The distinct other machines among the established connections to the serving ports. This PC's own
    ''' connections (loopback, or its own address - the port check) are not devices.</summary>
    Friend Shared Function CountDevices(established As IEnumerable(Of (Local As IPEndPoint, Remote As IPEndPoint)),
                                        ports As ICollection(Of Integer)) As Integer
        Dim remotes As New HashSet(Of IPAddress)()
        For Each c In established
            If Not ports.Contains(c.Local.Port) Then Continue For
            Dim remote As IPAddress = Unmapped(c.Remote.Address)
            If IPAddress.IsLoopback(remote) OrElse remote.Equals(Unmapped(c.Local.Address)) Then Continue For
            remotes.Add(remote)
        Next
        Return remotes.Count
    End Function

    Private Shared Function Unmapped(address As IPAddress) As IPAddress
        Return If(address.IsIPv4MappedToIPv6, address.MapToIPv4(), address)
    End Function

    ''' <summary>The file's text (contract section 3). Nothing shared and nobody connected = no facts.</summary>
    Friend Shared Function BuildJson(processId As Integer, folders As Integer, devices As Integer, changedUtc As DateTime) As String
        Dim facts As New JsonArray()
        If folders > 0 OrElse devices > 0 Then
            Dim text As New JsonObject()
            For Each sentence In Localization.ProgramStateSentences(folders, devices)
                text.Add(sentence.Key, JsonValue.Create(sentence.Value))
            Next
            Dim fact As New JsonObject()
            fact.Add("id", JsonValue.Create("shared"))
            fact.Add("level", JsonValue.Create("none"))
            fact.Add("value", JsonValue.Create(String.Format(CultureInfo.InvariantCulture, "{0} / {1}", folders, devices)))
            fact.Add("text", text)
            fact.Add("changedUtc", JsonValue.Create(changedUtc.ToString("yyyy-MM-dd'T'HH':'mm':'ss'Z'", CultureInfo.InvariantCulture)))
            ' "folders" is a page `show --page` lists in `commands --json` (rule 8).
            Dim open As New JsonObject()
            open.Add("page", JsonValue.Create("folders"))
            fact.Add("open", open)
            facts.Add(fact)
        End If
        Dim root As New JsonObject()
        root.Add("schemaVersion", JsonValue.Create(1))
        root.Add("processId", JsonValue.Create(processId))
        root.Add("facts", facts)
        Return root.ToJsonString()
    End Function

    ''' <summary>Writes only when a count changed (or the file is gone). Throws on a failed write; the next call retries.</summary>
    Friend Function Publish(folders As Integer, devices As Integer, nowUtc As DateTime) As Boolean
        If folders = _folders AndAlso devices = _devices AndAlso File.Exists(_path) Then Return False
        Directory.CreateDirectory(Path.GetDirectoryName(_path))
        Dim temporary As String = _path & ".tmp"
        File.WriteAllText(temporary, BuildJson(_processId, folders, devices, nowUtc), New UTF8Encoding(False))
        If File.Exists(_path) Then
            File.Replace(temporary, _path, Nothing)
        Else
            File.Move(temporary, _path)
        End If
        _folders = folders
        _devices = devices
        Return True
    End Function

    Friend Sub Remove()
        File.Delete(_path)
        File.Delete(_path & ".tmp")
        _folders = -1
        _devices = -1
    End Sub
End Class
