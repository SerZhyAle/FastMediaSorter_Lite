#If Not NETFRAMEWORK Then
Option Strict On

Imports System.IO

''' <summary>The production ports of the viewer's own joins and bounded file reader for .fmsexch files (spec 22 section 5.3).</summary>
Friend NotInheritable Class ExchangeConsumerPortsFactory

    Private Sub New()
    End Sub

    ''' <summary>The default transport, the registry's entry store, this program's version, the file logger. The log lines are fixed
    ''' sentences with an id in its log form - never a server, a login or a fingerprint.</summary>
    Friend Shared Function Create() As ExchangeConsumerPorts
        Dim version As String = ""
        Try
            Dim v As Version = Reflection.Assembly.GetExecutingAssembly().GetName().Version
            If v IsNot Nothing Then version = v.ToString()
        Catch ex As InvalidOperationException
        End Try
        Return New ExchangeConsumerPorts With {
            .Entries = ExchangeEntryStore.CreateDefault(), .ProductVersion = version,
            .DeviceNameSuffix = Localization.T("(просмотрщик)"),
            .CommandSwitch = ExchangeCommandSwitches.Viewer, .CommandDeclared = New ExchangeCommandDeclaredStore(ExchangeCommandProgram.Viewer),
            .Log = Sub(line) AppFileLogger.WriteLine(line)}
    End Function

    Friend Shared Function ReadBounded(path As String) As Byte()
        Try
            Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
                Dim buffer(ExchangeConnectionString.MaxFile) As Byte
                Dim total As Integer = 0
                While total < buffer.Length
                    Dim n As Integer = fs.Read(buffer, total, buffer.Length - total)
                    If n <= 0 Then Exit While
                    total += n
                End While
                ReDim Preserve buffer(Math.Max(0, total - 1))
                Return If(total = 0, New Byte() {}, buffer)
            End Using
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return New Byte() {}
        End Try
    End Function

End Class
#End If
