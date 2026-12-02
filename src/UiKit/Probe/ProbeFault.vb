Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Text.RegularExpressions

Namespace Probe

    Public Enum FaultCode
        F1 = 1
        F2 = 2
        F3 = 3
        F4 = 4
        F5 = 5
        F6 = 6
        F7 = 7
        F8 = 8
        F9 = 9
        F10 = 10
        F11 = 11
        F12 = 12
        F13 = 13
    End Enum

    Public NotInheritable Class ProbeFault
        Friend Sub New(code As FaultCode, windowId As String, pageId As String, elementId As String,
                       message As String, scene As ProbeScene)
            Me.Code = code
            Me.WindowId = windowId
            Me.PageId = pageId
            Me.ElementId = elementId
            Me.Message = message
            Me.Scene = scene
        End Sub

        Public ReadOnly Property Code As FaultCode
        Public ReadOnly Property WindowId As String
        Public ReadOnly Property PageId As String
        Public ReadOnly Property ElementId As String
        Public ReadOnly Property Message As String
        Public ReadOnly Property Scene As ProbeScene

        Public Overrides Function ToString() As String
            Dim singleLine = Regex.Replace(Message, "\r\n|[\r\n\v\f\u0085\u2028\u2029]", " ")
            Return $"{Code} {WindowId}/{PageId} {Scene.LineFields()} {ElementId}: {singleLine}"
        End Function
    End Class

End Namespace
