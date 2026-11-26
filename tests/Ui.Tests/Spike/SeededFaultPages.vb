Option Strict On

Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Fms.UiKit.Glyphs
Imports Fms.UiKit.Spike

Friend NotInheritable Class SeededFaultPages

    Private Sub New()
    End Sub

    Friend Shared Function Seed(faultCode As String, host As FixtureHost) As FrameworkElement
        Select Case faultCode
            Case "F1" : Return Seed_F1()
            Case "F2" : Return Seed_F2()
            Case "F3" : Return Seed_F3()
            Case "F4" : Return Seed_F4()
            Case "F5" : Return Seed_F5()
            Case "F6" : Return Seed_F6()
            Case "F7" : Return Seed_F7(host)
            Case "F8" : Return Seed_F8()
            Case "F9" : Return Seed_F9()
            Case "F10" : Return Seed_F10()
            Case "F11" : Return Seed_F11()
            Case "F12" : Return Seed_F12()
            Case Else : Throw New ArgumentException("Unknown fault code: " & faultCode)
        End Select
    End Function

    Friend Shared Function Seed_F1() As FrameworkElement
        Dim canvas As New Canvas With {.Width = 100, .Height = 40, .ClipToBounds = True}
        Dim child As New Border With {.Width = 150, .Height = 30, .Background = Brushes.Gray}
        Canvas.SetLeft(child, 20)
        Canvas.SetTop(child, 5)
        canvas.Children.Add(child)
        Return canvas
    End Function

    Friend Shared Function Seed_F2() As FrameworkElement
        Dim grid As New Grid With {.Width = 40, .Height = 24, .HorizontalAlignment = HorizontalAlignment.Left}
        grid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(40)})
        Dim tb As New TextBlock With {
            .Width = 40,
            .Text = "Very long caption that cannot fit inside forty units",
            .TextWrapping = TextWrapping.NoWrap,
            .TextTrimming = TextTrimming.None
        }
        grid.Children.Add(tb)
        Return grid
    End Function

    Friend Shared Function Seed_F3() As FrameworkElement
        Dim canvas As New Canvas With {.Width = 200, .Height = 60}
        Dim a As New TextBlock With {.Text = "First", .Width = 80, .Height = 24}
        Dim b As New TextBlock With {.Text = "Second", .Width = 80, .Height = 24}
        Canvas.SetLeft(a, 10) : Canvas.SetTop(a, 10)
        Canvas.SetLeft(b, 30) : Canvas.SetTop(b, 15)
        canvas.Children.Add(a)
        canvas.Children.Add(b)
        Return canvas
    End Function

    Friend Shared Function Seed_F4() As FrameworkElement
        Dim sv As New ScrollViewer With {
            .Width = 200, .Height = 100,
            .HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        }
        sv.Content = New Border With {.Width = 350, .Height = 40, .Background = Brushes.Gray}
        Return sv
    End Function

    Friend Shared Function Seed_F5() As FrameworkElement
        Dim dg As New DataGrid With {.Width = 500, .Height = 120, .AutoGenerateColumns = False}
        dg.Columns.Add(New DataGridTextColumn With {.Header = "A", .MinWidth = 80, .Width = 80})
        dg.Columns.Add(New DataGridTextColumn With {.Header = "B", .MinWidth = 80, .Width = 80})
        Return dg
    End Function

    Friend Shared Function Seed_F6() As FrameworkElement
        Dim dg As New DataGrid With {.Width = 400, .Height = 300, .AutoGenerateColumns = False}
        dg.Columns.Add(New DataGridTextColumn With {.Header = "Name"})
        dg.ItemsSource = New String() {"Row 1", "Row 2"}
        Return dg
    End Function

    Friend Shared Function Seed_F7(host As FixtureHost) As FrameworkElement
        Dim emptyGroup As New SpikeGroup("empty", Function() "Empty group") With {.StartsOpen = True}
        Return SpikeRows.Build(emptyGroup, host, Nothing)
    End Function

    Friend Shared Function Seed_F8() As FrameworkElement
        Dim panel As New StackPanel()
        panel.Children.Add(New Button With {.Content = "x", .Width = 12, .Height = 12})
        Return panel
    End Function

    Friend Shared Function Seed_F9() As FrameworkElement
        Dim panel As New StackPanel()
        panel.Children.Add(New Button With {
            .Width = 24, .Height = 24,
            .Content = New KitGlyph With {.GlyphId = "app.help"}
        })
        Return panel
    End Function

    Friend Shared Function Seed_F10() As FrameworkElement
        Dim b As New Border With {.Width = 100, .Height = 24, .Tag = "CheckResource:Theme.NonExistentKey"}
        b.SetResourceReference(Border.BackgroundProperty, "Theme.NonExistentKey")
        Return b
    End Function

    Friend Shared Function Seed_F11() As FrameworkElement
        Dim panel As New StackPanel()
        panel.Children.Add(New Border With {.Width = 80, .Height = 24, .Margin = New Thickness(0.3)})
        Return panel
    End Function

    Friend Shared Function Seed_F12() As FrameworkElement
        Dim panel As New StackPanel With {.Orientation = Orientation.Vertical}
        panel.Children.Add(New TextBox With {.Width = 120, .Height = 24, .TabIndex = 2})
        panel.Children.Add(New TextBox With {.Width = 120, .Height = 24, .TabIndex = 1})
        Return panel
    End Function

    Friend Shared Function ScriptSample_ja(host As FixtureHost) As FrameworkElement
        Dim grid As New Grid With {.Width = 760, .Height = 280}
        grid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
        grid.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})

        For col As Integer = 0 To 1
            Dim colIdx As Integer = col
            Dim grp As New SpikeGroup("ja-" & colIdx, Function() If(colIdx = 0, "Display", "Ideal")) With {.Collapsible = False}
            For i As Integer = 1 To 6
                grp.Rows.Add(New SpikeRow("ja-" & i, SpikeRowKind.State, Function() "設定を保存しました") With {
                    .GetValue = Function() CObj("毎日 09:00 に実行、次回は明日です。")
                })
            Next
            Dim el As FrameworkElement = SpikeRows.Build(grp, host, Nothing)
            TextOptions.SetTextFormattingMode(el, If(col = 0, TextFormattingMode.Display, TextFormattingMode.Ideal))
            Grid.SetColumn(el, col)
            grid.Children.Add(el)
        Next
        Return grid
    End Function

End Class
