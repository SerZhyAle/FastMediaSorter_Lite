Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Interop
Imports Fms.UiKit.Host
Imports Fms.UiKit.Lists
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell

Namespace Dialogs

    ''' <summary>Entry point for modal kit dialogs D1-D8.</summary>
    Public NotInheritable Class KitDialogs
        Private Sub New()
        End Sub

        ''' <summary>Modal and blocking: for WinForms code. ownerHandle = IntPtr.Zero means ownerless
        ''' (centred on primary screen, topmost, with a taskbar button).</summary>
        Public Shared Function Show(ownerHandle As IntPtr, spec As DialogSpec) As DialogOutcome
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            Dim host = KitApp.Host
            Dim skipped = TryResolveSkipped(spec, host)
            If skipped IsNot Nothing Then Return skipped

            Dim started As Long = If(host IsNot Nothing, host.TimingBegin(), 0L)
            Dim dialog = Build(spec, host)
            dialog.OwnerHandleForPrep = ownerHandle
            If ownerHandle <> IntPtr.Zero Then
                Dim interop As New WindowInteropHelper(dialog)
                interop.Owner = ownerHandle
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner
                dialog.ShowInTaskbar = False
            Else
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen
                dialog.ShowInTaskbar = True
                dialog.Topmost = True
            End If

            AddHandler dialog.ContentRendered,
                Sub(s, e)
                    host?.TimingComplete(spec.Id, KitTimingKind.Dialog, started)
                End Sub

            dialog.ShowDialog()
            Return ResolveFallbackOutcome(dialog, spec, host)
        End Function

        ''' <summary>Modal to its owner, awaitable: for kit code (IPageSession.ShowAsync calls it).</summary>
        Public Shared Function ShowAsync(owner As Window, spec As DialogSpec) As Task(Of DialogOutcome)
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            Dim host = KitApp.Host
            Dim skipped = TryResolveSkipped(spec, host)
            If skipped IsNot Nothing Then Return Task.FromResult(skipped)

            Dim started As Long = If(host IsNot Nothing, host.TimingBegin(), 0L)
            Dim dialog = Build(spec, host)
            If owner IsNot Nothing Then
                dialog.Owner = owner
                dialog.OwnerHandleForPrep = New WindowInteropHelper(owner).Handle
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner
                dialog.ShowInTaskbar = False
            Else
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen
                dialog.ShowInTaskbar = True
                dialog.Topmost = True
            End If

            AddHandler dialog.ContentRendered,
                Sub(s, e)
                    host?.TimingComplete(spec.Id, KitTimingKind.Dialog, started)
                End Sub

            dialog.ShowDialog()
            Return Task.FromResult(ResolveFallbackOutcome(dialog, spec, host))
        End Function

        ''' <summary>Builds a dialog window from its descriptor without showing it (probe, captures, tests).</summary>
        Friend Shared Function Build(spec As DialogSpec, host As IKitHost) As KitDialog
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            Dim effectiveHost = If(host, KitApp.Host)
            Dim view As IDialogView = CreateView(spec, effectiveHost)
            Return New KitDialog(spec, view, effectiveHost)
        End Function

        ''' <summary>Probe hook E4-1: the client area of a dialog frame (view, note line, answer bar) built for the
        ''' spec and attached to no window. Width = the frame width in units x factor, Height unset. The shown
        ''' dialog is built by the same <see cref="BuildClient"/>; only the probe path pins the Width, because
        ''' inside a window the content must follow the window sizing.</summary>
        Friend Shared Function BuildBody(spec As DialogSpec, host As IKitHost) As FrameworkElement
            If spec Is Nothing Then Throw New ArgumentNullException(NameOf(spec))
            Dim effectiveHost = If(host, KitApp.Host)
            Dim view As IDialogView = CreateView(spec, effectiveHost)
            Dim m = If(effectiveHost?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            Dim parts = BuildClient(spec, view, effectiveHost)
            parts.Root.Width = KitDialog.TargetWidth(spec.Width, m)
            ' The answer buttons are created when the bar's template is applied; a probe has no window to do it.
            parts.Bar.ApplyTemplate()
            Return parts.Root
        End Function

        ''' <summary>One construction of the client area, shared by the shown dialog and <see cref="BuildBody"/>.</summary>
        Friend Shared Function BuildClient(spec As DialogSpec, view As IDialogView, host As IKitHost) As DialogClientParts
            Dim m = If(host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            Dim parts As New DialogClientParts()

            Dim rootGrid As New Grid()
            rootGrid.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Star)})
            rootGrid.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})
            rootGrid.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})

            parts.BodyHost = New ContentControl With {
                .Focusable = False,
                .HorizontalContentAlignment = HorizontalAlignment.Stretch,
                .VerticalContentAlignment = VerticalAlignment.Stretch,
                .Margin = New Thickness(m.DialogPad)
            }
            parts.BodyScroll = New ScrollViewer With {
                .Focusable = False,
                .HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                .VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                .Content = parts.BodyHost
            }
            Grid.SetRow(parts.BodyScroll, 0)
            rootGrid.Children.Add(parts.BodyScroll)

            parts.NoteLine = New NoteLine(If(host, KitApp.Host)) With {
                .Margin = New Thickness(m.DialogPad, 0, m.DialogPad, m.GroupGap)
            }
            Grid.SetRow(parts.NoteLine, 1)
            rootGrid.Children.Add(parts.NoteLine)

            parts.Bar = New AnswerBar(host)
            Grid.SetRow(parts.Bar, 2)
            rootGrid.Children.Add(parts.Bar)

            parts.Root = rootGrid
            parts.BodyHost.Content = view.Content
            parts.Bar.SetAnswers(ResolveAnswers(spec, view, host), view.LeadingCommands)
            Return parts
        End Function

        ''' <summary>The answers a frame shows: the view's own, else the spec's, else the defaults.</summary>
        Friend Shared Function ResolveAnswers(spec As DialogSpec, view As IDialogView, host As IKitHost) As IReadOnlyList(Of DialogAnswer)
            Dim fromView = view.Answers
            If fromView IsNot Nothing AndAlso fromView.Count > 0 Then Return fromView
            If spec.Answers IsNot Nothing AndAlso spec.Answers.Length > 0 Then Return spec.Answers
            Return AnswerRules.Defaults(spec, host?.Strings)
        End Function

        ''' <summary>Text -> QR image of the given edge in device pixels; set once by the host adapter.</summary>
        Public Shared Property QrProvider As Func(Of String, Integer, System.Windows.Media.ImageSource)

        Friend Shared Property ExtraViewFactory As Func(Of DialogSpec, IKitHost, IDialogView)

        Private Shared Function CreateView(spec As DialogSpec, host As IKitHost) As IDialogView
            If TypeOf spec Is QuestionDialog Then Return New QuestionView(DirectCast(spec, QuestionDialog), host)
            If TypeOf spec Is ProgressDialog Then Return New ProgressView(DirectCast(spec, ProgressDialog), host)
            If TypeOf spec Is ReportDialog Then Return New ReportView(DirectCast(spec, ReportDialog), host)
            If TypeOf spec Is SecretDialog Then Return New SecretView(DirectCast(spec, SecretDialog), host)
            If TypeOf spec Is EditorDialog Then Return New EditorView(DirectCast(spec, EditorDialog), host)
            If TypeOf spec Is PickerDialog Then Return New PickerView(DirectCast(spec, PickerDialog), host)
            If TypeOf spec Is WizardDialog Then Return New WizardView(DirectCast(spec, WizardDialog), host)
            If TypeOf spec Is HandOverDialog Then Return New HandOverView(DirectCast(spec, HandOverDialog), host)
            If ExtraViewFactory IsNot Nothing Then
                Dim extra = ExtraViewFactory.Invoke(spec, host)
                If extra IsNot Nothing Then Return extra
            End If
            Throw New NotSupportedException("Unsupported DialogSpec type: " & spec.GetType().FullName)
        End Function

        Friend Shared Function TryResolveSkipped(spec As DialogSpec, host As IKitHost) As DialogOutcome
            Dim q = TryCast(spec, QuestionDialog)
            If q Is Nothing OrElse q.SkipWhen Is Nothing OrElse Not q.SkipWhen.Invoke() Then Return Nothing

            Dim answers = If(q.Answers IsNot Nothing AndAlso q.Answers.Length > 0,
                             q.Answers,
                             AnswerRules.Defaults(q, host?.Strings))
            Dim found = answers.FirstOrDefault(Function(a) String.Equals(a.Id, q.SkippedAnswer, StringComparison.Ordinal))
            If found Is Nothing Then
                Throw New InvalidOperationException("QuestionDialog '" & q.Id & "' declares unknown SkippedAnswer '" & If(q.SkippedAnswer, "") & "'.")
            End If
            Return New DialogOutcome(found.Id, found.Role, False, Nothing, Nothing)
        End Function

        Private Shared Function ResolveFallbackOutcome(dialog As KitDialog, spec As DialogSpec, host As IKitHost) As DialogOutcome
            If dialog.Outcome IsNot Nothing Then Return dialog.Outcome
            Dim answers = If(spec.Answers IsNot Nothing AndAlso spec.Answers.Length > 0,
                             spec.Answers,
                             AnswerRules.Defaults(spec, host?.Strings))
            Dim cancelIdx = AnswerRules.CancelIndex(answers)
            If cancelIdx >= 0 AndAlso cancelIdx < answers.Count Then
                Return New DialogOutcome(answers(cancelIdx).Id, answers(cancelIdx).Role, False, Nothing, Nothing)
            End If
            Return New DialogOutcome("cancel", AnswerRole.Cancel, False, Nothing, Nothing)
        End Function

    End Class

    ''' <summary>The parts of a dialog client area, kept so the window can reach them after construction.</summary>
    Friend NotInheritable Class DialogClientParts
        Friend Property Root As FrameworkElement
        Friend Property BodyScroll As ScrollViewer
        Friend Property BodyHost As ContentControl
        Friend Property NoteLine As NoteLine
        Friend Property Bar As AnswerBar
    End Class

End Namespace
