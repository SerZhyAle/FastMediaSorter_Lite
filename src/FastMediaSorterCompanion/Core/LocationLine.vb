Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Friend Module LocationLine
    Friend Const LivePageId As String = "live"
    Friend Const BroadcastsWindowId As String = "broadcasts-window"

    ' The first two entries are the product part and the page within it. Captions are resolved
    ' on demand because settings can switch language while the window is open.
    Private ReadOnly Locations As New Dictionary(Of String, (Part As String, Page As Func(Of String))) From {
        {"startup", ("", Function() Localization.T("Общие"))},
        {"network", ("sftp", Function() Localization.T("Сеть"))},
        {"hosting", ("sftp", Function() Localization.T("Хостинг"))},
        {"exchange", ("local-exchange", Function() ExchangeText.Title())},
        {"exchange-account", ("sharing", Function() ExchangeDeviceText.GroupTitle())},
        {"remote-exchange", ("", Function() Localization.T("Администрирование сервера обмена"))},
        {"drive", ("sharing", Function() DriveChannelText.PageTitle())},
        {"scheduled", ("scheduled", Function() Localization.T("Файловые операции по расписанию"))},
        {LivePageId, ("sharing", Function() Localization.T("Живая трансляция"))},
        {"help", ("", Function() Localization.T("Справка"))},
        {BroadcastsWindowId, ("sharing", Function() Localization.T("Трансляции для StreamsPlayer"))}
    }

    Friend Function PageCaption(pageId As String) As String
        Return Locations(pageId).Page.Invoke()
    End Function

    Friend Function ForPage(pageId As String, Optional groupCaption As String = Nothing) As String
        Dim location = Locations(pageId)
        Dim segments As New List(Of String)()
        Select Case location.Part
            Case "sftp"
                segments.Add(OverviewState.GroupTitle(OverviewGroup.LocalSharing))
                segments.Add(Localization.T("Папки для телефона (SFTP)"))
                segments.Add(location.Page.Invoke())
            Case "sharing"
                segments.Add(OverviewState.GroupTitle(OverviewGroup.LocalSharing))
                segments.Add(location.Page.Invoke())
            Case "scheduled"
                segments.Add(OverviewState.GroupTitle(OverviewGroup.ScheduledOperations))
            Case "local-exchange"
                segments.Add(OverviewState.GroupTitle(OverviewGroup.ExchangeServer))
            Case Else
                segments.Add(ProductNames.ShareManager)
                segments.Add(location.Page.Invoke())
        End Select
        If Not String.IsNullOrEmpty(groupCaption) AndAlso Not segments.Contains(groupCaption) Then
            segments.Add(groupCaption)
        End If
        Return String.Join(" " & ChrW(&H203A) & " ", segments)
    End Function
End Module
