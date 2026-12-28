#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic
Imports System.Text
Imports System.Text.Json

' REMOTE-CONTROL 0.6 rule 5: the clear payload of a command-request and its validation.
'
' The payload is what the binding (P4) gets out of a sealed box it opened. This file turns it into an immutable value or
' into ONE refusal of the closed set. What it checks needs no catalogue (size, shape, v, member types, time fields); the
' check of the verb and of its option names is the judge's, because it must come after the switch and the grants.

''' <summary>One member of the request's args: its name and the JSON text of its value. The value is data for the verb and
''' never for a log (rule 11), so no member of this type prints it.</summary>
Public NotInheritable Class RemoteControlArg

    Public ReadOnly Property Name As String

    ''' <summary>The value as JSON text (a string keeps its quotes). Handed to the verb, never logged.</summary>
    Public ReadOnly Property RawJson As String

    Public Sub New(name As String, rawJson As String)
        Me.Name = If(name, String.Empty)
        Me.RawJson = If(rawJson, "null")
    End Sub

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlArg)
    End Function

End Class

''' <summary>A request that passed the shape checks of rule 5.</summary>
Public NotInheritable Class RemoteControlRequest

    Public ReadOnly Property Verb As String

    ''' <summary>The controller's clock, UTC.</summary>
    Public ReadOnly Property IssuedAt As DateTimeOffset

    Public ReadOnly Property TtlSeconds As Integer
    Public ReadOnly Property Args As IReadOnlyList(Of RemoteControlArg)

    Public Sub New(verb As String, issuedAt As DateTimeOffset, ttlSeconds As Integer, args As IEnumerable(Of RemoteControlArg))
        Me.Verb = If(verb, String.Empty)
        Me.IssuedAt = issuedAt
        Me.TtlSeconds = ttlSeconds
        Dim list As New List(Of RemoteControlArg)()
        If args IsNot Nothing Then list.AddRange(args)
        Me.Args = list.AsReadOnly()
    End Sub

    Public ReadOnly Property ArgNames As IReadOnlyList(Of String)
        Get
            Dim names As New List(Of String)(Args.Count)
            For Each arg As RemoteControlArg In Args
                names.Add(arg.Name)
            Next
            Return names.AsReadOnly()
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return NameOf(RemoteControlRequest)
    End Function

End Class

''' <summary>What the parser returns: a request, or the one refusal that names why it is not one.</summary>
Public NotInheritable Class RemoteControlParseOutcome

    Public ReadOnly Property IsOk As Boolean
    Public ReadOnly Property Request As RemoteControlRequest
    Public ReadOnly Property Refusal As RemoteControlRefusal

    Private Sub New(request As RemoteControlRequest, refusal As RemoteControlRefusal)
        Me.Request = request
        Me.Refusal = refusal
        Me.IsOk = request IsNot Nothing
    End Sub

    Public Shared Function Ok(request As RemoteControlRequest) As RemoteControlParseOutcome
        If request Is Nothing Then Throw New ArgumentNullException(NameOf(request))
        Return New RemoteControlParseOutcome(request, Nothing)
    End Function

    Public Shared Function Refused(refusal As RemoteControlRefusal) As RemoteControlParseOutcome
        If refusal Is Nothing Then Throw New ArgumentNullException(NameOf(refusal))
        Return New RemoteControlParseOutcome(Nothing, refusal)
    End Function

    Public Overrides Function ToString() As String
        Return If(IsOk, "ok", Refusal.Token)
    End Function

End Class

Public Module RemoteControlRequestParser

    Private Const MemberV As String = "v"
    Private Const MemberVerb As String = "verb"
    Private Const MemberArgs As String = "args"
    Private Const MemberIssuedAt As String = "issuedAt"
    Private Const MemberTtl As String = "ttlSeconds"

    Public Function Parse(json As String) As RemoteControlParseOutcome
        If json Is Nothing Then Return RemoteControlParseOutcome.Refused(RemoteControlRefusal.BadArgument)
        Return Parse(Encoding.UTF8.GetBytes(json))
    End Function

    ''' <summary>Rule 5. Over 65536 bytes is too-large; not one JSON object, a wrong member type, an unknown or repeated member,
    ''' a ttl outside 10..600 or a bad issuedAt is bad-argument; v above 1 is schema (v below 1 or not an integer is
    ''' bad-argument). An unknown member is refused at every level, never ignored (section 3).</summary>
    Public Function Parse(clear As Byte()) As RemoteControlParseOutcome
        If clear Is Nothing OrElse clear.Length = 0 Then Return RemoteControlParseOutcome.Refused(RemoteControlRefusal.BadArgument)
        If clear.Length > RemoteControlLimits.PayloadMaxBytes Then Return RemoteControlParseOutcome.Refused(RemoteControlRefusal.TooLarge)

        Dim doc As JsonDocument = Nothing
        Try
            Dim options As New JsonDocumentOptions With {.MaxDepth = 16, .AllowTrailingCommas = False, .CommentHandling = JsonCommentHandling.Disallow}
            doc = JsonDocument.Parse(New ReadOnlyMemory(Of Byte)(clear), options)
        Catch ex As JsonException
            Return RemoteControlParseOutcome.Refused(RemoteControlRefusal.BadArgument)
        End Try

        Using doc
            Return ParseRoot(doc.RootElement)
        End Using
    End Function

    Private Function ParseRoot(root As JsonElement) As RemoteControlParseOutcome
        If root.ValueKind <> JsonValueKind.Object Then Return Bad()

        Dim members As New Dictionary(Of String, JsonElement)(StringComparer.Ordinal)
        For Each member As JsonProperty In root.EnumerateObject()
            If members.ContainsKey(member.Name) Then Return Bad()
            members.Add(member.Name, member.Value)
        Next

        Dim vElement As JsonElement = Nothing
        If Not members.TryGetValue(MemberV, vElement) Then Return Bad()
        Dim v As Integer
        If vElement.ValueKind <> JsonValueKind.Number OrElse Not vElement.TryGetInt32(v) Then Return Bad()
        If v > 1 Then Return RemoteControlParseOutcome.Refused(RemoteControlRefusal.Schema)
        If v < 1 Then Return Bad()

        For Each name As String In members.Keys
            If Not IsKnownMember(name) Then Return Bad()
        Next

        Dim verbElement As JsonElement = Nothing
        If Not members.TryGetValue(MemberVerb, verbElement) OrElse verbElement.ValueKind <> JsonValueKind.String Then Return Bad()
        Dim verb As String = verbElement.GetString()
        If String.IsNullOrEmpty(verb) OrElse verb.Length > RemoteControlLimits.MaxVerbLength OrElse HasControlCharacter(verb) Then Return Bad()

        Dim issuedElement As JsonElement = Nothing
        If Not members.TryGetValue(MemberIssuedAt, issuedElement) OrElse issuedElement.ValueKind <> JsonValueKind.String Then Return Bad()
        Dim issuedAt As DateTimeOffset
        If Not RemoteControlTime.TryParse(issuedElement.GetString(), issuedAt) Then Return Bad()

        Dim ttl As Integer = RemoteControlLimits.TtlDefaultSeconds
        Dim ttlElement As JsonElement = Nothing
        If members.TryGetValue(MemberTtl, ttlElement) Then
            If ttlElement.ValueKind <> JsonValueKind.Number OrElse Not ttlElement.TryGetInt32(ttl) Then Return Bad()
            If ttl < RemoteControlLimits.TtlMinSeconds OrElse ttl > RemoteControlLimits.TtlMaxSeconds Then Return Bad()
        End If

        Dim args As New List(Of RemoteControlArg)()
        Dim argsElement As JsonElement = Nothing
        If members.TryGetValue(MemberArgs, argsElement) Then
            If argsElement.ValueKind <> JsonValueKind.Object Then Return Bad()
            Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
            For Each arg As JsonProperty In argsElement.EnumerateObject()
                If Not seen.Add(arg.Name) Then Return Bad()
                args.Add(New RemoteControlArg(arg.Name, arg.Value.GetRawText()))
            Next
        End If

        Return RemoteControlParseOutcome.Ok(New RemoteControlRequest(verb, issuedAt, ttl, args))
    End Function

    Private Function IsKnownMember(name As String) As Boolean
        Return String.Equals(name, MemberV, StringComparison.Ordinal) OrElse
               String.Equals(name, MemberVerb, StringComparison.Ordinal) OrElse
               String.Equals(name, MemberArgs, StringComparison.Ordinal) OrElse
               String.Equals(name, MemberIssuedAt, StringComparison.Ordinal) OrElse
               String.Equals(name, MemberTtl, StringComparison.Ordinal)
    End Function

    Private Function HasControlCharacter(text As String) As Boolean
        For Each ch As Char In text
            If Char.IsControl(ch) Then Return True
        Next
        Return False
    End Function

    Private Function Bad() As RemoteControlParseOutcome
        Return RemoteControlParseOutcome.Refused(RemoteControlRefusal.BadArgument)
    End Function

End Module
#End If
