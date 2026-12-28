Option Strict On

Imports System
Imports System.IO
Imports System.Text
Imports Xunit
Imports fmsl.AppCommands

''' <summary>
''' FMSWIN-1360: the answer bound and the reply file, frozen byte for byte before the shared command library replaces
''' the code behind them. As in <see cref="AppCommandsWireSnapshotTests"/>, an expected text here never changes to suit
''' a library.
''' </summary>
Public Class AppCommandsReplySnapshotTests

    Private Const Id As String = "11111111-2222-3333-4444-555555555555"

    ''' <summary>JSON is written here with single quotes.</summary>
    Private Shared Function J(text As String) As String
        Return text.Replace("'"c, """"c)
    End Function

    Private Shared Function Answer(blob As String, command As String) As CommandResponse
        Dim data As New JsonObject()
        data.Add("blob", blob)
        Dim response As CommandResponse = CommandResponse.Done(Id, "ok", data)
        response.Command = command
        Return response
    End Function

    ''' <summary>The bytes left for the blob before the line reaches the bound.</summary>
    Private Shared Function Room(command As String) As Integer
        Return 65536 - Encoding.UTF8.GetByteCount(Answer(String.Empty, command).ToLine())
    End Function

    <Fact>
    Public Sub A_line_of_exactly_65536_bytes_is_sent_as_it_is_and_one_byte_more_is_replaced()
        Dim fits As CommandResponse = Answer(New String("x"c, Room("share list")), "share list")
        Assert.Equal(65536, Encoding.UTF8.GetByteCount(fits.ToBoundedLine("Too large.")))
        Assert.Equal(fits.ToLine(), fits.ToBoundedLine("Too large."))

        Dim over As CommandResponse = Answer(New String("x"c, Room("share list") + 1), "share list")
        Assert.Equal(J("{'schemaVersion':1,'requestId':'" & Id & "','command':'share list','status':'failed','verdict':'Failed'," &
                       "'exitCode':1,'reason':'response-too-large','message':'Too large.'}"), over.ToBoundedLine("Too large."))
    End Sub

    <Fact>
    Public Sub The_bound_counts_UTF_8_bytes_and_a_reply_without_a_command_gains_none()
        ' U+044F takes two bytes: half the room in characters still fits, one character more does not.
        Dim half As Integer = Room(Nothing) \ 2
        Dim fits As CommandResponse = Answer(New String(ChrW(&H44F), half), Nothing)
        Assert.Equal(fits.ToLine(), fits.ToBoundedLine("Too large."))
        Dim over As CommandResponse = Answer(New String(ChrW(&H44F), half + 1), Nothing)
        Assert.Equal(J("{'schemaVersion':1,'requestId':'" & Id & "','status':'failed','verdict':'Failed','exitCode':1," &
                       "'reason':'response-too-large','message':'Too large.'}"), over.ToBoundedLine("Too large."))
    End Sub

    <Fact>
    Public Sub The_reply_file_is_the_line_and_one_LF_in_UTF_8_without_a_mark_in_the_product_folder()
        Dim folder As String = "FMSWIN-1360-snapshot-" & Guid.NewGuid().ToString("N")
        Dim target As String = CommandFiles.ReplyPathFor(folder, Id)
        Dim directoryPath As String = Path.Combine(CommandFiles.AccountTempPath(), folder)
        Assert.Equal(Path.Combine(directoryPath, Id & ".reply.json"), target)
        Try
            ' The folder does not exist yet: the writer makes it, and a second write replaces the file whole.
            CommandFiles.WriteWholeText(target, "first" & ControlChars.Lf)
            CommandFiles.WriteWholeText(target, "a " & ChrW(&H44F) & ControlChars.Lf)
            Assert.Equal(New Byte() {&H61, &H20, &HD1, &H8F, &HA}, File.ReadAllBytes(target))
            Assert.Equal({target}, Directory.GetFileSystemEntries(directoryPath))
            Assert.True(CommandFiles.IsValidReplyFile(folder, target.ToUpperInvariant()))
        Finally
            If Directory.Exists(directoryPath) Then Directory.Delete(directoryPath, True)
        End Try
    End Sub
End Class
