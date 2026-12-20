Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Runtime.InteropServices
Imports Sza.UiKit.Model

' FMSWIN-0956 (CYRFLP-0259 design, SCHEDULED-OPERATIONS rule 10): a mapped drive letter belongs to the person's session
' and a Windows service does not see it, so the editor offers the \\server\share form of the path when an operation is
' saved while a service is registered for the store. The name is asked here, in the person's session. An offer only:
' nothing is changed without the person's answer.

''' <summary>One side of a draft that has a network form: the location as drafted and its UNC path.</summary>
Friend NotInheritable Class ScheduledUncCandidate
    Friend Sub New(location As ScheduledLocation, networkPath As String)
        Me.Location = location
        Me.NetworkPath = networkPath
    End Sub

    Friend ReadOnly Property Location As ScheduledLocation
    Friend ReadOnly Property NetworkPath As String
End Class

Friend Module ScheduledUncOffer
    Friend Const DialogId As String = "scheduled-unc-offer"
    Friend Const ReplaceAnswer As String = "replace"
    Private Const UniversalNameInfoLevel As Integer = 1
    Private Const NoError As Integer = 0
    Private Const MoreData As Integer = 234

    <DllImport("mpr.dll", EntryPoint:="WNetGetUniversalNameW", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
    Private Function WNetGetUniversalName(localPath As String, infoLevel As Integer, buffer As IntPtr, ByRef bufferSize As Integer) As Integer
    End Function

    ''' <summary>The \\server\share form of a path on a mapped drive letter; "" when the path has none (a local disk, a
    ''' UNC path already, a drive that does not answer).</summary>
    Friend Function UniversalPath(path As String) As String
        If path Is Nothing OrElse path.Length < 2 OrElse Not Char.IsAsciiLetter(path(0)) OrElse path(1) <> ":"c Then Return ""
        Dim size As Integer = 2048
        For attempt As Integer = 1 To 2
            Dim allocated As Integer = size
            Dim buffer As IntPtr = Marshal.AllocHGlobal(allocated)
            Try
                Dim code As Integer = WNetGetUniversalName(path, UniversalNameInfoLevel, buffer, size)
                ' UNIVERSAL_NAME_INFO is one string pointer into the same buffer.
                If code = NoError Then Return If(Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer)), "")
                If code <> MoreData OrElse size <= allocated Then Return ""
            Finally
                Marshal.FreeHGlobal(buffer)
            End Try
        Next
        Return ""
    End Function

    ''' <summary>The path sides of a draft that have a network form. Changes nothing.</summary>
    Friend Function Candidates(source As ScheduledLocation, destination As ScheduledLocation,
                               resolve As Func(Of String, String)) As List(Of ScheduledUncCandidate)
        Dim found As New List(Of ScheduledUncCandidate)()
        For Each location As ScheduledLocation In {source, destination}
            If location Is Nothing OrElse location.Kind <> ScheduledLocationKind.Path Then Continue For
            Dim network As String = resolve(location.Path)
            If Not String.IsNullOrEmpty(network) AndAlso network.StartsWith("\\", StringComparison.Ordinal) Then
                found.Add(New ScheduledUncCandidate(location, network))
            End If
        Next
        Return found
    End Function

    ''' <summary>The offer. Keeping the letter is the default and what Escape answers.</summary>
    Friend Function Question(found As IReadOnlyList(Of ScheduledUncCandidate)) As QuestionDialog
        Dim lines As String() = found.Select(
            Function(c) Localization.LtrValue(c.Location.Path & "  ->  " & c.NetworkPath)).ToArray()
        Return New QuestionDialog(DialogId, Localization.T("Операция по расписанию"),
                                  Localization.T("Служба Windows, которая выполняет этот список, не видит букву подключённого сетевого диска. Заменить её на сетевой путь?")) With {
            .Severity = Tone.Warning,
            .Details = Function() lines,
            .Answers = New DialogAnswer() {
                New DialogAnswer("keep", Localization.T("Оставить букву диска"), AnswerRole.Cancel) With {.IsDefault = True},
                New DialogAnswer(ReplaceAnswer, Localization.T("Заменить на сетевой путь"), AnswerRole.Affirmative)}}
    End Function
End Module
