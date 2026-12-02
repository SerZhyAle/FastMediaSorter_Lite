Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Reflection
Imports System.Windows.Forms
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' Ticket 239 CR-15 (LIVE-BROADCAST item M), the window's half: the link, the code and the file are built from the ONE hand-out
''' descriptor the controller made (<c>LiveProducerState.DescriptorJson</c> / <c>BarcodeText</c>), never from the account's own record;
''' when that hand-out is empty (no password and no LAN endpoint) the window says so in one line and asks for a password instead of
''' copying a blank link; the password box carries a hint of what the password does. The descriptor side is held by
''' Lite.Tests.LiveProducerHandOutTests and the controller tests.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class LiveProducerHandOffWindowTests

    Private Const HintKey As String ="Без пароля ссылка, код и файл содержат только адрес в вашей сети. Чтобы передать трансляцию за пределы сети, задайте пароль."

    ' ---------------------------------------------------------------- the refusal line

    <Fact>
    Public Sub A_state_with_a_hand_out_has_no_refusal()
        Dim state As New LiveProducerState With {.Running = True, .DescriptorJson = "{""schemaVersion"":1}", .BarcodeText = "FMSBCAST1:AAAA"}
        Assert.Equal("", LiveStartRefusals.HandOffRefusal(state))
    End Sub

    <Fact>
    Public Sub An_empty_hand_out_is_refused_with_one_line_never_copied_as_a_blank_link()
        Dim refusal As String = LiveStartRefusals.HandOffRefusal(New LiveProducerState With {.Running = True, .HandOffWithheld = True})
        Assert.False(String.IsNullOrWhiteSpace(refusal))
        Assert.DoesNotContain(vbLf, refusal)
        Assert.DoesNotContain(vbCr, refusal)

        ' either half missing is as good as both missing; a missing state too
        Assert.Equal(refusal, LiveStartRefusals.HandOffRefusal(New LiveProducerState With {.DescriptorJson = "{}", .BarcodeText = ""}))
        Assert.Equal(refusal, LiveStartRefusals.HandOffRefusal(New LiveProducerState With {.DescriptorJson = "", .BarcodeText = "FMSBCAST1:AAAA"}))
        Assert.Equal(refusal, LiveStartRefusals.HandOffRefusal(Nothing))
    End Sub

    <Fact>
    Public Sub The_refusal_and_the_password_hint_are_translated_into_all_13_languages()
        Dim saved As String = Localization.CurrentCode
        Try
            Assert.Equal(13, Localization.Codes.Length)
            Dim refusals As New HashSet(Of String)(StringComparer.Ordinal)
            Dim hints As New HashSet(Of String)(StringComparer.Ordinal)
            For Each code As String In Localization.Codes
                Localization.CurrentCode = code
                Dim refusal As String = LiveStartRefusals.HandOffRefusal(Nothing)
                Dim hintText As String = Localization.T(HintKey)
                Assert.False(String.IsNullOrWhiteSpace(refusal), code)
                Assert.False(String.IsNullOrWhiteSpace(hintText), code)
                Assert.DoesNotContain("...", refusal)
                Assert.DoesNotContain("...", hintText)
                If code <> "ru" Then Assert.NotEqual(HintKey, hintText)
                Assert.True(refusals.Add(refusal), code & ": the refusal repeats another language")
                Assert.True(hints.Add(hintText), code & ": the hint repeats another language")
            Next
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

    ' ---------------------------------------------------------------- the window

    <Fact>
    Public Sub Link_password_validation_counts_unicode_scalars_and_rejects_controls()
        Dim supplementary As String = Char.ConvertFromUtf32(&H1F680)
        Dim password As String = String.Concat(Enumerable.Repeat(supplementary, 64))

        Assert.True(LiveBroadcastController.IsValidLinkPassword("x"))
        Assert.True(LiveBroadcastController.IsValidLinkPassword(" x "))
        Assert.True(LiveBroadcastController.IsValidLinkPassword(password))
        Assert.False(LiveBroadcastController.IsValidLinkPassword(password & "x"))
        Assert.False(LiveBroadcastController.IsValidLinkPassword(""))
        Assert.False(LiveBroadcastController.IsValidLinkPassword("a" & ChrW(&H85)))
        Assert.False(LiveBroadcastController.IsValidLinkPassword("a" & vbTab))
        Assert.False(LiveBroadcastController.IsValidLinkPassword("a" & ChrW(&HD800)))
    End Sub

    ' ---------------------------------------------------------------- the source

    <Fact>
    Public Sub The_three_channels_hand_out_the_hand_out_descriptor_and_never_the_account_record()
        ' FMSWIN-0393 16-A1b: the four channels moved from the window into the session; the window's handlers only show its sentence.
        Dim code As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("Core\LiveBroadcastSession.vb"))
        For Each declaration As String In {"Friend Function CopyLink(", "Friend Function CopyCode(", "Friend Function WriteFile(", "Friend Function QrImage("}
            Dim body As String = ExchangeTestSupport.MethodBody(code, declaration)
            Assert.Contains("HandOffReady(state)", body)
            Assert.DoesNotContain("RecordDescriptorJson", body)
            Dim gate As Integer = body.IndexOf("HandOffReady(state)", StringComparison.Ordinal)
            Dim use As Integer = Math.Max(body.IndexOf("state.BarcodeText", StringComparison.Ordinal), body.IndexOf("state.DescriptorJson", StringComparison.Ordinal))
            Assert.True(use > gate, declaration & ": the hand-out is used before it is checked")
        Next
    End Sub

    <Fact>
    Public Sub Only_the_cast_to_the_accounts_own_devices_may_read_the_record_descriptor()
        ' Casting goes to another device of the SAME account through the exchange, like the directory record; it is not a hand-off.
        ' The cast is LiveCastFlow's (16-A1b); the session and the page must not read the record descriptor at all.
        Dim cast As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource("Core\LiveCastFlow.vb"))
        Dim offenders As New List(Of String)()
        offenders.AddRange(cast.Split({vbLf}, StringSplitOptions.None).
            Where(Function(line) line.Contains("RecordDescriptorJson") AndAlso Not line.Contains("GetCastCandidates")))
        For Each other As String In {"Core\LiveBroadcastSession.vb", "Ui\Pages\LivePage.vb"}
            Dim text As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource(other))
            offenders.AddRange(text.Split({vbLf}, StringSplitOptions.None).Where(Function(line) line.Contains("RecordDescriptorJson")))
        Next
        Assert.True(offenders.Count = 0, "the record descriptor is read outside the cast: " & String.Join(" | ", offenders))
    End Sub

End Class
