Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.Windows.Forms

Friend Module LocationHeader
    Friend Function Create(pageId As String, openOverview As Action) As Control
        Dim header As New TableLayoutPanel With {
            .Dock = DockStyle.Top, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .ColumnCount = 2, .RowCount = 2, .Padding = New Padding(12, 8, 12, 4)
        }
        header.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        header.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        header.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        header.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        Dim title As New Label With {.Text = LocationLine.PageCaption(pageId), .AutoSize = True, .Dock = DockStyle.Fill,
            .UseMnemonic = False}
        header.Controls.Add(title, 0, 0)
        header.SetColumnSpan(title, 2)
        header.Controls.Add(New Label With {
            .Name = "shareManagerLocation", .Text = LocationLine.ForPage(pageId), .AutoSize = True, .Dock = DockStyle.Fill,
            .UseMnemonic = False
        }, 0, 1)
        header.Controls.Add(OverviewLink(openOverview), 1, 1)
        Return header
    End Function

    Friend Function OverviewLink(openOverview As Action) As LinkLabel
        Dim link As New LinkLabel With {
            .Name = "shareManagerOverview", .AutoSize = True, .Text = Localization.T("Обзор"),
            .Anchor = AnchorStyles.Left, .Margin = New Padding(8, 3, 8, 3)
        }
        AddHandler link.LinkClicked, Sub() openOverview()
        Return link
    End Function
End Module
