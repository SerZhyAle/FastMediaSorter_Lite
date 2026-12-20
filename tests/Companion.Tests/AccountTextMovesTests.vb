Option Strict On

Imports System.Globalization
Imports System.Reflection
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Part 13-A2 of ticket FMSWIN-0393 (child FMSWIN-0402): the sentences and the order the account page computed inside
''' Share_Settings_Form and the two password windows are members of the text modules (<see cref="ExchangeJoinText"/>,
''' <see cref="ExchangeDeviceText"/>, <see cref="ExchangeDeviceListModel"/>), and the local join is <see cref="LocalJoinFlow"/>.
''' Nothing here opens a window or touches the network.</summary>
<Trait("Kind", "Unit")>
Public Class AccountTextMovesTests

    ' --- PolicyLongForm ---------------------------------------------------------------------------------------------

    <Fact>
    Public Sub PolicyLongForm_is_the_catalog_key_the_two_windows_carried()
        Assert.Equal(Localization.T("Пароль: не короче 10 символов, с заглавной латинской буквой, со строчной латинской буквой и с цифрой."),
                     ExchangeJoinText.PolicyLongForm())
    End Sub

    <Fact>
    Public Sub PolicyFailure_has_one_sentence_per_verdict()
        Assert.Equal(Localization.T("Пароль короче 10 символов."), ExchangeJoinText.PolicyFailure(ExchangePasswordPolicy.Verdict.TooShort))
        Assert.Equal(Localization.T("В пароле нет заглавной латинской буквы."), ExchangeJoinText.PolicyFailure(ExchangePasswordPolicy.Verdict.NoUpper))
        Assert.Equal(Localization.T("В пароле нет строчной латинской буквы."), ExchangeJoinText.PolicyFailure(ExchangePasswordPolicy.Verdict.NoLower))
        Assert.Equal(Localization.T("В пароле нет цифры."), ExchangeJoinText.PolicyFailure(ExchangePasswordPolicy.Verdict.NoDigit))
    End Sub

    ' --- AccountDeletion --------------------------------------------------------------------------------------------

    <Fact>
    Public Sub AccountDeletion_says_the_four_sentences_of_the_account_page()
        Assert.Equal(Localization.T("Учётная запись удалена."),
                     ExchangeDeviceText.AccountDeletion(New ExchangeAccountDeleteResult(ExchangeAccountDeleteOutcome.Deleted)))
        Assert.Equal(Localization.T("Сервер удалил учётную запись, но не удалось удалить все данные на этом ПК. Обратитесь в поддержку."),
                     ExchangeDeviceText.AccountDeletion(New ExchangeAccountDeleteResult(ExchangeAccountDeleteOutcome.CleanupIncomplete)))
        Assert.Equal(Localization.T("Пароль учётной записи не подошёл."),
                     ExchangeDeviceText.AccountDeletion(New ExchangeAccountDeleteResult(ExchangeAccountDeleteOutcome.Refused, ExchangeRefusal.BadCredentials)))
        Assert.Equal(Localization.T("Удаление не подтверждено. Проверьте подключение или обратитесь к оператору сервера."),
                     ExchangeDeviceText.AccountDeletion(New ExchangeAccountDeleteResult(ExchangeAccountDeleteOutcome.Unconfirmed)))
    End Sub

    <Fact>
    Public Sub AccountDeletion_rate_limit_reads_as_the_password_change_refusal_and_other_refusals_as_unconfirmed()
        Assert.Equal(ExchangePasswordChangeText.Failure(ExchangeRefusal.RateLimited),
                     ExchangeDeviceText.AccountDeletion(New ExchangeAccountDeleteResult(ExchangeAccountDeleteOutcome.Refused, ExchangeRefusal.RateLimited)))
        Dim unconfirmed As String = Localization.T("Удаление не подтверждено. Проверьте подключение или обратитесь к оператору сервера.")
        Assert.Equal(unconfirmed, ExchangeDeviceText.AccountDeletion(New ExchangeAccountDeleteResult(ExchangeAccountDeleteOutcome.Refused, ExchangeRefusal.Unknown)))
    End Sub

    ' --- Order ------------------------------------------------------------------------------------------------------

    Private Shared Function Status(deviceId As String) As ExchangeDeviceStatus
        Return New ExchangeDeviceStatus(True, ExchangeAgentState.Online, "", New String() {"directory"}, deviceId, "PC", "alice", "host:22022",
                                        ExchangeCertificateKind.None, "")
    End Function

    Private Shared Function Device(id As String, name As String, online As Boolean) As ExchangeDeviceRecord
        Return New ExchangeDeviceRecord("{}", id, name, "fms", "1", "windows", New List(Of String)(), If(online, "online", "offline"), "")
    End Function

    <Fact>
    Public Sub Order_puts_this_device_first_then_online_then_the_rest_by_name_without_case()
        Dim me_ As ExchangeDeviceRecord = Device("ME", "zeta", False)
        Dim onlineB As ExchangeDeviceRecord = Device("B", "bravo", True)
        Dim onlineA As ExchangeDeviceRecord = Device("A", "Alpha", True)
        Dim offlineC As ExchangeDeviceRecord = Device("C", "Charlie", False)
        Dim offlineD As ExchangeDeviceRecord = Device("D", "delta", False)

        Dim ordered As List(Of ExchangeDeviceRecord) = ExchangeDeviceListModel.Order(Status("ME"), {offlineD, onlineB, offlineC, me_, onlineA})

        Assert.Equal(New String() {"ME", "A", "B", "C", "D"}, ordered.Select(Function(d) d.DeviceId).ToArray())
    End Sub

    <Fact>
    Public Sub Order_leaves_the_caller_sequence_alone_and_accepts_an_empty_list()
        Dim input As ExchangeDeviceRecord() = {Device("B", "b", False), Device("A", "a", False)}
        Dim ordered As List(Of ExchangeDeviceRecord) = ExchangeDeviceListModel.Order(Status("X"), input)
        Assert.Equal("B", input(0).DeviceId)
        Assert.Equal("A", ordered(0).DeviceId)
        Assert.Empty(ExchangeDeviceListModel.Order(Status("X"), Array.Empty(Of ExchangeDeviceRecord)()))
    End Sub

    ' --- LastSeen ---------------------------------------------------------------------------------------------------

    <Fact>
    Public Sub LastSeen_of_an_empty_and_of_an_unparsable_value_is_empty()
        Assert.Equal("", ExchangeDeviceText.LastSeen(Nothing))
        Assert.Equal("", ExchangeDeviceText.LastSeen(""))
        Assert.Equal("", ExchangeDeviceText.LastSeen("not a time"))
    End Sub

    <Fact>
    Public Sub LastSeen_reads_an_iso_time_as_universal_and_writes_local_short_time()
        Dim expected As String = DateTimeOffset.Parse("2026-01-02T03:04:05Z", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal).
            ToLocalTime().ToString("g", CultureInfo.CurrentCulture)
        Assert.Equal(expected, ExchangeDeviceText.LastSeen("2026-01-02T03:04:05Z"))
        ' a time with no zone is read as universal, as the old FormatLastSeen did
        Assert.Equal(expected, ExchangeDeviceText.LastSeen("2026-01-02T03:04:05"))
    End Sub

    ' --- DeviceLastSeen (FMSWIN-0982) ---------------------------------------------------------------------------------

    <Fact>
    Public Sub DeviceLastSeen_of_an_online_device_is_empty_whatever_time_it_carries()
        Dim online As New ExchangeDeviceRecord("{}", "d1", "PC", "fms", "1", "windows", New List(Of String)(), "online", "2026-12-17T23:22:00Z")
        Assert.Equal("", ExchangeDeviceText.DeviceLastSeen(online))
    End Sub

    <Fact>
    Public Sub DeviceLastSeen_of_an_offline_device_keeps_the_formatted_time_and_an_empty_time_reads_as_nothing()
        Dim offline As New ExchangeDeviceRecord("{}", "d2", "Phone", "fms", "1", "windows", New List(Of String)(), "offline", "2026-01-02T03:04:05Z")
        Assert.Equal(ExchangeDeviceText.LastSeen("2026-01-02T03:04:05Z"), ExchangeDeviceText.DeviceLastSeen(offline))
        Dim silent As New ExchangeDeviceRecord("{}", "d3", "Watch", "fms", "1", "windows", New List(Of String)(), "offline", "")
        Assert.Equal("", ExchangeDeviceText.DeviceLastSeen(silent))
        Assert.Equal("", ExchangeDeviceText.DeviceLastSeen(Nothing))
    End Sub

    ' --- LocalJoinFlow ----------------------------------------------------------------------------------------------

    <Fact>
    Public Sub LocalJoinFlow_RunAsync_takes_the_sinks_of_the_spec_and_returns_a_task()
        Dim run As MethodInfo = GetType(LocalJoinFlow).GetMethod("RunAsync", BindingFlags.Static Or BindingFlags.NonPublic Or BindingFlags.Public)
        Assert.NotNull(run)
        Assert.Equal(GetType(Task), run.ReturnType)
        Dim p As ParameterInfo() = run.GetParameters()
        Assert.Equal(GetType(String), p(0).ParameterType)
        Assert.Equal(GetType(Action(Of String)), p(1).ParameterType)
        Assert.Equal(GetType(Action(Of Boolean)), p(2).ParameterType)
        Assert.Equal(GetType(Func(Of IReadOnlyList(Of String), Task(Of String))), p(3).ParameterType)
        For i As Integer = 4 To p.Length - 1
            Assert.True(p(i).IsOptional, "the sinks beyond the spec's four are optional")
        Next
    End Sub

    <Fact>
    Public Sub LocalJoinFlow_names_no_window_type()
        For Each m As MemberInfo In GetType(LocalJoinFlow).GetMembers(BindingFlags.Static Or BindingFlags.Instance Or BindingFlags.NonPublic Or BindingFlags.Public Or BindingFlags.DeclaredOnly)
            Dim method As MethodBase = TryCast(m, MethodBase)
            If method Is Nothing Then Continue For
            For Each prm As ParameterInfo In method.GetParameters()
                Assert.DoesNotContain("System.Windows", If(prm.ParameterType.FullName, ""))
            Next
        Next
    End Sub

End Class
