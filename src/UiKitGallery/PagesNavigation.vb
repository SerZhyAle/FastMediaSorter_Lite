Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Model

''' <summary>The gallery pages of inventory section 1, window and navigation (FMSWIN-0576 P3):
''' the shell itself demonstrates most of these families, so the pages point at the live chrome
''' around them and add the pieces a page can drive - the status line, a second window, the data
''' tree - each family shown in the states the inventory accepted.</summary>
Friend NotInheritable Class NavigationPages

    Private Sub New()
    End Sub

    Friend Shared Function Welcome(host As GalleryHost) As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("about", "The kit gallery") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("what", "What this is") With {
                            .Value = Function() "A reference application built from the Sza.UiKit kit: every accepted control family in its states, with a live theme switch."},
                        New InfoSetting("how", "How to read it") With {
                            .Value = Function() "The tree on the left holds the nine sections of the UI standard inventory; each page shows one family with its inventory id."},
                        New LinkSetting("go-theme", "Switch the theme") With {.TargetPage = "ui-46"},
                        New LinkSetting("go-lists", "See a full list page") With {.TargetPage = "ui-25"},
                        New LinkSetting("go-dialogs", "Open the nine dialog frames") With {.TargetPage = "ui-38"}
                    }
                },
                New SettingGroup("live", "Live state") With {
                    .Rows = New SettingBase() {
                        New ChoiceSetting("theme", "Theme") With {
                            .Style = ChoiceStyle.Radio,
                            .Choices = Function() New ChoiceItem() {
                                New ChoiceItem("light", "Light"),
                                New ChoiceItem("dark", "Dark"),
                                New ChoiceItem("contrast", "High contrast")
                            },
                            .Read = Function() host.ThemeName,
                            .Write = Sub(v) host.ThemeName = v},
                        New InfoSetting("rtl", "Reading direction") With {
                            .Value = Function() If(host.RightToLeft, "Right to left", "Left to right")}
                    }
                }
            }
        }
        Return New PageNode("welcome", "Start", "app.info") With {
            .Purpose = "One page that explains the gallery and links to the families.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function WindowShell() As PageNode
        Dim page As New SettingsPage With {
            .Commands = New KitCommand() {
                New KitCommand("open-canvas", "Open the canvas window",
                               Function(c)
                                   c.Session.OpenWindow("gallery-canvas")
                                   Return Task.CompletedTask
                               End Function) With {.Glyph = "nav.open-external"}
            },
            .Groups = New SettingGroup() {
                New SettingGroup("shell", "Window shell") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("parts", "Anatomy") With {
                            .Value = Function() "Native caption bar, tree pane at the reading start, page with header and body, status line when the window reports something."},
                        New InfoSetting("kinds", "Window kinds") With {
                            .Value = Function() "Shell (this window), SinglePage, Canvas (the window the command above opens)."},
                        New ActionSetting("windows", "Open a window") With {
                            .Commands = New KitCommand() {
                                New KitCommand("open", "Open canvas window",
                                               Function(c)
                                                   c.Session.OpenWindow("gallery-canvas")
                                                   Return Task.CompletedTask
                                               End Function) With {.Glyph = "nav.open-external"},
                                New KitCommand("reopen", "Open it again",
                                               Function(c)
                                                   c.Session.OpenWindow("gallery-canvas")
                                                   Return Task.CompletedTask
                                               End Function) With {
                                    .Hint = "Reuses the open instance and activates it instead of opening a second copy."}
                            }
                        }
                    }
                }
            }
        }
        Return New PageNode("ui-01", "UI-01 Window shell", "view.screen") With {
            .Purpose = "The frame every kit window is drawn in.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function MenuTree() As PageNode
        Dim child As New PageNode("ui-02-child", "A child row", "content.folder") With {
            .Purpose = "Tree rows can hold one level of children, always visible and indented.",
            .Content = Function() New SettingsPage With {
                .Groups = New SettingGroup() {
                    New SettingGroup("child", "Child page") With {
                        .Rows = New SettingBase() {
                            New InfoSetting("note", "This page") With {
                                .Value = Function() "Reached through the child row under 'Left menu tree' in the navigation."}
                        }
                    }
                }
            }
        }
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("tree", "Left menu tree") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("rows", "Rows") With {
                            .Value = Function() "Glyph, caption, optional count or state mark at the reading end; the open page carries selection ink and weight 600."},
                        New InfoSetting("children", "Children") With {
                            .Value = Function() "One child level, always visible - see the child row under this page in the tree."},
                        New InfoSetting("search", "Search band") With {
                            .Value = Function() "Ctrl+F filters the tree of this window live."}
                    }
                }
            }
        }
        Return New PageNode("ui-02", "UI-02 Left menu tree", "nav.expand") With {
            .Purpose = "The tree pane on the raised surface beside the page.",
            .Content = Function() page,
            .Children = New PageNode() {child}
        }
    End Function

    Friend Shared Function MenuGroups() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("groups", "Menu groups") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("fold", "Folding") With {
                            .Value = Function() "Every named group in this tree folds; click, Enter or Space on the heading toggles it."},
                        New InfoSetting("badge", "Marks") With {
                            .Value = Function() "A row can carry a count or a state mark at the reading end - see the badge on the theme page row."}
                    }
                }
            }
        }
        Return New PageNode("ui-03", "UI-03 Menu groups", "nav.dropdown") With {
            .Purpose = "Named groups of the tree fold and unfold; the whole band toggles.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function JumpRow() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("jump", "Jump rows") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("row", "The row") With {
                            .Value = Function() "A jump row opens or raises another window and is never the selected page; the tree row 'Canvas window' below this section is one."},
                        New InfoSetting("mark", "The mark") With {
                            .Value = Function() "The nav.open-external mark at the reading end; the tooltip names the window it opens."}
                    }
                }
            }
        }
        Return New PageNode("ui-04", "UI-04 Jump row", "nav.open-external") With {
            .Purpose = "A tree row that opens another window at once.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function DataTree() As PageNode
        Dim page As New CustomPage With {
            .Create = Function(session) BuildDataTreeBody(session)
        }
        Return New PageNode("ui-05", "UI-05 Data tree", "content.folder") With {
            .Purpose = "The tree row with an expander, lazy children and a state per node.",
            .Content = Function() page
        }
    End Function

    Private Shared Function BuildDataTreeBody(session As IPageSession) As FrameworkElement
        Dim spec As New TreeSpec(
            "gallery-places",
            Function() New TreeNodeSpec() {
                New TreeNodeSpec("h-places", "Places", Nothing) With {.IsHeading = True},
                New TreeNodeSpec("photos", "Photos", "content.folder") With {.HasChildren = True},
                New TreeNodeSpec("videos", "Videos", "content.video") With {.HasChildren = False},
                New TreeNodeSpec("music", "Music", "content.audio") With {.HasChildren = True},
                New TreeNodeSpec("h-state", "With a state", Nothing) With {.IsHeading = True},
                New TreeNodeSpec("locked", "Locked archive", "status.locked"),
                New TreeNodeSpec("warning", "Sync pending", "status.warning")
            },
            Function(parentId, ct)
                If String.Equals(parentId, "photos", StringComparison.Ordinal) Then
                    Return Task.FromResult(New TreeNodeSpec() {
                        New TreeNodeSpec("photos-2025", "2025", "content.folder") With {.HasChildren = False},
                        New TreeNodeSpec("photos-2026", "2026", "content.folder") With {.HasChildren = True}
                    })
                End If
                If String.Equals(parentId, "music", StringComparison.Ordinal) Then
                    Return Task.FromResult(New TreeNodeSpec() {
                        New TreeNodeSpec("music-albums", "Albums", "content.folder") With {.HasChildren = False}
                    })
                End If
                If String.Equals(parentId, "photos-2026", StringComparison.Ordinal) Then
                    Return Task.FromResult(New TreeNodeSpec() {
                        New TreeNodeSpec("photos-2026-01", "January", "content.image") With {.HasChildren = False},
                        New TreeNodeSpec("photos-2026-02", "February", "content.image") With {.HasChildren = False}
                    })
                End If
                Return Task.FromResult(Array.Empty(Of TreeNodeSpec)())
            End Function)

        Dim tree As New KitTree(spec, session)
        Dim host As New DockPanel With {.LastChildFill = True}
        Dim note As New TextBlock With {
            .Text = "Heading rows, an expander with lazy children (Photos, Music), a row without children, and state marks.",
            .Margin = New Thickness(12),
            .VerticalAlignment = VerticalAlignment.Center
        }
        Dim split As New KitSplit With {.First = tree, .Second = note, .Ratio = 0.45}
        host.Children.Add(split)
        Return host
    End Function

    Friend Shared Function PageHeader() As PageNode
        Dim page As New SettingsPage With {
            .Commands = New KitCommand() {
                New KitCommand("header-demo", "Header command",
                               Function(c) Task.CompletedTask) With {
                    .Glyph = "action.run",
                    .Hint = "Page commands stand in the page header row, after the purpose sentence."}
            },
            .Groups = New SettingGroup() {
                New SettingGroup("header", "Page header") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("band", "The band") With {
                            .Value = Function() "One 32-unit band that does not scroll: glyph in its identity ink, title, one-sentence purpose, then the page commands."},
                        New InfoSetting("glyph", "The glyph") With {
                            .Value = Function() "The same glyph as the tree row, at 20 units in the page's identity ink."}
                    }
                }
            }
        }
        Return New PageNode("ui-06", "UI-06 Page header", "app.info") With {
            .Purpose = "The band above the body: glyph, title, purpose, commands.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function SearchBoxes() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("search", "Search boxes") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("tree-search", "Tree search") With {
                            .Value = Function() "On top of the tree: type 'list' in the search band (Ctrl+F) and the tree keeps only the matching rows."},
                        New InfoSetting("page-search", "Page search") With {
                            .Value = Function() "In the page header; searched pages are found by caption, purpose and keywords."}
                    }
                }
            }
        }
        Return New PageNode("ui-07", "UI-07 Search boxes", "action.search") With {
            .Purpose = "Where search sits and how it filters.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function StatusLine() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("status", "Status line") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("shape", "The line") With {
                            .Value = Function() "24 units, hairline above, cells divided by a rule, the first cell takes the free width - see the line under this window."},
                        New ActionSetting("tones", "Write to the status line") With {
                            .Commands = New KitCommand() {
                                New KitCommand("status-neutral", "Neutral",
                                               Function(c)
                                                   c.Session.SetStatus("Gallery status: neutral", Tone.Neutral)
                                                   Return Task.CompletedTask
                                               End Function),
                                New KitCommand("status-ok", "Success",
                                               Function(c)
                                                   c.Session.SetStatus("Gallery status: success", Tone.Ok)
                                                   Return Task.CompletedTask
                                               End Function),
                                New KitCommand("status-warning", "Warning",
                                               Function(c)
                                                   c.Session.SetStatus("Gallery status: warning", Tone.Warning)
                                                   Return Task.CompletedTask
                                               End Function),
                                New KitCommand("status-error", "Error",
                                               Function(c)
                                                   c.Session.SetStatus("Gallery status: error", Tone.Danger)
                                                   Return Task.CompletedTask
                                               End Function),
                                New KitCommand("status-run", "Count three seconds",
                                               Function(c)
                                                   c.Session.RunInStatusAsync("Counting..",
                                                       Async Function(sink, cancel)
                                                           For i As Integer = 1 To 3
                                                               sink.Report(i / 3.0, $"Second {i}")
                                                               Await Task.Delay(400, cancel)
                                                           Next
                                                       End Function)
                                                   Return Task.CompletedTask
                                               End Function) With {
                                    .Hint = "Running work replaces the status line until it ends."}
                            }
                        }
                    }
                }
            }
        }
        Return New PageNode("ui-08", "UI-08 Status line", "status.unknown") With {
            .Purpose = "The line under the body that reports what the window is doing.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function SparseFlow() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("flow-a", "Group A folds") With {
                    .Summary = Function() "2",
                    .Rows = New SettingBase() {
                        New BoolSetting("flow-a1", "First option") With {.Read = Function() True, .Write = Sub(v) Return},
                        New BoolSetting("flow-a2", "Second option") With {.Read = Function() False, .Write = Sub(v) Return}
                    }
                },
                New SettingGroup("flow-b", "Group B folds") With {
                    .Summary = Function() "2",
                    .Rows = New SettingBase() {
                        New BoolSetting("flow-b1", "First option") With {.Read = Function() True, .Write = Sub(v) Return},
                        New BoolSetting("flow-b2", "Second option") With {.Read = Function() False, .Write = Sub(v) Return}
                    }
                },
                New SettingGroup("flow-c", "Group C folds") With {
                    .InitiallyOpen = False,
                    .Summary = Function() "2",
                    .Rows = New SettingBase() {
                        New BoolSetting("flow-c1", "First option") With {.Read = Function() True, .Write = Sub(v) Return},
                        New BoolSetting("flow-c2", "Second option") With {.Read = Function() False, .Write = Sub(v) Return}
                    }
                }
            }
        }
        Return New PageNode("ui-09", "UI-09 Sparse-page flow", "view.grid") With {
            .Purpose = "Groups fold first, then the remaining rows flow into columns.",
            .Content = Function() page
        }
    End Function

End Class
