Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>The gallery pages of inventory section 7, dialogs (FMSWIN-0576 P3): the dialog frame,
''' the nine accepted frames D1 to D9, the message inside a dialog and the window-opening rules.
''' Every frame opens live from its page, owned by the gallery window.</summary>
Friend NotInheritable Class DialogPages

    Private Sub New()
    End Sub

    Friend Shared Function DialogFrame() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("frame", "Dialog frame") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("frame", "The frame") With {
                            .Value = Function() "Caption bar with the close button only; body with 12 padding; the answer row 40 high with a hairline above."},
                        New InfoSetting("answers", "Answers") With {
                            .Value = Function() "At the reading end; the default answer carries the ring, a destructive one the danger ink."},
                        New ActionSetting("open", "Open D1") With {
                            .Commands = New KitCommand() {
                                New KitCommand("question", "A question",
                                               Function(c)
                                                   c.Session.ShowAsync(New QuestionDialog(
                                                       "gallery-d1", "Leave the page?",
                                                       "The draft has changes that were not applied.") With {
                                                       .Detail = "Leaving now keeps the draft for the next visit.",
                                                       .Severity = Tone.Warning,
                                                       .Answers = {New DialogAnswer("stay", "Stay", AnswerRole.Cancel) With {.IsDefault = True},
                                                                   New DialogAnswer("leave", "Leave", AnswerRole.Affirmative)}
                                                   })
                                                   Return Task.CompletedTask
                                               End Function) With {.Glyph = "status.warning"}
                            }
                        }
                    }
                }
            }
        }
        Return New PageNode("ui-37", "UI-37 Dialog frame", "nav.restore") With {
            .Purpose = "The frame every dialog is drawn in: caption, body, answer row.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function NineFrames() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("frames", "The nine dialog frames") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("list", "D1 to D9") With {
                            .Value = Function() "Question, progress, report, secret, item editor, picker, wizard, hand-over, floating notice."},
                        New ActionSetting("d2", "D2 Progress") With {
                            .Commands = New KitCommand() {
                                New KitCommand("progress", "Copy six items",
                                               Function(c)
                                                   c.Session.RunAsync(ProgressFrame())
                                                   Return Task.CompletedTask
                                               End Function) With {.Glyph = "action.upload"}
                            }
                        },
                        New ActionSetting("d3", "D3 Report") With {
                            .Commands = New KitCommand() {
                                New KitCommand("report", "Show a report",
                                               Function(c)
                                                   c.Session.ShowAsync(ReportFrame())
                                                   Return Task.CompletedTask
                                               End Function) With {.Glyph = "content.document"}
                            }
                        },
                        New ActionSetting("d4", "D4 Secret") With {
                            .Commands = New KitCommand() {
                                New KitCommand("secret", "Ask for a password",
                                               Function(c)
                                                   c.Session.ShowAsync(New SecretDialog(
                                                       "gallery-d4", "Access password",
                                                       "Enter the password of the archive.",
                                                       Async Function(secret, cancel)
                                                           Await Task.Delay(20, cancel)
                                                           Return If(secret = "gallery", Nothing, "The password does not fit.")
                                                       End Function) With {
                                                       .FieldCaption = "Password",
                                                       .Remember = New DialogOption("Remember on this computer")
                                                   })
                                                   Return Task.CompletedTask
                                               End Function) With {.Glyph = "action.secure"}
                            }
                        },
                        New ActionSetting("d5", "D5 Item editor") With {
                            .Commands = New KitCommand() {
                                New KitCommand("editor", "Rename an item",
                                               Function(c)
                                                   c.Session.ShowAsync(EditorFrame())
                                                   Return Task.CompletedTask
                                               End Function) With {.Glyph = "action.edit"}
                            }
                        },
                        New ActionSetting("d6", "D6 Picker") With {
                            .Commands = New KitCommand() {
                                New KitCommand("picker", "Pick a folder",
                                               Function(c)
                                                   c.Session.ShowAsync(PickerFrame())
                                                   Return Task.CompletedTask
                                               End Function) With {.Glyph = "action.choose-folder"},
                                New KitCommand("picker-list", "Pick from a list",
                                               Function(c)
                                                   c.Session.ShowAsync(CandidateFrame())
                                                   Return Task.CompletedTask
                                               End Function) With {.Glyph = "view.grid"}
                            }
                        },
                        New ActionSetting("d7", "D7 Wizard") With {
                            .Commands = New KitCommand() {
                                New KitCommand("wizard", "Run the setup wizard",
                                               Function(c)
                                                   c.Session.ShowAsync(WizardFrame())
                                                   Return Task.CompletedTask
                                               End Function) With {.Glyph = "app.tour"}
                            }
                        },
                        New ActionSetting("d8", "D8 Hand-over") With {
                            .Commands = New KitCommand() {
                                New KitCommand("handover", "Show an invitation",
                                               Function(c)
                                                   c.Session.ShowAsync(HandOverFrame())
                                                   Return Task.CompletedTask
                                               End Function) With {.Glyph = "content.invitation"}
                            }
                        }
                    }
                }
            }
        }
        Return New PageNode("ui-38", "UI-38 The nine dialog frames", "app.tour") With {
            .Purpose = "One page that opens every accepted frame; D9 lives on the notice page.",
            .Content = Function() page
        }
    End Function

    Private Shared Function ProgressFrame() As ProgressDialog
        Return New ProgressDialog(
            "gallery-d2", "Copying items",
            Async Function(sink, cancel)
                sink.Stage(0)
                sink.Report(Nothing, "Preparing..")
                Await Task.Delay(300, cancel)
                sink.Stage(1)
                For i As Integer = 1 To 6
                    cancel.ThrowIfCancellationRequested()
                    sink.Report(i / 6.0, $"Copied {i} of 6")
                    Await Task.Delay(300, cancel)
                Next
                Return JobResult.Done("Copied items: 6", ReportFrame())
            End Function) With {
            .Stages = New String() {"Prepare", "Copy"}
        }
    End Function

    Private Shared Function ReportFrame() As ReportDialog
        Return New ReportDialog("gallery-d3", "Copy report", "Copying finished.") With {
            .Severity = Tone.Ok,
            .Sections = New ReportSection() {
                New ReportSection("Totals", New ReportLine() {
                    New ReportLine("Copied", "6"),
                    New ReportLine("Skipped", "0") With {.Tone = Tone.Warning}
                }),
                New ReportSection("Destination", New ReportLine() {
                    New ReportLine("Folder", "D:\Gallery\2026")
                })
            },
            .CopyText = Function() "Copied: 6; Skipped: 0"
        }
    End Function

    Private Shared Function EditorFrame() As EditorDialog
        Dim draft As New DraftValues()
        Dim nameRow As New TextSetting("name", "The new name") With {
            .Read = Function() "capture-2026.png",
            .Description = "The extension can stay as it is.",
            .Validate = Function(text) If(String.IsNullOrWhiteSpace(text), "Enter a name.", Nothing)
        }
        Return New EditorDialog(
            "gallery-d5", "Rename the item",
            New SettingGroup() {New SettingGroup("rename", "") With {.Rows = New SettingBase() {nameRow}}},
            Function(values, cancel)
                Return Task.FromResult(DraftResult.Applied)
            End Function) With {
            .SaveCaption = "Rename",
            .InitialFocus = "name",
            .SelectAllOnFocus = True,
            .Draft = draft
        }
    End Function

    Private Shared Function PickerFrame() As PickerDialog
        Return New PickerDialog("gallery-d6-path", "Pick a folder", PickerKind.Path) With {
            .PathKind = PathKind.Folder,
            .Initial = "D:\Gallery",
            .KnownPlaces = Function() New ChoiceItem() {
                New ChoiceItem("D:\Gallery\2026", "Gallery 2026") With {.Image = "nav.back"},
                New ChoiceItem("E:\Shots", "Shots") With {.Image = "nav.back"}
            },
            .Validate = Function(path) If(String.IsNullOrWhiteSpace(path), "Name a folder.", Nothing)
        }
    End Function

    Private Shared Function CandidateFrame() As PickerDialog
        Dim rows As Tuple(Of String, String, String)() = {
            Tuple.Create("dev-1", "Camera", "192.168.1.24"),
            Tuple.Create("dev-2", "Tablet", "192.168.1.31"),
            Tuple.Create("dev-3", "Laptop", "192.168.1.52")
        }
        Dim list As New ListSpec(Of Tuple(Of String, String, String))(
            "gallery-devices",
            Function(d) d.Item1,
            Function(cancel) Task.FromResult(Of IReadOnlyList(Of Tuple(Of String, String, String)))(rows)) With {
            .Columns = {
                New ListColumn(Of Tuple(Of String, String, String))("name", "Device", Function(d) d.Item2) With {.Required = True, .Weight = 2},
                New ListColumn(Of Tuple(Of String, String, String))("addr", "Address", Function(d) d.Item3) With {.Weight = 1, .LtrValue = True}
            }
        }
        Return New PickerDialog("gallery-d6-list", "Pick a device", PickerKind.Candidates) With {
            .Candidates = list,
            .Preview = Function(key)
                           Dim found = rows.FirstOrDefault(Function(d) d.Item1 = key)
                           If found Is Nothing Then Return Nothing
                           Return New SettingGroup() {
                               New SettingGroup("device", "Details") With {
                                   .Rows = New SettingBase() {
                                       New InfoSetting("dev-name", "Device") With {.Value = Function() found.Item2},
                                       New InfoSetting("dev-addr", "Address") With {.Value = Function() found.Item3, .IsData = True}
                                   }
                               }
                           }
                       End Function
        }
    End Function

    Private Shared Function WizardFrame() As WizardDialog
        Dim draft As New DraftValues()
        Dim step1 As New WizardStep("step1", "Name", New SettingGroup() {
                New SettingGroup("g1", "") With {
                    .Rows = New SettingBase() {
                        New TextSetting("server-name", "The name") With {
                            .Read = Function() "Gallery",
                            .Validate = Function(t) If(String.IsNullOrWhiteSpace(t), "Enter a name.", Nothing)}
                    }
                }
            }) With {
            .Purpose = "Give the name the wizard will use."
        }
        Dim step2 As New WizardStep("step2", "Folder", New SettingGroup() {
                New SettingGroup("g2", "") With {
                    .Rows = New SettingBase() {
                        New TextSetting("folder", "The folder") With {.Read = Function() "D:\Gallery"}
                    }
                }
            }) With {
            .Purpose = "This step can be skipped and set later.",
            .Skippable = True
        }
        Return New WizardDialog(
            "gallery-d7", "Setup wizard",
            New WizardStep() {step1, step2},
            Function(values, ct) Task.FromResult(DraftResult.Applied)) With {
            .FinishCaption = "Finish",
            .Draft = draft
        }
    End Function

    Private Shared Function HandOverFrame() As HandOverDialog
        Return New HandOverDialog(
            "gallery-d8", "An invitation",
            "Pass this code to the guest. It is shown once.",
            Function() "sza://invite/9A4F-7C2E-11B0-88D3") With {
            .IsSecret = True,
            .ShowQr = True,
            .SaveFileName = "invitation.txt",
            .Warning = "After the window closes the code cannot be shown again.",
            .ExpiresAt = Function() DateTime.Now.AddMinutes(10)
        }
    End Function

    Friend Shared Function DialogMessage() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("message", "Message inside a dialog") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("shape", "The message") With {
                            .Value = Function() "Status glyph, a heading in weight 600 that is the question itself, the consequences, per-answer explanations."},
                        New ActionSetting("open", "See it") With {
                            .Commands = New KitCommand() {
                                New KitCommand("show", "Open the question",
                                               Function(c)
                                                   c.Session.ShowAsync(New QuestionDialog(
                                                       "gallery-d9-msg", "Delete the shelf?",
                                                       "Delete the shelf with its 6 items?") With {
                                                       .Detail = "The items leave for the recycle bin; the shelf is removed at once.",
                                                       .Severity = Tone.Warning,
                                                       .Details = Function() New String() {
                                                           "capture-2026.png", "shelf-2026.jpg", "walk-2026.mp4"
                                                       },
                                                       .Option = New DialogOption("Do not ask again"),
                                                       .Answers = {New DialogAnswer("cancel", "Cancel", AnswerRole.Cancel) With {.IsDefault = True},
                                                                   New DialogAnswer("delete", "Delete", AnswerRole.Destructive)}
                                                   })
                                                   Return Task.CompletedTask
                                               End Function) With {.Glyph = "status.warning"}
                            }
                        }
                    }
                }
            }
        }
        Return New PageNode("ui-39", "UI-39 Message inside a dialog", "status.ok") With {
            .Purpose = "The question as the heading, the consequences under it, an answer line per answer.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function OpeningAWindow() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("opening", "Opening a window") With {
                    .Rows = New SettingBase() {
                        New InfoSetting("rule", "The rule") With {
                            .Value = Function() "One opener per window; modeless windows reuse the open instance; a modal dialog is owned by its window."},
                        New ActionSetting("try", "Try it") With {
                            .Commands = New KitCommand() {
                                New KitCommand("open", "Open the canvas window",
                                               Function(c)
                                                   c.Session.OpenWindow("gallery-canvas")
                                                   Return Task.CompletedTask
                                               End Function) With {.Glyph = "nav.open-external"},
                                New KitCommand("reuse", "Open it again",
                                               Function(c)
                                                   c.Session.OpenWindow("gallery-canvas")
                                                   Return Task.CompletedTask
                                               End Function) With {
                                    .Hint = "The open instance is activated, not duplicated."},
                                New KitCommand("modal", "Open a modal dialog",
                                               Function(c)
                                                   c.Session.ShowAsync(New QuestionDialog(
                                                       "gallery-modal", "A modal frame",
                                                       "This dialog is owned by the gallery window and follows it.") With {
                                                       .Modal = True
                                                   })
                                                   Return Task.CompletedTask
                                               End Function) With {.Glyph = "nav.go-to"}
                            }
                        }
                    }
                }
            }
        }
        Return New PageNode("ui-40", "UI-40 Opening a window", "nav.go-to") With {
            .Purpose = "One opener per window, reuse for modeless, ownership for modal.",
            .Content = Function() page
        }
    End Function

End Class
