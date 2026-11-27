#If Not NETFRAMEWORK Then
Friend NotInheritable Class ResourceCredentialRules
    Private Sub New()
    End Sub

    Friend Shared Function Check(secret As String, pinMode As Boolean) As String
        If Not String.IsNullOrEmpty(secret) Then Return Nothing
        Return If(pinMode, Localization.T("Введите PIN-код"), Localization.T("Введите пароль"))
    End Function

    Friend Shared Function RetryLine(pinMode As Boolean) As String
        Return If(pinMode, Localization.T("PIN-код не подошёл. Введите его ещё раз."),
                  Localization.T("Пароль не подошёл. Введите его ещё раз."))
    End Function
End Class
#End If
