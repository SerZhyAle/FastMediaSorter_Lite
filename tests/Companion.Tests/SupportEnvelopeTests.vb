Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>Pure facts for slice 10-C (<see cref="SupportEnvelope"/>).</summary>
Public Class SupportEnvelopeTests

    <Fact>
    Public Sub Build_produces_valid_envelope_and_leaks_no_secrets_or_paths()
        Dim readings As New DiagnosticReadings With {
            .AutostartOn = True,
            .SftpInstalled = True,
            .ServerFeaturesOn = True,
            .WorkerAvailable = True,
            .WorkerAnswered = True,
            .SftpRunning = True,
            .Port = 2222,
            .PortVerdict = PortVerdict.Open,
            .ScheduledInstalled = True,
            .OperationsRead = True,
            .PausedRead = False
        }
        readings.Operations.Add(New DiagnosticOperationReading With {
            .Name = "SECRET_OP_NAME_C:\Users\Alice\Private",
            .LastRunFailed = True,
            .Reason = "PIN=994411 password=topsecret login=alice@example.com fp=SHA256:abcdef123456"
        })

        Dim lines As List(Of DiagnosticLine) = DiagnosticsModel.Checks(readings)
        Dim json As String = SupportEnvelope.Build(lines)

        Assert.Contains("""checks""", json, StringComparison.Ordinal)
        Assert.DoesNotContain("SECRET_OP_NAME", json, StringComparison.Ordinal)
        Assert.DoesNotContain("C:\\Users\\Alice", json, StringComparison.Ordinal)
        Assert.DoesNotContain("994411", json, StringComparison.Ordinal)
        Assert.DoesNotContain("topsecret", json, StringComparison.Ordinal)
        Assert.DoesNotContain("alice@example.com", json, StringComparison.Ordinal)
        Assert.DoesNotContain("SHA256:abcdef123456", json, StringComparison.Ordinal)
    End Sub

    <Fact>
    Public Sub EditionToken_returns_one_of_known_tokens()
        Dim token As String = SupportEnvelope.EditionToken()
        Assert.Contains(token, New String() {"user", "server", "store", ""})
    End Sub

End Class
