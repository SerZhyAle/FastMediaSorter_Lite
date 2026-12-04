Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.Glyphs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

''' <summary>The gallery pages of inventory section 8, icons (FMSWIN-0576 P3): the whole glyph set
''' in one grid, the glyphs as the tree and the page header use them, the status glyphs with their
''' tones and the mirroring rule for right-to-left.</summary>
Friend NotInheritable Class IconPages

    Private Sub New()
    End Sub

    Friend Shared Function GlyphSet(host As GalleryHost) As PageNode
        Dim page As New CustomPage With {
            .Create = Function(session) BuildGlyphGrid(host)
        }
        Return New PageNode("ui-41", "UI-41 Glyph set", "tool.brush") With {
            .Purpose = "The vendored glyph set: one single-colour silhouette each, its name beside it.",
            .Content = Function() page
        }
    End Function

    Private Shared Function BuildGlyphGrid(host As GalleryHost) As FrameworkElement
        Dim wrap As New WrapPanel()
        Dim ids As IReadOnlyList(Of String) = host.GlyphIds()
        If ids.Count = 0 Then
            wrap.Children.Add(New TextBlock With {
                .Text = "No glyph folder was found beside the gallery executable.",
                .Margin = New Thickness(12)})
            Return wrap
        End If
        For Each id As String In ids
            Dim cell As New StackPanel With {.Margin = New Thickness(6), .MaxWidth = 108}
            Dim glyph As New KitGlyph With {
                .GlyphId = id,
                .Side = 20.0,
                .HorizontalAlignment = HorizontalAlignment.Left}
            AutomationProperties.SetName(glyph, id)
            cell.Children.Add(glyph)
            cell.Children.Add(New TextBlock With {
                .Text = id,
                .TextTrimming = TextTrimming.CharacterEllipsis,
                .ToolTip = id})
            wrap.Children.Add(cell)
        Next
        Dim scroll As New ScrollViewer With {.Content = wrap}
        Return scroll
    End Function

    Friend Shared Function GlyphsInTheTree() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("tree-glyphs", "Glyphs in the tree") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("rows", "Every row has one") With {
                            .Value = Function() "16 units, monochrome in the row's text ink, selection ink on the open row; children carry them too."},
                        New InfoSetting("here", "This page") With {
                            .Value = Function() "The tree on the left names a glyph per row - static headings are the rows without one."}
                    }
                }
            }
        }
        Return New PageNode("ui-42", "UI-42 Glyphs in the tree", "nav.expand") With {
            .Purpose = "One glyph per tree row, in the row's ink.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function HeaderGlyph() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("header-glyph", "Glyph in a page header") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("this-page", "This header") With {
                            .Value = Function() "The same glyph as the tree row, at 20 units, in the page's identity ink."},
                        New InfoSetting("one-ink", "One ink per glyph") With {
                            .Value = Function() "A page names its identity ink; the accent ink is the default."}
                    }
                }
            }
        }
        Return New PageNode("ui-43", "UI-43 Glyph in a page header", "content.person") With {
            .Purpose = "The page glyph at 20 units in its identity ink.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function StatusGlyphs(host As GalleryHost) As PageNode
        Dim page As New CustomPage With {
            .Create = Function(session) BuildStatusGlyphs(host)
        }
        Return New PageNode("ui-44", "UI-44 Status glyphs and tones", "status.ok") With {
            .Purpose = "One glyph per tone: success, warning, error, locked, info, unknown.",
            .Content = Function() page
        }
    End Function

    Private Shared Function BuildStatusGlyphs(host As GalleryHost) As FrameworkElement
        Dim pairs As Tuple(Of String, String, String)() = {
            Tuple.Create("status.ok", "Success", "Success"),
            Tuple.Create("status.warning", "Warning", "Warning"),
            Tuple.Create("status.error", "Error", "Danger"),
            Tuple.Create("status.locked", "Locked", "TextMuted"),
            Tuple.Create("app.info", "Info", "Info"),
            Tuple.Create("status.unknown", "Unknown", "TextMuted")
        }
        Dim wrap As New WrapPanel()
        Dim palette As KitPalette = host.Palette()
        For Each pair As Tuple(Of String, String, String) In pairs
            Dim ink As Color = palette.ColorOf(pair.Item3)
            Dim cell As New StackPanel With {.Margin = New Thickness(10, 8, 10, 8)}
            Dim glyph As New KitGlyph With {
                .GlyphId = pair.Item1,
                .Side = 20.0,
                .Ink = New SolidColorBrush(ink)}
            glyph.Ink.Freeze()
            AutomationProperties.SetName(glyph, pair.Item2)
            cell.Children.Add(glyph)
            cell.Children.Add(New TextBlock With {.Text = pair.Item2, .Margin = New Thickness(0, 4, 0, 0)})
            wrap.Children.Add(cell)
        Next
        Dim scroll As New ScrollViewer With {.Content = wrap}
        Return scroll
    End Function

    Friend Shared Function GlyphDirection() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("direction", "Glyph direction") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("mirror", "What mirrors") With {
                            .Value = Function() "Seven core glyphs plus media.to-start and media.to-end mirror in right-to-left; the rest keep their direction."},
                        New InfoSetting("try", "See it") With {
                            .Value = Function() "Flip the reading direction on the UI-49 page and watch the tree's arrows turn."},
                        New LinkSetting("go-rtl", "Go to the reading direction page") With {.TargetPage = "ui-49"}
                    }
                }
            }
        }
        Return New PageNode("ui-45", "UI-45 Glyph direction", "media.next") With {
            .Purpose = "Which glyphs turn with the reading direction and which do not.",
            .Content = Function() page
        }
    End Function

End Class
