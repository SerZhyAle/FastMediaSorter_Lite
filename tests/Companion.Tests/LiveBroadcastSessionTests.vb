Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' FMSWIN-0393 stage 16-A1b: the live session as one class. The relay-consent decision, the three consent calls over one store, the
''' hand-out refusals of an idle controller, the password, the file counter and the QR picture.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class LiveBroadcastSessionTests

    Private Const Server As String = "example.net:443"
    Private Const Pin As String = "leaf1"

    Private Shared Function Store() As Dictionary(Of String, String)
        Return New Dictionary(Of String, String)()
    End Function

    Private Shared Function ReadOf(values As Dictionary(Of String, String)) As Func(Of String, String)
        Return Function(key) If(values.ContainsKey(key), values(key), "")
    End Function

    Private Shared Function WriteTo(values As Dictionary(Of String, String)) As Action(Of String, String)
        Return Sub(key, value) values(key) = value
    End Function

    Private Shared Function Decide(password As String, hasAgent As Boolean, canSeal As Boolean, values As Dictionary(Of String, String)) As RelayConsentNeed
        Return LiveBroadcastSession.Decide(password, hasAgent, Function() canSeal, Function() Tuple.Create(Server, Pin), ReadOf(values), WriteTo(values))
    End Function

    ' ---------------------------------------------------------------- the relay consent

    <Fact>
    Public Sub No_question_while_a_link_password_is_set()
        Assert.Null(Decide("secret", True, True, Store()))
    End Sub

    <Fact>
    Public Sub No_question_without_an_exchange_agent()
        Dim called As Boolean
        Dim need = LiveBroadcastSession.Decide("", False, Function()
                                                              called = True
                                                              Return True
                                                          End Function,
            Function() Tuple.Create(Server, Pin), ReadOf(Store()), WriteTo(Store()))
        Assert.Null(need)
        Assert.False(called, "the agent is not asked when there is none")
    End Sub

    <Fact>
    Public Sub No_question_when_the_agent_cannot_seal()
        Assert.Null(Decide("", True, False, Store()))
    End Sub

    <Fact>
    Public Sub No_question_when_the_consent_is_given_and_one_when_it_is_due()
        Dim values = Store()
        Dim need As RelayConsentNeed = Decide("", True, True, values)
        Assert.NotNull(need)
        Assert.Equal(Server, need.Server)
        Assert.Equal(Pin, need.Pin)
        Assert.Empty(values)
        need.Remember()
        Assert.Single(values)
        Assert.Null(Decide("", True, True, values))
    End Sub

    <Fact>
    Public Sub IsGiven_Remember_and_Accept_agree_on_one_store()
        Dim values = Store()
        Dim read = ReadOf(values)
        Dim write = WriteTo(values)
        Assert.False(ExchangeRelayConsent.IsGiven(Server, Pin, read))
        ExchangeRelayConsent.Remember(Server, Pin, write)
        Assert.True(ExchangeRelayConsent.IsGiven(Server, Pin, read))
        Assert.True(ExchangeRelayConsent.IsGiven(Server.ToUpperInvariant(), Pin, read))
        Assert.False(ExchangeRelayConsent.IsGiven(Server, "leaf2", read))

        ' Accept sees what Remember wrote without asking, and writes what IsGiven reads
        Dim asked As Integer
        Assert.True(ExchangeRelayConsent.Accept(Server, Pin, read, write, Function()
                                                                              asked += 1
                                                                              Return False
                                                                          End Function))
        Assert.Equal(0, asked)
        Assert.True(ExchangeRelayConsent.Accept("other.net:443", Pin, read, write, Function() True))
        Assert.True(ExchangeRelayConsent.IsGiven("other.net:443", Pin, read))
        Assert.Equal(2, values.Count)
    End Sub

    <Fact>
    Public Sub A_blank_server_needs_no_consent_and_records_none()
        Dim values = Store()
        Assert.True(ExchangeRelayConsent.IsGiven("  ", Pin, ReadOf(values)))
        ExchangeRelayConsent.Remember("", Pin, WriteTo(values))
        Assert.Empty(values)
    End Sub

    ' ---------------------------------------------------------------- the hand-out and the rest

    <Fact>
    Public Sub CopyLink_and_CopyCode_return_the_hand_off_refusal_when_nothing_is_on_air()
        Dim refusal As String = LiveStartRefusals.HandOffRefusal(Nothing)
        Assert.False(String.IsNullOrWhiteSpace(refusal))
        Assert.Equal(refusal, LiveBroadcastSession.Current.CopyLink())
        Assert.Equal(refusal, LiveBroadcastSession.Current.CopyCode())
        Assert.Equal(refusal, LiveBroadcastSession.Current.WriteFile(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "fms-never-written.fmsbcast")))
        Assert.Null(LiveBroadcastSession.Current.QrImage())
    End Sub

    <Fact>
    Public Sub NewPassword_has_eight_characters()
        For i As Integer = 1 To 20
            Assert.Equal(8, LiveBroadcastSession.NewPassword().Length)
        Next
    End Sub

    <Fact>
    Public Sub QrPng_renders_a_png()
        Dim bytes As Byte() = QrPng.Render("x")
        Assert.True(bytes.Length > 8)
        Assert.Equal(New Byte() {&H89, &H50, &H4E, &H47, &HD, &HA, &H1A, &HA}, bytes.Take(8).ToArray())
    End Sub

    <Fact>
    Public Sub NextFileName_increments()
        Dim state As LiveSessionState = LiveSessionState.Current
        Dim saved As Integer = state.FileNumber
        Try
            state.FileNumber = 4
            Assert.Equal(LiveProducerDescriptorWriter.FileName(5), LiveBroadcastSession.Current.NextFileName())
            Assert.Equal(LiveProducerDescriptorWriter.FileName(6), LiveBroadcastSession.Current.NextFileName())
            Assert.Equal(6, state.FileNumber)
        Finally
            state.FileNumber = saved
        End Try
    End Sub

    <Fact>
    Public Sub The_session_file_never_reads_the_record_descriptor()
        Dim code As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("Core\LiveBroadcastSession.vb"))
        Assert.DoesNotContain("RecordDescriptorJson", code)
    End Sub

End Class
