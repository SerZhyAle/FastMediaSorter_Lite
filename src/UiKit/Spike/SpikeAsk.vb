Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Interop
Imports System.Windows.Media

Namespace Spike

    Public NotInheritable Class SpikeAsk

        Private Sub New()
        End Sub

        ''' <summary>A modal confirmation over a kit window: the text, Cancel first, accept second;
        ''' Esc and the close box answer Cancel. Calls IKitHost.PrepareDialog, times itself as KitTimingKind.Dialog.</summary>
        Public Shared Function Show(owner As Window, host As Global.Fms.UiKit.Host.IKitHost,
                                    question As SpikeQuestion, context As SpikeRunContext) As Boolean
            If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))
            If question Is Nothing Then Throw New ArgumentNullException(NameOf(question))

            Dim startTicks As Long = host.TimingBegin()
            Dim m As Double = Math.Max(0.5, host.Metrics().Factor)

            Dim dlg As New Window With {
                .Owner = owner,
                .WindowStartupLocation = If(owner IsNot Nothing, WindowStartupLocation.CenterOwner, WindowStartupLocation.CenterScreen),
                .ResizeMode = ResizeMode.NoResize,
                .SizeToContent = SizeToContent.Height,
                .Width = 400.0 * m,
                .ShowInTaskbar = False,
                .UseLayoutRounding = True,
                .SnapsToDevicePixels = True,
                .FlowDirection = If(host.IsRightToLeft, FlowDirection.RightToLeft, FlowDirection.LeftToRight),
                .Title = If(owner IsNot Nothing, owner.Title, "")
            }
            If Not String.IsNullOrWhiteSpace(host.FontFamilyName) Then
                dlg.FontFamily = New FontFamily(host.FontFamilyName)
            End If
            dlg.SetResourceReference(Control.FontSizeProperty, "Metric.Text")
            dlg.SetResourceReference(Control.BackgroundProperty, "Theme.SurfaceWindow")
            dlg.SetResourceReference(Control.ForegroundProperty, "Theme.TextPrimary")

            Dim root As New Grid()
            root.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})
            root.RowDefinitions.Add(New RowDefinition With {.Height = GridLength.Auto})

            Dim bodyText As String = If(question.Text IsNot Nothing, question.Text.Invoke(context), "")
            Dim msgBlock As New TextBlock With {
                .Text = bodyText,
                .TextWrapping = TextWrapping.Wrap,
                .Margin = New Thickness(12.0 * m)
            }
            msgBlock.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
            Grid.SetRow(msgBlock, 0)
            root.Children.Add(msgBlock)

            Dim footerBorder As New Border With {
                .BorderThickness = New Thickness(0, 1, 0, 0),
                .Padding = New Thickness(12.0 * m, 8.0 * m, 12.0 * m, 8.0 * m)
            }
            footerBorder.SetResourceReference(Border.BorderBrushProperty, "Theme.Hairline")
            Grid.SetRow(footerBorder, 1)

            Dim btnPanel As New StackPanel With {
                .Orientation = Orientation.Horizontal,
                .HorizontalAlignment = HorizontalAlignment.Right
            }

            Dim cancelCaption As String = If(host.Strings IsNot Nothing, host.Strings.Cancel, "Cancel")
            Dim acceptCaption As String = If(question.Accept IsNot Nothing, question.Accept.Invoke(), If(host.Strings IsNot Nothing, host.Strings.Ok, "OK"))

            Dim cancelBtn As New Button With {
                .Content = Global.Fms.UiKit.Host.KitText.ToAccessText(cancelCaption),
                .IsCancel = True,
                .IsDefault = question.Destructive,
                .Margin = New Thickness(0, 0, 8.0 * m, 0)
            }
            cancelBtn.SetResourceReference(FrameworkElement.StyleProperty, "Spike.Button")
            cancelBtn.SetResourceReference(FrameworkElement.MinWidthProperty, "Metric.AnswerMinWidth")

            Dim acceptBtn As New Button With {
                .Content = Global.Fms.UiKit.Host.KitText.ToAccessText(acceptCaption),
                .IsDefault = Not question.Destructive
            }
            acceptBtn.SetResourceReference(FrameworkElement.StyleProperty, "Spike.Button")
            acceptBtn.SetResourceReference(FrameworkElement.MinWidthProperty, "Metric.AnswerMinWidth")
            If question.Destructive Then
                acceptBtn.SetResourceReference(Control.ForegroundProperty, "Theme.Danger")
                acceptBtn.SetResourceReference(Control.BorderBrushProperty, "Theme.DangerFrame")
            End If

            AddHandler cancelBtn.Click, Sub(s, e)
                                            dlg.DialogResult = False
                                            dlg.Close()
                                        End Sub
            AddHandler acceptBtn.Click, Sub(s, e)
                                            dlg.DialogResult = True
                                            dlg.Close()
                                        End Sub

            btnPanel.Children.Add(cancelBtn)
            btnPanel.Children.Add(acceptBtn)
            footerBorder.Child = btnPanel
            root.Children.Add(footerBorder)
            dlg.Content = root

            AddHandler dlg.SourceInitialized,
                Sub(s, e)
                    Dim hwnd As IntPtr = New WindowInteropHelper(dlg).Handle
                    Dim ownerHwnd As IntPtr = If(owner IsNot Nothing, New WindowInteropHelper(owner).Handle, IntPtr.Zero)
                    host.ApplyTitleBar(hwnd)
                    host.PrepareDialog(hwnd, ownerHwnd)
                End Sub

            Dim timed As Boolean = False
            AddHandler dlg.ContentRendered,
                Sub(s, e)
                    If timed Then Return
                    timed = True
                    host.TimingComplete(question.Id, Global.Fms.UiKit.Host.KitTimingKind.Dialog, startTicks)
                End Sub

            Dim result As Boolean? = dlg.ShowDialog()
            Return result.GetValueOrDefault(False)
        End Function

    End Class

End Namespace
