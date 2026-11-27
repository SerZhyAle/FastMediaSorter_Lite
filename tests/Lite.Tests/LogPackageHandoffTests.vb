#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO
Imports System.Linq
Imports Xunit

''' <summary>
''' FMSWIN-0393 specs/20 slice 20-A4: the send-logs hand-off without a window. <see cref="LogPackageHandoff.Send"/> is not called
''' here - it opens the mail program - and is covered by the hand item of 20-F2.
''' </summary>
<Collection("AppFileLogger")>
Public Class LogPackageHandoffTests

    <Fact>
    Public Sub Delete_OfAMissingFile_DoesNotThrow()
        Dim missing As String = Path.Combine(Path.GetTempPath(), "fms-logs-missing-" & Guid.NewGuid().ToString("N") & ".zip")
        Assert.False(File.Exists(missing))
        LogPackageHandoff.Delete(missing)
        Assert.False(File.Exists(missing))
    End Sub

    <Fact>
    Public Sub Delete_RemovesAnExistingFile()
        Dim path1 As String = Path.Combine(Path.GetTempPath(), "fms-logs-delete-" & Guid.NewGuid().ToString("N") & ".zip")
        File.WriteAllText(path1, "x")
        LogPackageHandoff.Delete(path1)
        Assert.False(File.Exists(path1))
    End Sub

    <Fact>
    Public Sub MailBody_EndsWithTheVersionLine()
        Dim lines As String() = LogPackageHandoff.MailBody("1.2").Split({vbCrLf, vbLf}, StringSplitOptions.RemoveEmptyEntries)
        Assert.StartsWith("1.2, ", lines.Last(), StringComparison.Ordinal)
        Assert.Contains("--", lines)
    End Sub

    <Fact>
    Public Sub MailBody_HasTheThreeQuestionsBeforeTheSeparator()
        Dim text As String = LogPackageHandoff.MailBody("9.9")
        Assert.True(text.IndexOf("--", StringComparison.Ordinal) > 0)
        Assert.Equal(3, text.Substring(0, text.IndexOf("--", StringComparison.Ordinal)).Split({vbCrLf, vbLf}, StringSplitOptions.RemoveEmptyEntries).Length)
    End Sub

End Class
#End If
