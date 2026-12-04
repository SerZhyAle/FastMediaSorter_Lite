Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading.Tasks
Imports Sza.UiKit.Model

''' <summary>The gallery pages of inventory section 2, groups and rows (FMSWIN-0576 P3): the
''' collapsible group, the setting row with its description and hint, and the two apply modes with
''' a draft that refuses an invalid value - each row shown in the states the inventory accepted.</summary>
Friend NotInheritable Class RowPages

    Private Sub New()
    End Sub

    Friend Shared Function CollapsibleGroup() As PageNode
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("open", "Open group") With {
                    .Summary = Function() "2",
                    .Rows = TwoRows("open")},
                New SettingGroup("collapsed", "Collapsed group") With {
                    .InitiallyOpen = False,
                    .Summary = Function() "2",
                    .Rows = TwoRows("collapsed")},
                New SettingGroup("commands", "Group with commands") With {
                    .Summary = Function() "2",
                    .Rows = TwoRows("commands")},
                New SettingGroup("static", "Static group (never folds)") With {
                    .Collapsible = False,
                    .Rows = TwoRows("static")}
            }
        }
        Return New PageNode("ui-10", "UI-10 Collapsible group", "nav.collapse") With {
            .Purpose = "The 24-unit header band that folds the group: triangle, title, count, summary.",
            .Content = Function() page
        }
    End Function

    Private Shared Function TwoRows(key As String) As SettingBase()
        Dim first As Boolean = True
        Dim second As Boolean = False
        Return New SettingBase() {
            New BoolSetting(key & "-1", "An option inside the group") With {
                .Read = Function() first, .Write = Sub(v) first = v},
            New BoolSetting(key & "-2", "Another option") With {
                .Read = Function() second, .Write = Sub(v) second = v}
        }
    End Function

    Friend Shared Function SettingRow() As PageNode
        Dim path As String = "D:\Gallery"
        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("rows", "Setting rows") With {
                    .Rows = New SettingBase() {
                        New BoolSetting("plain", "A row without a description") With {
                            .Read = Function() True, .Write = Sub(v) Return},
                        New BoolSetting("described", "A row with a description") With {
                            .Description = "The description sits under the row, always visible, in the muted ink.",
                            .Read = Function() True, .Write = Sub(v) Return},
                        New TextSetting("hinted", "A row with a hint") With {
                            .Placeholder = "Type a value..",
                            .Read = Function() "",
                            .Write = Sub(v) Return},
                        New InfoSetting("data", "A data value") With {
                            .Value = Function() "D:\Gallery\capture-2026.png",
                            .IsData = True},
                        New PathSetting("folder", "A path row") With {
                            .PathKind = PathKind.Folder,
                            .Read = Function() path,
                            .Write = Sub(v) path = If(v, path)},
                        New BoolSetting("disabled", "A disabled row") With {
                            .EnabledWhen = Function() False,
                            .DisabledReason = Function() "This row is off while the gallery shows its disabled state.",
                            .Read = Function() False, .Write = Sub(v) Return}
                    }
                }
            }
        }
        Return New PageNode("ui-11", "UI-11 Setting row", "action.edit") With {
            .Purpose = "Caption column, editor beside it, description under the row in the muted ink.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function ApplyModes() As PageNode
        Dim atOnce As Boolean = True
        Dim draftName As String = "Gallery"
        Dim draftPort As Integer = 8080
        Dim draftCheck As Boolean = True

        Dim page As New SettingsPage With {
            .Groups = New SettingGroup() {
                New SettingGroup("at-once", "Writes at once") With {
                    .Rows = New SettingBase() {
                        New BoolSetting("at-once-flag", "This row writes the moment it is changed") With {
                            .Read = Function() atOnce, .Write = Sub(v) atOnce = v}
                    }
                },
                New SettingGroup("draft", "Holds a draft until Apply") With {
                    .Rows = New SettingBase() {
                        New TextSetting("draft-name", "Name") With {
                            .Apply = ApplyMode.Draft,
                            .DraftSet = "gallery",
                            .Read = Function() draftName,
                            .Write = Sub(v) draftName = v},
                        New NumberSetting("draft-port", "Port") With {
                            .Apply = ApplyMode.Draft,
                            .DraftSet = "gallery",
                            .Minimum = 1,
                            .Maximum = 65535,
                            .Validate = Function(v) If(v < 1024, "The port must be 1024 or greater.", Nothing),
                            .Read = Function() draftPort,
                            .Write = Sub(v) draftPort = v},
                        New BoolSetting("draft-check", "Include in the walk") With {
                            .Apply = ApplyMode.Draft,
                            .DraftSet = "gallery",
                            .Read = Function() draftCheck,
                            .Write = Sub(v) draftCheck = v}
                    }
                }
            },
            .DraftSets = New DraftSet() {
                New DraftSet("gallery", "Apply",
                             Function(values)
                                 draftName = values.Get(Of String)("draft-name")
                                 draftPort = values.Get(Of Integer)("draft-port")
                                 draftCheck = values.Get(Of Boolean)("draft-check")
                                 Return Task.FromResult(DraftResult.Applied)
                             End Function) With {
                    .PendingText = Function(values) String.Format("Changed: {0}", values.ChangedIds.Count)}
            }
        }
        Return New PageNode("ui-12", "UI-12 Apply modes and validation", "action.confirm") With {
            .Purpose = "A row writes at once or holds a draft until Apply; a refused value shows the frame and the reason.",
            .Content = Function() page
        }
    End Function

End Class
