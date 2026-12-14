Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic

''' <summary>
''' The tray tooltip as a function of the snapshot (structure/sm-shell.md 7.4; specs 10-A3, 10-F). A notification-area
''' tooltip holds 63 characters at most and a longer text throws, so the text is composed from segments in a
''' fixed priority and whole segments are dropped from the end until it fits; only the head may be shortened
''' (ending with "..", the house form), and of a broadcast only the source name is trimmed. Pure.
''' </summary>
Friend Module TrayText

    ''' <summary>The longest text <c>NotifyIcon.Text</c> accepts.</summary>
    Friend Const MaxLength As Integer = 63

    ''' <summary>The tooltip for <paramref name="snapshot"/>. While a clipboard operation runs its progress words
    ''' alone are the tooltip (<paramref name="operationWords"/>); the composed text returns when it ends.</summary>
    Friend Function Tooltip(snapshot As ManagerSnapshot, Optional operationWords As String = Nothing) As String
        If Not String.IsNullOrWhiteSpace(operationWords) Then Return Compose({operationWords})
        If snapshot Is Nothing Then Return Compose({ProductNames.ShareManager})
        Select Case snapshot.Tray
            Case TrayState.OnAir
                Return OnAirText(snapshot)
            Case TrayState.Sharing
                Return Compose(SharingSegments(snapshot.Counters, snapshot.Fails("firewall")))
            Case Else
                Return Compose({ProductNames.ShareManager})
        End Select
    End Function

    ''' <summary>The segments of the state <c>Sharing</c> in priority order: head, port-closed warning,
    ''' connection count, last connection (structure/sm-shell.md 7.4).</summary>
    Friend Function SharingSegments(counters As SharingCounters, Optional firewallClosed As Boolean = False) As IList(Of String)
        Dim segments As New List(Of String) From {Localization.T("Общий доступ включён")}
        If firewallClosed Then
            segments.Add(Localization.T(" · доступ закрыт"))
        End If
        If counters IsNot Nothing AndAlso counters.HasStats Then
            segments.Add(Localization.TF(" · подключений: {0}", counters.TotalConnections))
            Dim last As String = SharingFormat.ShortTime(counters.LastConnectionAt)
            If last.Length > 0 Then segments.Add(Localization.TF(" · посл.: {0}", last))
        End If
        Return segments
    End Function

    ''' <summary>Joins <paramref name="segments"/>, dropping whole segments from the end until the text fits;
    ''' a head that is too long by itself is cut and ends with "..".</summary>
    Friend Function Compose(segments As IEnumerable(Of String)) As String
        Dim parts As New List(Of String)()
        If segments IsNot Nothing Then
            For Each s As String In segments
                If Not String.IsNullOrEmpty(s) Then parts.Add(s)
            Next
        End If
        If parts.Count = 0 Then Return ""
        Dim count As Integer = parts.Count
        Do While count > 1 AndAlso String.Concat(parts.GetRange(0, count)).Length > MaxLength
            count -= 1
        Loop
        Return Shorten(String.Concat(parts.GetRange(0, count)), MaxLength)
    End Function

    ''' <summary>The state <c>OnAir</c> (structure/sm-shell.md 7.4): broadcast head, optional sharing-on segment,
    ''' optional port-closed segment; whole tail segments drop first, then only the source name trims.</summary>
    Private Function OnAirText(snapshot As ManagerSnapshot) As String
        Dim name As String = If(snapshot.OnAirSource, "").Trim()
        Dim head As String = If(name.Length > 0, OnAirHead(name), Localization.T("Идёт живая трансляция"))
        Dim segments As New List(Of String) From {head}
        If snapshot.Counters IsNot Nothing AndAlso snapshot.Counters.Running Then
            segments.Add(Localization.T(" · общий доступ включён"))
        End If
        If snapshot.Fails("firewall") Then
            segments.Add(Localization.T(" · доступ закрыт"))
        End If
        If segments.Count > 1 AndAlso String.Concat(segments).Length <= MaxLength Then
            Return String.Concat(segments)
        End If
        Dim count As Integer = segments.Count
        Do While count > 1 AndAlso String.Concat(segments.GetRange(0, count)).Length > MaxLength
            count -= 1
        Loop
        If count > 1 Then Return String.Concat(segments.GetRange(0, count))
        If name.Length = 0 Then Return Shorten(head, MaxLength)
        If head.Length <= MaxLength Then Return head
        Dim frame As String = OnAirHead("")
        Dim room As Integer = MaxLength - frame.Length
        If room < 3 Then Return Shorten(frame, MaxLength)
        Return Shorten(OnAirHead(Shorten(name, room)), MaxLength)
    End Function

    Private Function OnAirHead(name As String) As String
        Return Localization.TF("Идёт живая трансляция - {0}.", name)
    End Function

    ''' <summary><paramref name="text"/> when it fits <paramref name="limit"/>, else its start and "..".</summary>
    Private Function Shorten(text As String, limit As Integer) As String
        If text Is Nothing Then Return ""
        If text.Length <= limit Then Return text
        If limit <= 2 Then Return text.Substring(0, Math.Max(0, limit))
        Return text.Substring(0, limit - 2).TrimEnd() & ".."
    End Function

End Module
