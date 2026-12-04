Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Model

''' <summary>The gallery pages of inventory section 6, feedback and status (FMSWIN-0576 P3): the
''' information and tone bars, the four part states, progress in both forms, tooltips, scroll bars
''' and the floating notice - every state the inventory accepted.</summary>
Friend NotInheritable Class FeedbackPages

    Private Sub New()
    End Sub

    Friend Shared Function Bars() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("bars", "Bars") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("neutral", "Neutral bar") With {
                            .Value = Function() "A bar at the top of the group; a 2-unit line at the reading start in its tone."},
                        New InfoSetting("info", "Information bar") With {
                            .Value = Function() "Information carries the info ink and the app.info glyph.",
                            .Tone = Function() Tone.Info},
                        New InfoSetting("ok", "Success bar") With {
                            .Value = Function() "Success carries the success ink and the status.ok glyph.",
                            .Tone = Function() Tone.Ok},
                        New InfoSetting("warning", "Warning bar") With {
                            .Value = Function() "A warning carries the warning ink and the status.warning glyph.",
                            .Tone = Function() Tone.Warning},
                        New InfoSetting("danger", "Error bar") With {
                            .Value = Function() "An error carries the danger ink, the status.error glyph and its one command.",
                            .Tone = Function() Tone.Danger},
                        New InfoSetting("lock", "Lock bar") With {
                            .Value = Function() "A lock bar carries the muted lock ink and the status.locked glyph."}
                    }
                }
            }
        }
        Return New PageNode("ui-30", "UI-30 Bars", "status.warning") With {
            .Purpose = "Information, success, warning, error and lock bars at the top of a group.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function PartStates() As PageNode
        Dim repair As New KitCommand("repair", "Repair", Function(c) Task.CompletedTask) With {.Glyph = "action.refresh"}
        Dim turnOn As New KitCommand("turn-on", "Turn on", Function(c) Task.CompletedTask) With {.Glyph = "action.run"}
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("states", "The four part states") With {
                    .Rows = New SettingBase() {
                        New StateSetting("ready", "Ready") With {.State = Function() Availability.Ready},
                        New StateSetting("off", "Off") With {
                            .State = Function() Availability.Off("The feature is switched off.", turnOn)},
                        New StateSetting("broken", "Broken") With {
                            .State = Function() Availability.Broken("The service does not answer.", repair)},
                        New StateSetting("restricted", "Restricted") With {
                            .State = Function() Availability.Restricted("Reserved by the administrator.")},
                        New InfoSetting("absent", "Absent") With {
                            .Value = Function() "An absent part removes its row outright - a row gated on a part this gallery does not install is simply not drawn."}
                    }
                }
            }
        }
        Return New PageNode("ui-31", "UI-31 The four part states", "feature.hosting-status") With {
            .Purpose = "Absent, off, broken, restricted: one fixed look for each, with the one repair command.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function Progress() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("progress", "Progress") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("shape", "The bar") With {
                            .Value = Function() "120 x 8, always with its count in words; indeterminate when the total is unknown."},
                        New ActionSetting("forms", "Both forms") With {
                            .Commands = New KitCommand() {
                                New KitCommand("run-status", "Run in the status line",
                                               Function(c)
                                                   c.Session.RunInStatusAsync("Working..",
                                                       Async Function(sink, cancel)
                                                           For i As Integer = 1 To 4
                                                               sink.Report(i / 4.0, $"Step {i} of 4")
                                                               Await Task.Delay(350, cancel)
                                                           Next
                                                       End Function)
                                                   Return Task.CompletedTask
                                               End Function) With {.Glyph = "action.run"},
                                New KitCommand("run-dialog", "Open the progress dialog",
                                               Function(c)
                                                   c.Session.RunAsync(ProgressJob())
                                                   Return Task.CompletedTask
                                               End Function) With {.Glyph = "action.upload"}
                            }
                        }
                    }
                }
            }
        }
        Return New PageNode("ui-32", "UI-32 Progress", "action.refresh") With {
            .Purpose = "The determinate bar with its count, the indeterminate bar, the Cancel answer.",
            .Content = Function() page
        }
    End Function

    Private Shared Function ProgressJob() As ProgressDialog
        Return New ProgressDialog(
            "gallery-progress", "Copying items",
            Async Function(sink, cancel)
                sink.Stage(0)
                sink.Report(Nothing, "Preparing..")
                Await Task.Delay(300, cancel)
                sink.Stage(1)
                For i As Integer = 1 To 6
                    cancel.ThrowIfCancellationRequested()
                    sink.Report(i / 6.0, $"Copied {i} of 6")
                    Await Task.Delay(350, cancel)
                Next
                sink.Stage(2)
                sink.Report(1.0, "Check complete.")
                Return JobResult.Done("Copied items: 6")
            End Function) With {
            .Stages = New String() {"Prepare", "Copy", "Check"}
        }
    End Function

    Friend Shared Function Tooltips() As PageNode
        Dim page As New CustomPage With {
            .Create = Function(session) BuildTooltipBody(session)
        }
        Return New PageNode("ui-33", "UI-33 Tooltips", "app.info") With {
            .Purpose = "One or two lines on the raised surface, a 1-unit border, the text ink.",
            .Content = Function() page
        }
    End Function

    Private Shared Function BuildTooltipBody(session As IPageSession) As FrameworkElement
        Dim context As Func(Of CommandContext) =
            Function() New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session)
        Dim bar As New KitCommandBar(New KitCommand() {
                New KitCommand("hinted", "Hover this button", Function(c) Task.CompletedTask) With {
                    .Glyph = "action.show-code",
                    .Hint = "One line, the raised surface, the text ink."},
                New KitCommand("two-lines", "Two lines", Function(c) Task.CompletedTask) With {
                    .Glyph = "app.help",
                    .Hint = "The first line names the command." & Environment.NewLine & "The second says what it does."}
            }, context)
        Dim panel As New DockPanel With {.LastChildFill = True}
        DockPanel.SetDock(bar, Dock.Top)
        panel.Children.Add(bar)
        panel.Children.Add(New TextBlock With {
            .Text = "Hover the buttons above; a disabled button keeps its tooltip (show on disabled).",
            .Margin = New Thickness(12),
            .VerticalAlignment = VerticalAlignment.Center
        })
        Return panel
    End Function

    Friend Shared Function ScrollBars() As PageNode
        Dim panel As New StackPanel()
        For i As Integer = 1 To 40
            panel.Children.Add(New TextBlock With {
                .Text = $"Scroll line {i} - the classic bar: always visible where content overflows, 16 wide, the system bar.",
                .Margin = New Thickness(4, 6, 4, 6)})
        Next
        Dim page As New CustomPage With {
            .Create = Function(session) New ScrollViewer With {.Content = panel}
        }
        Return New PageNode("ui-35", "UI-35 Scroll bars", "nav.scroll-top") With {
            .Purpose = "Classic bars: always visible where the body overflows.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function FloatingNotice() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("notice", "Floating notice") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("shape", "The window") With {
                            .Value = Function() "Small, always on top: its glyph, its words, its elapsed time."},
                        New ActionSetting("show", "Show one") With {
                            .Commands = New KitCommand() {
                                New KitCommand("toast", "Toast",
                                               Function(c)
                                                   KitNotices.Show(New NoticeSpec("gallery-toast", NoticeKind.Toast,
                                                       Function() "The list was refreshed.") With {
                                                       .Tone = Tone.Ok,
                                                       .Glyph = "status.ok",
                                                       .Timeout = TimeSpan.FromSeconds(4)})
                                                   Return Task.CompletedTask
                                               End Function) With {.Glyph = "status.ok"},
                                New KitCommand("chip", "On-air chip",
                                               Function(c)
                                                   KitNotices.Show(New NoticeSpec("gallery-chip", NoticeKind.Chip,
                                                       Function() "Live") With {
                                                       .Tone = Tone.Info,
                                                       .Glyph = "feature.live-broadcast"})
                                                   Return Task.CompletedTask
                                               End Function) With {.Glyph = "feature.live-broadcast"},
                                New KitCommand("consent", "Consent",
                                               Function(c)
                                                   KitNotices.Show(New NoticeSpec("gallery-consent", NoticeKind.Consent,
                                                       Function() "Allow the gallery to continue?") With {
                                                       .Tone = Tone.Warning,
                                                       .Glyph = "status.warning",
                                                       .Commands = New KitCommand() {
                                                           New KitCommand("yes", "Allow", Function(cc) Task.CompletedTask),
                                                           New KitCommand("no", "Deny", Function(cc) Task.CompletedTask)
                                                       }})
                                                   Return Task.CompletedTask
                                               End Function) With {.Glyph = "status.warning"}
                            }
                        }
                    }
                }
            }
        }
        Return New PageNode("ui-36", "UI-36 Floating notice and on-air chip", "feature.live-broadcast") With {
            .Purpose = "The small always-on-top window of a live broadcast or a transient notice.",
            .Content = Function() page
        }
    End Function

End Class
