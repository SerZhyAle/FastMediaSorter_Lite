#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Threading

' FMSWIN-0387 P3: the requests that wait for the person's answer (REMOTE-CONTROL rule 10), held once per program so that the consent window
' and T2 of the External control window answer ONE request together (WINDOW.md section 4 "T2": answering in either answers both, and the row
' goes). Pure: no WinForms, no registry, no clock, no timer. The program's consent prompt (RemoteConsentPrompt) is the only writer of
' entries; the External control window reads Snapshot, answers through Answer and listens to Changed.
'
' Rules this file keeps:
'   * The first answer wins. Answer takes the entry out of the list under the lock and only then runs the completion callback, outside the
'     lock, so a second answer of the other surface finds nothing and is ignored; a callback never runs twice.
'   * Remove (a timeout, a withdrawal, the program closing) takes an entry out WITHOUT answering it: its callback is not run, because the
'     one who removes it already knows the outcome (the host decided; the 60 seconds are decided in one place, the command host).
'   * Changed is raised after every real change, never under the lock and never for an unknown id. A subscriber may be on any thread.
'
' Whole-file "#If Not NETFRAMEWORK": the feature is not in the x86 fallback, and no net48 project lists this file.

''' <summary>One request that waits for the person's answer (REMOTE-CONTROL rule 10), with the words of the prompt already composed by the
''' program that holds it: WINDOW.md section 5 (title, what is asked, the kind line). T2 of the window shows one row per such request.</summary>
Public NotInheritable Class ExternalControlPendingRequest

    ''' <summary>The key of the request, for <see cref="IExternalControlPending.Answer"/>.</summary>
    Public ReadOnly Property Id As String

    ''' <summary>The title line: <c>prompt-title</c> with the device name and the program.</summary>
    Public ReadOnly Property Title As String

    ''' <summary>What is asked: the verb's summary and its arguments.</summary>
    Public ReadOnly Property Detail As String

    ''' <summary>The kind line: <c>prompt-kind</c> with the class name.</summary>
    Public ReadOnly Property Kind As String

    ''' <summary>Optional custom caption for the affirmative Allow button (empty = default Allow label).</summary>
    Public ReadOnly Property AllowLabel As String

    Public Sub New(id As String, title As String, detail As String, kind As String, Optional allowLabel As String = "")
        Me.Id = If(id, String.Empty)
        Me.Title = If(title, String.Empty)
        Me.Detail = If(detail, String.Empty)
        Me.Kind = If(kind, String.Empty)
        Me.AllowLabel = If(allowLabel, String.Empty)
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExternalControlPendingRequest)
    End Function

End Class

''' <summary>The open requests of this program as T2 reads them. <see cref="ExternalControlPendingList"/> implements it next to the consent
''' prompt, so that the prompt and the row of the window answer one request together (WINDOW.md T2).</summary>
Public Interface IExternalControlPending

    ''' <summary>The requests that wait now, oldest first. A copy: the caller may keep it.</summary>
    Function Snapshot() As IReadOnlyList(Of ExternalControlPendingRequest)

    ''' <summary>Answers one open request: <c>allow</c> true is Allow, false is Decline. A request that is no longer open is ignored.</summary>
    Sub Answer(id As String, allow As Boolean)

    ''' <summary>A request opened, was answered or expired. Raised on any thread; a handler does not block.</summary>
    Event Changed As EventHandler

End Interface

''' <summary>The registry of the open requests of one program (see the header of this file).</summary>
Public NotInheritable Class ExternalControlPendingList
    Implements IExternalControlPending

    Private NotInheritable Class Entry
        Public ReadOnly Request As ExternalControlPendingRequest
        Public ReadOnly Complete As Action(Of Boolean)

        Public Sub New(request As ExternalControlPendingRequest, complete As Action(Of Boolean))
            Me.Request = request
            Me.Complete = complete
        End Sub
    End Class

    Private Shared ReadOnly Instance As New ExternalControlPendingList()

    Private ReadOnly _gate As New Object()
    Private ReadOnly _entries As New List(Of Entry)()
    Private _last As Long

    ''' <summary>The list of this process: the consent prompt of the program writes it and the program's External control window reads it. A
    ''' test makes its own instance with <c>New</c>.</summary>
    Public Shared ReadOnly Property Current As ExternalControlPendingList
        Get
            Return Instance
        End Get
    End Property

    Public Event Changed As EventHandler Implements IExternalControlPending.Changed

    ''' <summary>Opens a request and returns its id. <paramref name="complete"/> is called ONCE, with the answer, by the first
    ''' <see cref="Answer"/> of that id; it never runs for a request that <see cref="Remove"/> took out. It runs on the answering thread
    ''' and does not block.</summary>
    Public Function Add(title As String, detail As String, kind As String, complete As Action(Of Boolean),
                        Optional allowLabel As String = "") As String
        If complete Is Nothing Then Throw New ArgumentNullException(NameOf(complete))
        Dim id As String = "r" & Interlocked.Increment(_last).ToString(CultureInfo.InvariantCulture)
        SyncLock _gate
            _entries.Add(New Entry(New ExternalControlPendingRequest(id, title, detail, kind, allowLabel), complete))
        End SyncLock
        RaiseChanged()
        Return id
    End Function

    ''' <summary>Takes a request out without answering it (it timed out, was withdrawn or the program ends). False when it was not open.</summary>
    Public Function Remove(id As String) As Boolean
        If Take(id) Is Nothing Then Return False
        RaiseChanged()
        Return True
    End Function

    ''' <summary>The first answer of the id completes the request and removes it; a later answer, or an unknown id, does nothing.</summary>
    Public Sub Answer(id As String, allow As Boolean) Implements IExternalControlPending.Answer
        Dim taken As Entry = Take(id)
        If taken Is Nothing Then Return
        Try
            taken.Complete.Invoke(allow)
        Finally
            RaiseChanged()
        End Try
    End Sub

    Public Function Snapshot() As IReadOnlyList(Of ExternalControlPendingRequest) Implements IExternalControlPending.Snapshot
        SyncLock _gate
            Dim copy As New List(Of ExternalControlPendingRequest)(_entries.Count)
            For Each item As Entry In _entries
                copy.Add(item.Request)
            Next
            Return copy.AsReadOnly()
        End SyncLock
    End Function

    ''' <summary>True while the id is open.</summary>
    Public Function IsOpen(id As String) As Boolean
        If String.IsNullOrEmpty(id) Then Return False
        SyncLock _gate
            For Each item As Entry In _entries
                If String.Equals(item.Request.Id, id, StringComparison.Ordinal) Then Return True
            Next
        End SyncLock
        Return False
    End Function

    Private Function Take(id As String) As Entry
        If String.IsNullOrEmpty(id) Then Return Nothing
        SyncLock _gate
            For index As Integer = 0 To _entries.Count - 1
                If String.Equals(_entries(index).Request.Id, id, StringComparison.Ordinal) Then
                    Dim found As Entry = _entries(index)
                    _entries.RemoveAt(index)
                    Return found
                End If
            Next
        End SyncLock
        Return Nothing
    End Function

    Private Sub RaiseChanged()
        RaiseEvent Changed(Me, EventArgs.Empty)
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(ExternalControlPendingList)
    End Function

End Class
#End If
