Option Strict On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Reflection
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Part 13-C2 of ticket FMSWIN-0393 (child FMSWIN-0402): the Drive page's model, the result line it moved into
''' <see cref="DriveChannelText"/> and the shared byte formatter. No host is built here and nothing reaches Drive: the rows are
''' made by hand and the host function counts its calls.</summary>
<Collection(UiLanguageCollection.Name)>
<Trait("Kind", "Unit")>
Public Class DrivePageModelTests

    ' --- DriveChannelText.Result ---------------------------------------------------------------------------------

    ' The state travels as its number: a public test method cannot name the Friend enum.
    <Theory>
    <InlineData(CInt(DriveChannelState.SigningIn))>
    <InlineData(CInt(DriveChannelState.SigningOut))>
    Public Sub While_a_sign_in_or_out_runs_there_is_no_result_line_and_the_host_is_not_read(state As Integer)
        ' a host of Nothing would throw if it were read: the running states answer before that
        Assert.Equal("", DriveChannelText.Result(Nothing, CType(state, DriveChannelState)))
    End Sub

    ' --- ByteSizeText --------------------------------------------------------------------------------------------

    ''' <summary>The four strings the old <c>FormatBytes</c> of the settings partial returned under the invariant culture, written
    ''' down before its body moved; the forwarder still answers them.</summary>
    <Theory>
    <InlineData(0L, "0 B")>
    <InlineData(1023L, "1023 B")>
    <InlineData(1024L, "1.0 KB")>
    <InlineData(5L * 1024L * 1024L * 1024L, "5120.0 MB")>
    Public Sub A_byte_count_reads_as_it_did_before_the_move(bytes As Long, expected As String)
        WithCulture(CultureInfo.InvariantCulture,
            Sub()
                Assert.Equal(expected, ByteSizeText.Format(bytes))
                Assert.Equal(expected, OldFormatBytes(bytes))
            End Sub)
    End Sub

    <Fact>
    Public Sub A_byte_count_is_written_in_the_culture_of_the_interface()
        WithCulture(CultureInfo.GetCultureInfo("ru-RU"),
            Sub()
                Assert.Equal("1,5 KB", ByteSizeText.Format(1536L))
                Assert.Equal("1,5 MB", ByteSizeText.Format(1536L * 1024L))
            End Sub)
    End Sub

    ' --- DrivePageModel: the rows and their diff -----------------------------------------------------------------

    <Theory>
    <InlineData(CInt(DriveChannelState.SignedIn), 2)>
    <InlineData(CInt(DriveChannelState.Unavailable), 2)>
    <InlineData(CInt(DriveChannelState.SignedOut), 0)>
    <InlineData(CInt(DriveChannelState.NotConfigured), 0)>
    <InlineData(CInt(DriveChannelState.SigningIn), 0)>
    <InlineData(CInt(DriveChannelState.SigningOut), 0)>
    Public Sub The_queue_shows_rows_only_to_a_signed_in_pc(state As Integer, expected As Integer)
        Dim channel As DriveChannelState = CType(state, DriveChannelState)
        Dim view As New DriveQueueView({RowOf("a", DriveQueueRole.Sent), RowOf("b", DriveQueueRole.Waiting)}, 0, 0)
        Assert.Equal(expected, DrivePageModel.RowsOf(channel, view).Count)
        Assert.Empty(DrivePageModel.RowsOf(channel, Nothing))
    End Sub

    <Fact>
    Public Sub The_keys_name_each_row_in_order_and_only_a_real_change_counts()
        Dim rows As IReadOnlyList(Of DriveQueueRow) = {RowOf("a", DriveQueueRole.Sent), RowOf("b", DriveQueueRole.Received)}
        Dim keys As IReadOnlyList(Of String) = DrivePageModel.KeysOf(rows)
        Assert.Equal(2, keys.Count)
        Assert.Equal(rows(0).Key, keys(0))
        Assert.Equal(rows(1).Key, keys(1))

        Assert.True(DrivePageModel.SameKeys(keys, DrivePageModel.KeysOf({RowOf("a", DriveQueueRole.Sent), RowOf("b", DriveQueueRole.Received)})))
        ' the same packet in another role is another row; another order is another list
        Assert.False(DrivePageModel.SameKeys(keys, DrivePageModel.KeysOf({RowOf("a", DriveQueueRole.Sent), RowOf("b", DriveQueueRole.Waiting)})))
        Assert.False(DrivePageModel.SameKeys(keys, DrivePageModel.KeysOf({RowOf("b", DriveQueueRole.Received), RowOf("a", DriveQueueRole.Sent)})))
        Assert.False(DrivePageModel.SameKeys(keys, DrivePageModel.KeysOf({RowOf("a", DriveQueueRole.Sent)})))
        ' a list never drawn and a list of no rows are the same: an empty first round redraws nothing, as before
        Assert.Empty(DrivePageModel.KeysOf(Array.Empty(Of DriveQueueRow)()))
        Assert.Empty(DrivePageModel.KeysOf(Nothing))
        Assert.True(DrivePageModel.SameKeys(Nothing, Array.Empty(Of String)()))
        Assert.False(DrivePageModel.SameKeys(Nothing, keys))
    End Sub

    ' --- DrivePageModel: the host is read only when a member needs it --------------------------------------------

    <Fact>
    Public Async Function Building_subscribing_and_asking_the_flag_never_read_the_host() As Task
        Dim reads As Integer = 0
        Dim model As New DrivePageModel(
            Function() As DriveChannelHost
                reads += 1
                Return Nothing
            End Function)
        Dim heard As Integer = 0
        Dim subscription As IDisposable = model.Subscribe(Sub() heard += 1)
        Assert.False(model.Deleting)
        subscription.Dispose()
        subscription.Dispose()
        Assert.Equal(0, reads)
        Assert.Equal(0, heard)
        ' a delete of no row is refused before the host is asked, and the flag stays down
        Await Assert.ThrowsAsync(Of ArgumentNullException)(Function() model.DeleteAsync(Nothing, CancellationToken.None))
        Assert.False(model.Deleting)
        Assert.Equal(0, reads)
    End Function

    <Fact>
    Public Sub A_model_needs_a_host_function_and_a_subscriber_needs_a_callback()
        Assert.Throws(Of ArgumentNullException)(Function() New DrivePageModel(Nothing))
        Dim model As New DrivePageModel(Function() Nothing)
        Assert.Throws(Of ArgumentNullException)(Function() model.Subscribe(Nothing))
    End Sub

    ' --- helpers --------------------------------------------------------------------------------------------------

    Private Shared Function RowOf(folderId As String, role As DriveQueueRole) As DriveQueueRow
        Dim noParents As IReadOnlyList(Of String) = Array.Empty(Of String)()
        Dim noProperties As IReadOnlyDictionary(Of String, String) = New Dictionary(Of String, String)()
        Dim folder As New ExchangeDriveFile(folderId, "packet", "application/vnd.google-apps.folder", 0L, "", "", noParents, noProperties)
        Dim manifest As New ExchangeDriveFile(folderId & "-manifest", "manifest.json", "application/json", 10L, "", "", noParents, noProperties)
        Dim packet As New ExchangeDrivePacket(folder, manifest, New ExchangeDrivePacketManifest(), Array.Empty(Of ExchangeDriveFile)(),
                                              ExchangeDriveAddress.Anyone, False)
        Return New DriveQueueRow(packet, role)
    End Function

    ''' <summary>The settings partial's own formatter, which forwards to <see cref="ByteSizeText.Format"/> since 13-C2.</summary>
    Private Shared Function OldFormatBytes(bytes As Long) As String
        Dim method As MethodInfo = GetType(Share_Settings_Form).GetMethod("FormatBytes", BindingFlags.NonPublic Or BindingFlags.Static)
        Assert.NotNull(method)
        Return DirectCast(method.Invoke(Nothing, New Object() {bytes}), String)
    End Function

    Private Shared Sub WithCulture(culture As CultureInfo, body As Action)
        Dim saved As CultureInfo = CultureInfo.CurrentCulture
        CultureInfo.CurrentCulture = culture
        Try
            body.Invoke()
        Finally
            CultureInfo.CurrentCulture = saved
        End Try
    End Sub

End Class
