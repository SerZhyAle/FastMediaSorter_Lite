Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Model

''' <summary>The gallery pages of inventory section 4, buttons and commands (FMSWIN-0576 P3):
''' buttons in every rank, glyph-only controls with their names, the command bar with its overflow
''' and submenu, and links with key caps and the hairline rule.</summary>
Friend NotInheritable Class CommandPages

    Private Sub New()
    End Sub

    Friend Shared Function Buttons() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("ranks", "Button ranks") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("note", "24 high") With {
                            .Value = Function() "The default button carries the accent ring; a destructive one carries the danger ink; the rest are flat."},
                        New ActionSetting("ranks", "Every rank") With {
                            .Commands = New KitCommand() {
                                New KitCommand("primary", "Primary",
                                               Function(c) Task.CompletedTask) With {
                                    .Rank = CommandRank.Primary, .Glyph = "action.run"},
                                New KitCommand("normal", "Normal",
                                               Function(c) Task.CompletedTask) With {.Glyph = "action.edit"},
                                New KitCommand("destructive", "Destructive",
                                               Function(c) Task.CompletedTask) With {
                                    .Rank = CommandRank.Destructive, .Glyph = "action.delete"},
                                New KitCommand("swatch", "With a colour swatch",
                                               Function(c) Task.CompletedTask) With {
                                    .Swatch = Function() Color.FromRgb(&H0, &H67, &HC0)},
                                New KitCommand("elevated", "Elevated",
                                               Function(c) Task.CompletedTask) With {
                                    .Elevated = True, .Glyph = "action.secure"}
                            }
                        }
                    }
                }
            }
        }
        Return New PageNode("ui-20", "UI-20 Buttons", "action.run") With {
            .Purpose = "24 high, an optional leading glyph or swatch, the default one ringed.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function GlyphOnlyControls() As PageNode
        Dim page As New CustomPage With {
            .Create = Function(session) BuildGlyphOnlyBody(session)
        }
        Return New PageNode("ui-21", "UI-21 Glyph-only controls", "action.show-code") With {
            .Purpose = "A control with no caption owes a tooltip and an accessible name.",
            .Content = Function() page
        }
    End Function

    Private Shared Function BuildGlyphOnlyBody(session As IPageSession) As FrameworkElement
        Dim context As Func(Of CommandContext) =
            Function() New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session)
        Dim bar As New KitCommandBar(New KitCommand() {
                New KitCommand("add", "Add", Function(c) Task.CompletedTask) With {
                    .Glyph = "action.add", .HideCaption = True,
                    .Hint = "Add - a glyph-only button still names itself"},
                New KitCommand("copy", "Copy", Function(c) Task.CompletedTask) With {
                    .Glyph = "action.copy", .HideCaption = True,
                    .Hint = "Copy - the tooltip carries the name"},
                New KitCommand("delete", "Delete", Function(c) Task.CompletedTask) With {
                    .Glyph = "action.delete", .HideCaption = True,
                    .Hint = "Delete - hover to read the name"}
            }, context)
        AutomationProperties.SetName(bar, "Glyph-only commands")
        Dim panel As New DockPanel With {.LastChildFill = True}
        DockPanel.SetDock(bar, Dock.Top)
        panel.Children.Add(bar)
        panel.Children.Add(New TextBlock With {
            .Text = "Hover each button: the tooltip names it, and the screen reader reads the same name.",
            .Margin = New Thickness(12),
            .VerticalAlignment = VerticalAlignment.Center
        })
        Return panel
    End Function

    Friend Shared Function CommandBarPage() As PageNode
        Dim page As New CustomPage With {
            .Create = Function(session) BuildCommandBarBody(session)
        }
        Return New PageNode("ui-22", "UI-22 Command bar", "action.send-to") With {
            .Purpose = "28 high above a list: the primary command first, flats after, the rest under More.",
            .Content = Function() page
        }
    End Function

    Private Shared Function BuildCommandBarBody(session As IPageSession) As FrameworkElement
        Dim context As Func(Of CommandContext) =
            Function() New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session)
        Dim bar As New KitCommandBar(New KitCommand() {
                New KitCommand("create", "Create..", Function(c) Task.CompletedTask) With {
                    .Rank = CommandRank.Primary, .Glyph = "action.add", .Shortcut = "Ctrl+N"},
                New KitCommand("open", "Open", Function(c) Task.CompletedTask) With {
                    .Glyph = "action.edit", .Place = CommandPlace.Bar},
                New KitCommand("share", "Share", Function(c) Task.CompletedTask) With {
                    .Glyph = "action.share", .Place = CommandPlace.Bar},
                New KitCommand("export", "Export..", Function(c) Task.CompletedTask) With {
                    .Place = CommandPlace.More},
                New KitCommand("settings", "Settings..", Function(c) Task.CompletedTask) With {
                    .Place = CommandPlace.More}
            }, context)
        Dim empty As New KitEmptyState With {
            .State = New EmptyState("The bar stands above the list it commands.") With {
                .Detail = "In a Canvas body the same bar wraps instead of overflowing (see the canvas window)."},
            .Context = context
        }
        Dim panel As New DockPanel With {.LastChildFill = True}
        DockPanel.SetDock(bar, Dock.Top)
        panel.Children.Add(bar)
        panel.Children.Add(empty)
        Return panel
    End Function

    Friend Shared Function Menus() As PageNode
        Dim page As New CustomPage With {
            .Create = Function(session) BuildMenuBody(session)
        }
        Return New PageNode("ui-23", "UI-23 Menus and context menus", "nav.more") With {
            .Purpose = "Rows 24 high, a glyph slot, muted hints; the row menu of a list is the same surface.",
            .Content = Function() page
        }
    End Function

    Private Shared Function BuildMenuBody(session As IPageSession) As FrameworkElement
        Dim context As Func(Of CommandContext) =
            Function() New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session)
        Dim bar As New KitCommandBar(New KitCommand() {
                New KitCommand("sort", "Sort by", Function(c) Task.CompletedTask) With {
                    .Glyph = "nav.more",
                    .Submenu = Function() New KitCommand() {
                        New KitCommand("sort-name", "Name", Function(c) Task.CompletedTask) With {.Glyph = "action.confirm"},
                        New KitCommand("sort-date", "Date", Function(c) Task.CompletedTask),
                        New KitCommand("sort-size", "Size", Function(c) Task.CompletedTask) With {.StartsGroup = True}
                    }},
                New KitCommand("disabled", "A refused item", Function(c) Task.CompletedTask) With {
                    .CanRun = Function(c) False,
                    .DisabledReason = Function(c) "A refused menu item names why in its tooltip."}
            }, context)
        Dim panel As New DockPanel With {.LastChildFill = True}
        DockPanel.SetDock(bar, Dock.Top)
        panel.Children.Add(bar)
        panel.Children.Add(New TextBlock With {
            .Text = "Open the Sort by menu: 24-unit rows, square corners, a check mark in the glyph slot, a muted hint, a separator before the grouped item.",
            .Margin = New Thickness(12),
            .VerticalAlignment = VerticalAlignment.Center
        })
        Return panel
    End Function

    Friend Shared Function LinksAndRules() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("links", "Links") With {
                    .Rows = New SettingBase() {
                        New LinkSetting("to-theme", "Go to the theme page") With {.TargetPage = "ui-46"},
                        New LinkSetting("to-list", "Go to the list page") With {
                            .TargetPage = "ui-25", .TargetRow = "name"},
                        New InfoSetting("shortcut-text", "Shortcut text") With {
                            .Value = Function() "Ctrl+F - key caps, the same form the shortcut editor shows."}
                    }
                },
                New SettingGroup("after-rule", "After the hairline rule") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("rule", "The rule above") With {
                            .Value = Function() "A hairline separates the two groups; a link on a bar takes the bar-link ink."}
                    }
                }
            }
        }
        Return New PageNode("ui-24", "UI-24 Link, shortcut text, rule", "nav.forward") With {
            .Purpose = "A link, key caps as shortcut text, a hairline rule between blocks.",
            .Content = Function() page
        }
    End Function

End Class
