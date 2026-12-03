Option Strict On

Imports System.Collections.Generic
Imports System.Windows.Forms

''' <summary>
''' The Share Manager's question and notice box (BUTTONS 2.0 section 1, FMSWIN-0534): every supported set
''' (<c>OK</c>, <c>RetryCancel</c>, <c>OKCancel</c>, <c>YesNo</c>, <c>YesNoCancel</c>) routes through the kit D1 seam
''' (<see cref="KitChoose"/>, installed by <c>ManagerAskKitSeam.Install()</c> at startup), with no stock
''' <c>MessageBox.Show</c> and no WinForms <c>Ask_Dialog</c> fallback.
''' </summary>
Friend NotInheritable Class ManagerBox

    Private Sub New()
    End Sub

    ''' <summary>Set by the program at start (ManagerAskKitSeam.Install), or swapped by tests as a seam.</summary>
    Friend Shared Property KitChoose As Func(Of IWin32Window, AskSpec, Integer)
    Friend Shared Property KitPrompt As Func(Of IWin32Window, PromptSpec, String)

    ''' <summary>True for every <see cref="MessageBoxButtons"/> set routed to kit D1 in the Share Manager.</summary>
    Friend Shared Function IsRouted(buttons As MessageBoxButtons) As Boolean
        Return ViewerBoxMapping.IsQuestion(buttons) OrElse
               buttons = MessageBoxButtons.OK OrElse
               buttons = MessageBoxButtons.RetryCancel
    End Function

    ''' <summary>Translates a supported <see cref="MessageBoxButtons"/> call into a kit-convertible <see cref="AskSpec"/>.</summary>
    Friend Shared Function SpecFor(text As String, caption As String, buttons As MessageBoxButtons,
                                   icon As MessageBoxIcon, defaultButton As MessageBoxDefaultButton) As AskSpec
        If buttons = MessageBoxButtons.OK Then
            Dim title As String = If(String.IsNullOrEmpty(caption), ProductNames.ShareManager, caption)
            Return New AskSpec(title, text, ViewerBoxMapping.IconOf(icon),
                               New List(Of AskButton) From {New AskButton(Localization.T("ОК"))},
                               defaultIndex:=0, cancelIndex:=0) With {.Id = "q.manager-notice"}
        End If
        If buttons = MessageBoxButtons.RetryCancel Then
            Dim title As String = If(String.IsNullOrEmpty(caption), ProductNames.ShareManager, caption)
            Dim defaultIndex As Integer = If(defaultButton = MessageBoxDefaultButton.Button2, 1, 0)
            Return New AskSpec(title, text, ViewerBoxMapping.IconOf(icon),
                               New List(Of AskButton) From {
                                   New AskButton(Localization.T("Повторить")),
                                   New AskButton(Localization.T("Отмена"), role:=ButtonGlyphRole.Dismissing)},
                               defaultIndex:=defaultIndex, cancelIndex:=1) With {.Id = "q.manager-retry"}
        End If
        Return ViewerBoxMapping.SpecFor(text, caption, buttons, icon, defaultButton)
    End Function

    ''' <summary>Maps a pressed answer index back to the <see cref="DialogResult"/> the caller expects.</summary>
    Friend Shared Function AnswerOf(buttons As MessageBoxButtons, index As Integer) As DialogResult
        If buttons = MessageBoxButtons.OK Then Return DialogResult.OK
        If buttons = MessageBoxButtons.RetryCancel Then
            Return If(index = 0, DialogResult.Retry, DialogResult.Cancel)
        End If
        Return ViewerBoxMapping.AnswerOf(buttons, index)
    End Function

    ''' <summary>Shows a question or notice through the kit D1 seam.</summary>
    Friend Shared Function Show(owner As IWin32Window, text As String, caption As String, buttons As MessageBoxButtons,
                                icon As MessageBoxIcon, defaultButton As MessageBoxDefaultButton) As DialogResult
        If Not IsRouted(buttons) Then
            Throw New NotSupportedException("Unsupported MessageBoxButtons set: " & buttons.ToString())
        End If
        Return Ask(owner, text, caption, buttons, icon, defaultButton)
    End Function

    Friend Shared Function Show(owner As IWin32Window, text As String, caption As String, buttons As MessageBoxButtons,
                                icon As MessageBoxIcon) As DialogResult
        Return Show(owner, text, caption, buttons, icon, MessageBoxDefaultButton.Button1)
    End Function

    Friend Shared Function Show(owner As IWin32Window, text As String, caption As String, buttons As MessageBoxButtons) As DialogResult
        Return Show(owner, text, caption, buttons, MessageBoxIcon.None, MessageBoxDefaultButton.Button1)
    End Function

    Friend Shared Function Show(text As String, caption As String, buttons As MessageBoxButtons,
                                icon As MessageBoxIcon, defaultButton As MessageBoxDefaultButton) As DialogResult
        Return Show(Nothing, text, caption, buttons, icon, defaultButton)
    End Function

    Friend Shared Function Show(text As String, caption As String, buttons As MessageBoxButtons, icon As MessageBoxIcon) As DialogResult
        Return Show(Nothing, text, caption, buttons, icon, MessageBoxDefaultButton.Button1)
    End Function

    Friend Shared Function Show(text As String, caption As String, buttons As MessageBoxButtons) As DialogResult
        Return Show(Nothing, text, caption, buttons, MessageBoxIcon.None, MessageBoxDefaultButton.Button1)
    End Function

    Private Shared Function Ask(owner As IWin32Window, text As String, caption As String, buttons As MessageBoxButtons,
                                icon As MessageBoxIcon, defaultButton As MessageBoxDefaultButton) As DialogResult
        Dim spec As AskSpec = SpecFor(text, caption, buttons, icon, defaultButton)
        If spec Is Nothing Then
            Throw New NotSupportedException("Unsupported MessageBoxButtons set: " & buttons.ToString())
        End If
        Dim parent As IWin32Window = ViewerBoxMapping.UsableOwner(owner)
        Dim thread As Control = TryCast(parent, Control)
        If thread IsNot Nothing AndAlso thread.IsHandleCreated AndAlso thread.InvokeRequired Then
            Return CType(thread.Invoke(New Func(Of DialogResult)(
                             Function() AnswerOf(buttons, Choose(parent, spec)))), DialogResult)
        End If
        Return AnswerOf(buttons, Choose(parent, spec))
    End Function

    ''' <summary>Shows the question dialog through the installed kit seam and returns the answer index.</summary>
    Friend Shared Function Choose(owner As IWin32Window, spec As AskSpec) As Integer
        If KitChoose Is Nothing Then
            Throw New InvalidOperationException("ManagerBox.KitChoose seam is not installed.")
        End If
        Return KitChoose.Invoke(owner, spec)
    End Function

    ''' <summary>Shows a single-line prompt through the installed kit seam; returns typed text or Nothing when cancelled.</summary>
    Friend Shared Function Prompt(owner As IWin32Window, spec As PromptSpec) As String
        Dim parent As IWin32Window = ViewerBoxMapping.UsableOwner(owner)
        If KitPrompt Is Nothing Then
            Throw New InvalidOperationException("ManagerBox.KitPrompt seam is not installed.")
        End If
        Return KitPrompt.Invoke(parent, spec)
    End Function

End Class
