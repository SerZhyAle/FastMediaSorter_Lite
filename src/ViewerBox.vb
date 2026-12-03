Option Strict On

Imports System.Windows.Forms

''' <summary>
''' The viewer's message and question adapter: on the mainline, <c>OK</c>, <c>RetryCancel</c>, <c>OKCancel</c>,
''' <c>YesNo</c>, and <c>YesNoCancel</c> all route through <see cref="ViewerBoxAnswerSets"/> and <c>AskDialogs.Choose</c>
''' to the kit D1 dialog (<c>AbortRetryIgnore</c> is unsupported on mainline and <c>ShowSystem</c> is retired).
'''
''' Compiled by both builds and unchanged on net48: the fallback has no right-to-left language, gets no implicit
''' owner and routes nothing (every mainline path is behind <c>#If Not NETFRAMEWORK</c>), so every call there remains
''' the stock <c>MessageBox.Show</c>, byte for byte (the maintenance policy of CLAUDE.md).
''' </summary>
Friend NotInheritable Class ViewerBox

    Private Sub New()
    End Sub

    ''' <summary>The extra options of the stock call: none, except right-to-left reading in an RTL language.</summary>
    Friend Shared Function Options() As MessageBoxOptions
        Return OptionsFor(Localization.IsRightToLeft())
    End Function

    ''' <summary>The pure rule: a right-to-left language reads and aligns the box right to left; any other adds nothing.</summary>
    Friend Shared Function OptionsFor(rightToLeft As Boolean) As MessageBoxOptions
        If rightToLeft Then Return MessageBoxOptions.RtlReading Or MessageBoxOptions.RightAlign
        Return CType(0, MessageBoxOptions)
    End Function

    ''' <summary>The owner a box asked for without one gets: the viewer on the mainline, nothing on net48.</summary>
    Private Shared Function DefaultOwner() As IWin32Window
#If Not NETFRAMEWORK Then
        Try
            ' The window of this application that is active - the F3 panel, the settings window, the editor - is
            ' what the stock call used to find by itself; naming it keeps a box over the window that asked.
            Dim active As Form = Form.ActiveForm
            If active IsNot Nothing AndAlso Not active.IsDisposed Then Return active
            ' Otherwise the viewer, through the dialog layer's own locator (installed by the viewer; absent in the
            ' unit-test assembly).
            Dim locate As Func(Of IWin32Window, IWin32Window) = DialogLayer.ViewerLocator
            If locate IsNot Nothing Then Return locate(Nothing)
        Catch
        End Try
#End If
        Return Nothing
    End Function

#If Not NETFRAMEWORK Then
    ''' <summary>A routed set (question sets plus OK and RetryCancel), asked through the product-owned window and
    ''' answered as the DialogResult the caller already tests for. A caller on another thread than its owner's gets
    ''' the window made on the owner's thread and waits for the answer there.</summary>
    Private Shared Function Ask(owner As IWin32Window, text As String, caption As String, buttons As MessageBoxButtons,
                                icon As MessageBoxIcon, defaultButton As MessageBoxDefaultButton) As DialogResult
        Dim spec As AskSpec = ViewerBoxAnswerSets.StockSpecFor(text, caption, buttons, icon, defaultButton)
        If spec Is Nothing Then
            Throw New NotSupportedException("Unsupported MessageBoxButtons set on mainline: " & buttons.ToString())
        End If
        Return AskWithSpec(owner, spec, buttons)
    End Function

    Private Shared Function AskWithSpec(owner As IWin32Window, spec As AskSpec, buttons As MessageBoxButtons) As DialogResult
        Dim parent As IWin32Window = ViewerBoxMapping.UsableOwner(owner)
        Dim thread As Control = TryCast(parent, Control)
        If thread IsNot Nothing AndAlso thread.IsHandleCreated AndAlso thread.InvokeRequired Then
            Return CType(thread.Invoke(New Func(Of DialogResult)(
                             Function() ViewerBoxAnswerSets.AnswerOf(buttons, AskDialogs.Choose(parent, spec)))), DialogResult)
        End If
        Return ViewerBoxAnswerSets.AnswerOf(buttons, AskDialogs.Choose(parent, spec))
    End Function
#End If

    ''' <summary>Named answer-set question (slice 22-C): on mainline routes through ViewerBoxAnswerSets.SpecForSet
    ''' with an explicit migration id; on net48 falls through to the stock Show call.</summary>
    Friend Shared Function ShowNamed(owner As IWin32Window, setId As String, questionId As String,
                                     text As String, caption As String, buttons As MessageBoxButtons,
                                     icon As MessageBoxIcon,
                                     Optional defaultButton As MessageBoxDefaultButton = MessageBoxDefaultButton.Button1) As DialogResult
#If Not NETFRAMEWORK Then
        Dim spec As AskSpec = ViewerBoxAnswerSets.SpecForSet(setId, questionId, text, caption, buttons, icon, defaultButton)
        Return AskWithSpec(If(owner, DefaultOwner()), spec, buttons)
#End If
        Return Show(owner, text, caption, buttons, icon, defaultButton)
    End Function

    Friend Shared Function Show(owner As IWin32Window, text As String, caption As String, buttons As MessageBoxButtons,
                                icon As MessageBoxIcon, defaultButton As MessageBoxDefaultButton) As DialogResult
#If Not NETFRAMEWORK Then
        If ViewerBoxAnswerSets.IsRouted(buttons) Then Return Ask(owner, text, caption, buttons, icon, defaultButton)
        Throw New NotSupportedException("Unsupported MessageBoxButtons set on mainline: " & buttons.ToString())
#End If
        Return MessageBox.Show(owner, text, caption, buttons, icon, defaultButton, Options())
    End Function

    Friend Shared Function Show(owner As IWin32Window, text As String, caption As String, buttons As MessageBoxButtons,
                                icon As MessageBoxIcon) As DialogResult
#If Not NETFRAMEWORK Then
        If ViewerBoxAnswerSets.IsRouted(buttons) Then Return Ask(owner, text, caption, buttons, icon, MessageBoxDefaultButton.Button1)
        Throw New NotSupportedException("Unsupported MessageBoxButtons set on mainline: " & buttons.ToString())
#End If
        Return MessageBox.Show(owner, text, caption, buttons, icon, MessageBoxDefaultButton.Button1, Options())
    End Function

    Friend Shared Function Show(owner As IWin32Window, text As String, caption As String, buttons As MessageBoxButtons) As DialogResult
#If Not NETFRAMEWORK Then
        If ViewerBoxAnswerSets.IsRouted(buttons) Then Return Ask(owner, text, caption, buttons, MessageBoxIcon.None, MessageBoxDefaultButton.Button1)
        Throw New NotSupportedException("Unsupported MessageBoxButtons set on mainline: " & buttons.ToString())
#End If
        Return MessageBox.Show(owner, text, caption, buttons, MessageBoxIcon.None, MessageBoxDefaultButton.Button1, Options())
    End Function

    Friend Shared Function Show(owner As IWin32Window, text As String, caption As String) As DialogResult
#If Not NETFRAMEWORK Then
        Return Ask(owner, text, caption, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1)
#End If
        Return MessageBox.Show(owner, text, caption, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1, Options())
    End Function

    Friend Shared Function Show(owner As IWin32Window, text As String) As DialogResult
#If Not NETFRAMEWORK Then
        Return Ask(owner, text, String.Empty, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1)
#End If
        Return MessageBox.Show(owner, text, String.Empty, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1, Options())
    End Function

    Friend Shared Function Show(text As String, caption As String, buttons As MessageBoxButtons,
                                icon As MessageBoxIcon, defaultButton As MessageBoxDefaultButton) As DialogResult
#If Not NETFRAMEWORK Then
        If ViewerBoxAnswerSets.IsRouted(buttons) Then Return Ask(DefaultOwner(), text, caption, buttons, icon, defaultButton)
        Throw New NotSupportedException("Unsupported MessageBoxButtons set on mainline: " & buttons.ToString())
#End If
        Return MessageBox.Show(DefaultOwner(), text, caption, buttons, icon, defaultButton, Options())
    End Function

    Friend Shared Function Show(text As String, caption As String, buttons As MessageBoxButtons, icon As MessageBoxIcon) As DialogResult
#If Not NETFRAMEWORK Then
        If ViewerBoxAnswerSets.IsRouted(buttons) Then Return Ask(DefaultOwner(), text, caption, buttons, icon, MessageBoxDefaultButton.Button1)
        Throw New NotSupportedException("Unsupported MessageBoxButtons set on mainline: " & buttons.ToString())
#End If
        Return MessageBox.Show(DefaultOwner(), text, caption, buttons, icon, MessageBoxDefaultButton.Button1, Options())
    End Function

    Friend Shared Function Show(text As String, caption As String, buttons As MessageBoxButtons) As DialogResult
#If Not NETFRAMEWORK Then
        If ViewerBoxAnswerSets.IsRouted(buttons) Then Return Ask(DefaultOwner(), text, caption, buttons, MessageBoxIcon.None, MessageBoxDefaultButton.Button1)
        Throw New NotSupportedException("Unsupported MessageBoxButtons set on mainline: " & buttons.ToString())
#End If
        Return MessageBox.Show(DefaultOwner(), text, caption, buttons, MessageBoxIcon.None, MessageBoxDefaultButton.Button1, Options())
    End Function

    Friend Shared Function Show(text As String, caption As String) As DialogResult
#If Not NETFRAMEWORK Then
        Return Ask(DefaultOwner(), text, caption, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1)
#End If
        Return MessageBox.Show(DefaultOwner(), text, caption, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1, Options())
    End Function

    Friend Shared Function Show(text As String) As DialogResult
#If Not NETFRAMEWORK Then
        Return Ask(DefaultOwner(), text, String.Empty, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1)
#End If
        Return MessageBox.Show(DefaultOwner(), text, String.Empty, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1, Options())
    End Function

End Class
