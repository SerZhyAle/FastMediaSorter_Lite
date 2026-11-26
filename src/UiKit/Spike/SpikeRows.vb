Imports System.Diagnostics
Imports System.Globalization
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Media

Namespace Spike

    Public NotInheritable Class SpikeRows

        Friend Shared LastCommitMs As Double

        Private Sub New()
        End Sub

        Public Shared Function Build(group As SpikeGroup, host As Global.Fms.UiKit.Host.IKitHost, window As Window) As FrameworkElement
            Return Build(group, host, window, Nothing, Nothing)
        End Function

        Friend Shared Function Build(group As SpikeGroup, host As Global.Fms.UiKit.Host.IKitHost, window As Window,
                                     expandedOverride As Boolean?, onToggled As Action(Of Boolean)) As FrameworkElement
            If group Is Nothing Then Throw New ArgumentNullException(NameOf(group))
            If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))

            Dim m As Double = Math.Max(0.5, host.Metrics().Factor)
            Dim isOpen As Boolean = If(expandedOverride.HasValue, expandedOverride.Value, group.StartsOpen)
            If Not group.Collapsible Then isOpen = True

            Dim container As New StackPanel With {
                .Orientation = Orientation.Vertical,
                .Margin = New Thickness(0, 0, 0, 4.0 * m),
                .Tag = group.Id
            }

            Dim body As New StackPanel With {
                .Orientation = Orientation.Vertical,
                .Margin = New Thickness(12.0 * m, 4.0 * m, 12.0 * m, 4.0 * m),
                .Visibility = If(isOpen, Visibility.Visible, Visibility.Collapsed)
            }

            Dim triText As New TextBlock With {
                .Text = If(isOpen, "▾", "▸"),
                .Width = 16.0 * m,
                .VerticalAlignment = VerticalAlignment.Center
            }
            Dim titleText As New TextBlock With {
                .Text = If(group.Caption IsNot Nothing, Global.Fms.UiKit.Host.KitText.PlainText(group.Caption.Invoke()), ""),
                .FontWeight = FontWeights.SemiBold,
                .VerticalAlignment = VerticalAlignment.Center
            }
            Dim countText As New TextBlock With {
                .Text = group.Rows.Count.ToString(CultureInfo.InvariantCulture),
                .Margin = New Thickness(8.0 * m, 0, 0, 0),
                .VerticalAlignment = VerticalAlignment.Center
            }
            countText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.BandMuted")

            Dim headerGrid As New DockPanel With {.LastChildFill = True}
            If group.Collapsible Then
                DockPanel.SetDock(triText, Dock.Left)
                headerGrid.Children.Add(triText)
            End If
            DockPanel.SetDock(countText, Dock.Right)
            headerGrid.Children.Add(countText)
            headerGrid.Children.Add(titleText)

            Dim headerBtn As New Button With {
                .Content = headerGrid,
                .IsTabStop = group.Collapsible
            }
            headerBtn.SetResourceReference(FrameworkElement.StyleProperty, "Spike.GroupHeader")

            Dim setExpanded As Action(Of Boolean) =
                Sub(expand As Boolean)
                    If Not group.Collapsible Then Return
                    body.Visibility = If(expand, Visibility.Visible, Visibility.Collapsed)
                    triText.Text = If(expand, "▾", "▸")
                    If onToggled IsNot Nothing Then onToggled.Invoke(expand)
                End Sub

            If group.Collapsible Then
                AddHandler headerBtn.Click,
                    Sub(s, e)
                        setExpanded(body.Visibility <> Visibility.Visible)
                    End Sub
            End If

            container.Children.Add(headerBtn)

            For Each row As SpikeRow In group.Rows
                body.Children.Add(BuildRow(row, host, window, m))
            Next

            container.Children.Add(body)
            container.Resources("SetExpanded") = setExpanded
            Return container
        End Function

        Private Shared Function BuildRow(row As SpikeRow, host As Global.Fms.UiKit.Host.IKitHost, window As Window, m As Double) As FrameworkElement
            Dim outer As New StackPanel With {
                .Orientation = Orientation.Vertical,
                .Margin = New Thickness(0, 2.0 * m, 0, 2.0 * m),
                .Tag = row.Id
            }

            Dim caption As String = If(row.Caption IsNot Nothing, row.Caption.Invoke(), "")
            Dim hint As String = If(row.Hint IsNot Nothing, row.Hint.Invoke(), "")

            Select Case row.Kind
                Case SpikeRowKind.Bool
                    Dim cb As New CheckBox With {
                        .Content = Global.Fms.UiKit.Host.KitText.ToAccessText(caption),
                        .IsChecked = If(row.GetValue IsNot Nothing, CBool(row.GetValue.Invoke()), False)
                    }
                    cb.SetResourceReference(FrameworkElement.StyleProperty, "Spike.CheckBox")
                    Dim applyBool As RoutedEventHandler =
                        Sub(s, e)
                            If row.SetValue Is Nothing Then Return
                            Dim sw As Stopwatch = Stopwatch.StartNew()
                            row.SetValue.Invoke(CObj(cb.IsChecked.GetValueOrDefault(False)))
                            sw.Stop()
                            LastCommitMs = sw.Elapsed.TotalMilliseconds
                        End Sub
                    AddHandler cb.Checked, applyBool
                    AddHandler cb.Unchecked, applyBool
                    outer.Children.Add(cb)
                    If Not String.IsNullOrEmpty(hint) Then
                        Dim h As New TextBlock With {
                            .Text = hint,
                            .TextWrapping = TextWrapping.Wrap,
                            .Margin = New Thickness(22.0 * m, 2.0 * m, 0, 0)
                        }
                        h.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                        outer.Children.Add(h)
                    End If

                Case SpikeRowKind.State
                    Dim grid As New Grid With {.MinHeight = 20.0 * m}
                    grid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(220.0 * m)})
                    grid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
                    Dim capBlock As New TextBlock With {
                        .Text = Global.Fms.UiKit.Host.KitText.PlainText(caption),
                        .VerticalAlignment = VerticalAlignment.Center,
                        .TextWrapping = TextWrapping.Wrap,
                        .Margin = New Thickness(0, 0, 12.0 * m, 0)
                    }
                    Dim valText As String = If(row.GetValue IsNot Nothing, CStr(row.GetValue.Invoke()), "")
                    Dim valBlock As New TextBlock With {
                        .Text = If(valText, ""),
                        .VerticalAlignment = VerticalAlignment.Center,
                        .TextWrapping = TextWrapping.Wrap
                    }
                    valBlock.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                    Grid.SetColumn(capBlock, 0)
                    Grid.SetColumn(valBlock, 1)
                    grid.Children.Add(capBlock)
                    grid.Children.Add(valBlock)
                    outer.Children.Add(grid)

                Case SpikeRowKind.Choice
                    Dim combo As New ComboBox With {
                        .Width = 240.0 * m,
                        .HorizontalAlignment = HorizontalAlignment.Left,
                        .DisplayMemberPath = "Value",
                        .SelectedValuePath = "Key"
                    }
                    combo.SetResourceReference(FrameworkElement.StyleProperty, "Spike.ComboBox")
                    Dim items = If(row.Choices IsNot Nothing, row.Choices.Invoke(), Array.Empty(Of KeyValuePair(Of String, String))())
                    combo.ItemsSource = items
                    Dim curKey As String = If(row.GetValue IsNot Nothing, CStr(row.GetValue.Invoke()), "")
                    combo.SelectedValue = curKey
                    AddHandler combo.SelectionChanged,
                        Sub(s, e)
                            If row.SetValue Is Nothing OrElse combo.SelectedValue Is Nothing Then Return
                            Dim sw As Stopwatch = Stopwatch.StartNew()
                            row.SetValue.Invoke(combo.SelectedValue)
                            sw.Stop()
                            LastCommitMs = sw.Elapsed.TotalMilliseconds
                        End Sub
                    AddLabeledEditor(outer, caption, combo, hint, m)

                Case SpikeRowKind.Number, SpikeRowKind.[Decimal]
                    Dim isDecimal As Boolean = (row.Kind = SpikeRowKind.[Decimal])
                    Dim culture As CultureInfo = If(host.UiCulture, CultureInfo.CurrentCulture)
                    Dim curVal As Double = If(row.GetValue IsNot Nothing, CDbl(row.GetValue.Invoke()), row.Minimum)
                    Dim numBorder As New Border With {.Width = 96.0 * m, .HorizontalAlignment = HorizontalAlignment.Left}
                    numBorder.SetResourceReference(FrameworkElement.StyleProperty, "Spike.NumberBox")
                    Dim numGrid As New Grid()
                    numGrid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
                    numGrid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(16.0 * m)})
                    Dim tb As New TextBox With {
                        .Text = If(isDecimal, curVal.ToString("0.##", culture), CInt(Math.Round(curVal)).ToString(culture)),
                        .BorderThickness = New Thickness(0),
                        .Background = Brushes.Transparent,
                        .VerticalContentAlignment = VerticalAlignment.Center,
                        .Padding = New Thickness(4.0 * m, 0, 2.0 * m, 0)
                    }
                    tb.SetResourceReference(TextBox.ForegroundProperty, "Theme.TextPrimary")
                    tb.SetResourceReference(TextBox.CaretBrushProperty, "Theme.TextPrimary")

                    Dim commitNumber As Action(Of Double) =
                        Sub(rawVal As Double)
                            Dim clamped As Double = Math.Max(row.Minimum, Math.Min(row.Maximum, rawVal))
                            If Not isDecimal Then clamped = Math.Round(clamped)
                            tb.Text = If(isDecimal, clamped.ToString("0.##", culture), CInt(clamped).ToString(culture))
                            If row.SetValue Is Nothing Then Return
                            Dim sw As Stopwatch = Stopwatch.StartNew()
                            row.SetValue.Invoke(CObj(clamped))
                            sw.Stop()
                            LastCommitMs = sw.Elapsed.TotalMilliseconds
                        End Sub

                    Dim parseAndCommit As Action =
                        Sub()
                            Dim parsed As Double
                            If Double.TryParse(tb.Text.Trim(), NumberStyles.Float, culture, parsed) OrElse
                               Double.TryParse(tb.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, parsed) Then
                                commitNumber(parsed)
                            Else
                                Dim existing As Double = If(row.GetValue IsNot Nothing, CDbl(row.GetValue.Invoke()), row.Minimum)
                                tb.Text = If(isDecimal, existing.ToString("0.##", culture), CInt(Math.Round(existing)).ToString(culture))
                            End If
                        End Sub

                    AddHandler tb.LostFocus, Sub(s, e) parseAndCommit()
                    AddHandler tb.KeyDown, Sub(s, e)
                                               If e.Key = Key.Enter Then
                                                   parseAndCommit()
                                                   e.Handled = True
                                               End If
                                           End Sub

                    Dim spinStack As New Grid()
                    spinStack.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Star)})
                    spinStack.RowDefinitions.Add(New RowDefinition With {.Height = New GridLength(1, GridUnitType.Star)})
                    Dim upBtn As New Button With {.Content = "▴", .FontSize = 8.0 * m, .Padding = New Thickness(0), .BorderThickness = New Thickness(1, 0, 0, 0), .Focusable = False}
                    upBtn.SetResourceReference(Control.BackgroundProperty, "Theme.Control")
                    upBtn.SetResourceReference(Control.ForegroundProperty, "Theme.TextPrimary")
                    upBtn.SetResourceReference(Control.BorderBrushProperty, "Theme.BorderDim")
                    Dim downBtn As New Button With {.Content = "▾", .FontSize = 8.0 * m, .Padding = New Thickness(0), .BorderThickness = New Thickness(1, 1, 0, 0), .Focusable = False}
                    downBtn.SetResourceReference(Control.BackgroundProperty, "Theme.Control")
                    downBtn.SetResourceReference(Control.ForegroundProperty, "Theme.TextPrimary")
                    downBtn.SetResourceReference(Control.BorderBrushProperty, "Theme.BorderDim")
                    AddHandler upBtn.Click, Sub(s, e)
                                                Dim cur As Double = If(row.GetValue IsNot Nothing, CDbl(row.GetValue.Invoke()), row.Minimum)
                                                commitNumber(cur + row.Step)
                                            End Sub
                    AddHandler downBtn.Click, Sub(s, e)
                                                  Dim cur As Double = If(row.GetValue IsNot Nothing, CDbl(row.GetValue.Invoke()), row.Minimum)
                                                  commitNumber(cur - row.Step)
                                              End Sub
                    Grid.SetRow(upBtn, 0)
                    Grid.SetRow(downBtn, 1)
                    spinStack.Children.Add(upBtn)
                    spinStack.Children.Add(downBtn)
                    Grid.SetColumn(tb, 0)
                    Grid.SetColumn(spinStack, 1)
                    numGrid.Children.Add(tb)
                    numGrid.Children.Add(spinStack)
                    numBorder.Child = numGrid
                    AddLabeledEditor(outer, caption, numBorder, hint, m)

                Case SpikeRowKind.Action
                    Dim btnText As String = If(row.GetValue IsNot Nothing, CStr(row.GetValue.Invoke()), caption)
                    Dim actBtn As New Button With {
                        .Content = Global.Fms.UiKit.Host.KitText.ToAccessText(If(String.IsNullOrEmpty(btnText), caption, btnText)),
                        .HorizontalAlignment = HorizontalAlignment.Left
                    }
                    actBtn.SetResourceReference(FrameworkElement.StyleProperty, "Spike.Button")
                    AddHandler actBtn.Click, Sub(s, e)
                                                 If row.Run IsNot Nothing Then row.Run.Invoke(window)
                                             End Sub
                    AddLabeledEditor(outer, caption, actBtn, hint, m)
            End Select

            Return outer
        End Function

        Private Shared Sub AddLabeledEditor(outer As StackPanel, caption As String, editor As FrameworkElement, hint As String, m As Double)
            Dim grid As New Grid With {.MinHeight = 28.0 * m}
            grid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(220.0 * m)})
            grid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
            Dim capBlock As New TextBlock With {
                .Text = Global.Fms.UiKit.Host.KitText.PlainText(caption),
                .VerticalAlignment = VerticalAlignment.Center,
                .TextWrapping = TextWrapping.Wrap,
                .Margin = New Thickness(0, 0, 12.0 * m, 0)
            }
            Grid.SetColumn(capBlock, 0)
            Grid.SetColumn(editor, 1)
            grid.Children.Add(capBlock)
            grid.Children.Add(editor)
            outer.Children.Add(grid)
            If Not String.IsNullOrEmpty(hint) Then
                Dim h As New TextBlock With {
                    .Text = hint,
                    .TextWrapping = TextWrapping.Wrap,
                    .Margin = New Thickness(0, 2.0 * m, 0, 0)
                }
                h.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                outer.Children.Add(h)
            End If
        End Sub

    End Class

End Namespace
