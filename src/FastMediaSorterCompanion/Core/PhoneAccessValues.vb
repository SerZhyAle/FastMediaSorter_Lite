Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

''' <summary>The phone access values of a worker status (ticket FMSWIN-0400, slice 11-A2): pure functions the old
''' main window and the kit page both read. No function returns the password for display: the copy path takes
''' <see cref="PasswordForCopy"/>, which only <c>SecureClipboard.SetSecret</c> callers use.</summary>
Friend NotInheritable Class PhoneAccessValues

    Private Sub New()
    End Sub

    ''' <summary>The outside address with its port, "" while the server is down, behind CGNAT or not known.</summary>
    Friend Shared Function InternetAddress(st As WorkerStatus) As String
        If st Is Nothing OrElse Not st.Running OrElse st.Reachability Is Nothing Then Return ""
        Dim r As WorkerReachability = st.Reachability
        If r.IsCgnat OrElse String.IsNullOrEmpty(r.ExternalHost) Then Return ""
        Dim port As Integer = If(r.ExternalPort > 0, r.ExternalPort, st.ListenPort)
        Return r.ExternalHost & ":" & port.ToString()
    End Function

    ''' <summary>True when <see cref="InternetDisplay"/> holds a copyable host:port address.</summary>
    Friend Shared Function InternetIsAddress(st As WorkerStatus) As Boolean
        Return InternetAddress(st).Length > 0
    End Function

    ''' <summary>What the internet cell shows.</summary>
    Friend Shared Function InternetDisplay(st As WorkerStatus) As String
        Dim running As Boolean = st IsNot Nothing AndAlso st.Running
        Dim reach As WorkerReachability = If(st IsNot Nothing, st.Reachability, Nothing)
        If Not running Then Return "-"
        If reach Is Nothing Then Return Localization.T("определяется..")
        If reach.IsCgnat Then Return Localization.T("за CGNAT (недоступно)")
        Dim addr As String = InternetAddress(st)
        Return If(addr.Length > 0, addr, Localization.T("адрес неизвестен"))
    End Function

    ''' <summary>The home network address with its port, "" when unknown.</summary>
    Friend Shared Function LanAddress(st As WorkerStatus) As String
        If st Is Nothing OrElse Not st.Running OrElse st.Reachability Is Nothing Then Return ""
        Dim lan As String = If(st.Reachability.LanAddress, "")
        If lan.Length = 0 OrElse st.ListenPort <= 0 Then Return ""
        Return lan & ":" & st.ListenPort.ToString()
    End Function

    Friend Shared Function Ipv6(st As WorkerStatus) As String
        If st Is Nothing OrElse st.Reachability Is Nothing OrElse String.IsNullOrEmpty(st.Reachability.Ipv6Address) Then Return ""
        Return st.Reachability.Ipv6Address & ":" & st.ListenPort.ToString()
    End Function

    Friend Shared Function Fingerprint(st As WorkerStatus) As String
        Return If(st IsNot Nothing, If(st.Fingerprint, ""), "")
    End Function

    Friend Shared Function Login(st As WorkerStatus) As String
        If st Is Nothing OrElse Not st.Running Then Return ""
        Return If(String.IsNullOrEmpty(st.Username), "fms", st.Username)
    End Function

    Friend Shared Function HasPassword(st As WorkerStatus) As Boolean
        Return st IsNot Nothing AndAlso Not String.IsNullOrEmpty(st.Password)
    End Function

    ''' <summary>The password itself, for the secure clipboard only - never for a cell or a log.</summary>
    Friend Shared Function PasswordForCopy(st As WorkerStatus) As String
        Return If(st IsNot Nothing, If(st.Password, ""), "")
    End Function

End Class
