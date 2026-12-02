#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>
''' Door to the kit connection-diagnosis dialogs (spec 22 section 5.3; old WinForms form retired).
''' Shared across the viewer, Share Manager and Lite.Tests without exposing Fms.UiKit types to linked callers.
''' </summary>
Public NotInheritable Class Connection_Diagnosis_Dialog

    Private Sub New()
    End Sub

    ''' <summary>Door between linked Connection_Diagnosis_Dialog callers and the kit diagnosis-run/verdict dialogs (22-E).</summary>
    Public Shared Property KitDoor As Func(Of IWin32Window, ConnectionDiagnosisContext, Task)

    ''' <summary>Runs diagnosis and shows the kit verdict dialog modally.</summary>
    Public Shared Async Function RunAndShowAsync(owner As IWin32Window, context As ConnectionDiagnosisContext) As Task
        Dim door As Func(Of IWin32Window, ConnectionDiagnosisContext, Task) = KitDoor
        If door IsNot Nothing Then
            Await door(owner, context).ConfigureAwait(True)
        End If
    End Function

End Class
#End If
