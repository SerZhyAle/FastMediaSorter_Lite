#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Friend NotInheritable Class ManagerListingText
    Private Sub New()
    End Sub

    Friend Shared Function Describe(result As ManagerListingResult) As String
        Select Case result.Status
            Case ManagerStatusKind.Denied, ManagerStatusKind.Disconnected
                If result.Failure IsNot Nothing Then
                    Dim reason As String = ResourceMessages.ForFailure(result.Failure)
                    If Not String.IsNullOrWhiteSpace(reason) Then Return reason
                End If
                Return If(result.Status = ManagerStatusKind.Denied,
                          Localization.T("Нет доступа к папке"), Localization.T("Нет связи с ресурсом"))
            Case ManagerStatusKind.Missing
                Return Localization.T("Папка не найдена")
            Case ManagerStatusKind.NotADirectory
                Return Localization.T("Это не папка")
            Case ManagerStatusKind.Cancelled
                Return Localization.T("Чтение папки отменено")
            Case ManagerStatusKind.OutsideRoot
                Return Localization.T("Путь выходит за пределы этого места")
            Case ManagerStatusKind.SignInNeeded
                Return Localization.T("Для этого ресурса нужен пароль - подключитесь к нему в главном окне")
            Case ManagerStatusKind.HostKeyUnknown
                Return Localization.T("Ключ сервера не подтверждён - подключитесь к нему в главном окне")
            Case ManagerStatusKind.Truncated
                Return Localization.T("Показана только часть папки - список неполный")
            Case Else
                Return Localization.T("Это место недоступно")
        End Select
    End Function
End Class
#End If
