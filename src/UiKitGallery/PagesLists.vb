Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Model

''' <summary>The gallery pages of inventory section 5, lists and details (FMSWIN-0576 P3): the list
''' with columns and its selection states, the details pane, the placeholder family (empty,
''' loading, error) and the hand-written body composed only from the kit's public controls.</summary>
Friend NotInheritable Class ListPages

    Private Sub New()
    End Sub

    ''' <summary>The row of the gallery's own list.</summary>
    Public Class GalleryItem
        Public Property Id As String
        Public Property Name As String
        Public Property Action As String
        Public Property Source As String
        Public Property NextRun As DateTime?
        Public Property Result As String
        Public Property Ok As Boolean
    End Class

    Private Shared Function Rows(count As Integer) As List(Of GalleryItem)
        Dim items As New List(Of GalleryItem)(count)
        For i As Integer = 0 To count - 1
            items.Add(New GalleryItem With {
                .Id = "item-" & i.ToString("D3"),
                .Name = "Capture " & (i + 1).ToString(),
                .Action = If(i Mod 2 = 0, "Copy", "Move"),
                .Source = "D:\Gallery\Shelf with a long name " & (i + 1).ToString(),
                .NextRun = If(i Mod 7 = 3, CType(Nothing, DateTime?), New DateTime(2026, 12, 6, 3, 0, 0).AddHours(i)),
                .Result = If(i Mod 11 = 5, "Error: the folder is missing", "Done"),
                .Ok = (i Mod 11 <> 5)
            })
        Next
        Return items
    End Function

    Private Shared ReadOnly Data As List(Of GalleryItem) = Rows(40)

    Private Shared Function BaseList(id As String) As ListSpec(Of GalleryItem)
        Dim list As New ListSpec(Of GalleryItem)(
            id,
            Function(row) row.Id,
            Function(cancel) Task.FromResult(Of IReadOnlyList(Of GalleryItem))(Data.ToArray()))
        list.Columns = {
            New ListColumn(Of GalleryItem)("name", "Name", Function(row) row.Name) With {
                .Required = True, .MinWidth = 140, .Weight = 2,
                .Secondary = Function(row) row.Action},
            New ListColumn(Of GalleryItem)("source", "Source", Function(row) row.Source) With {
                .MinWidth = 120, .Weight = 3, .Priority = 2, .Trim = ColumnTrim.Middle, .LtrValue = True},
            New ListColumn(Of GalleryItem)("next", "Next run",
                    Function(row) If(row.NextRun.HasValue, row.NextRun.Value.ToString("g"), "Not scheduled")) With {
                .MinWidth = 110, .Weight = 0, .Priority = 1, .Align = ColumnAlign.End,
                .SortKey = Function(row) If(row.NextRun.HasValue, CType(row.NextRun.Value, IComparable), Nothing)},
            New ListColumn(Of GalleryItem)("result", "Result", Function(row) row.Result) With {
                .MinWidth = 100, .Weight = 1, .Priority = 3,
                .Tone = Function(row) If(row.Ok, Tone.Neutral, Tone.Danger)},
            New ListColumn(Of GalleryItem)("id", "Identifier", Function(row) row.Id) With {
                .DefaultVisible = False, .MinWidth = 80, .Weight = 0, .Priority = 4, .LtrValue = True}
        }
        list.Commands = {
            New KitCommand("new", "New..", Function(c) Task.CompletedTask) With {
                .Rank = CommandRank.Primary, .Glyph = "action.add", .Shortcut = "Ctrl+N"},
            New KitCommand("open", "Open", Function(c) Task.CompletedTask) With {
                .NeedsSelection = True, .SingleSelection = True, .Glyph = "action.edit",
                .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                .DisabledReason = Function(c) "Select exactly one row."},
            New KitCommand("run", "Run now", Function(c) Task.CompletedTask) With {
                .NeedsSelection = True, .Glyph = "action.run", .Place = CommandPlace.Bar Or CommandPlace.RowMenu},
            New KitCommand("export", "Export..", Function(c) Task.CompletedTask) With {.Place = CommandPlace.More},
            New KitCommand("delete", "Delete", Function(c) Task.CompletedTask) With {
                .Rank = CommandRank.Destructive, .NeedsSelection = True, .Glyph = "action.delete",
                .Shortcut = "Delete", .Place = CommandPlace.Bar Or CommandPlace.RowMenu,
                .Confirm = Function(c) New QuestionDialog(
                    "confirm-delete", "Delete", "Delete the selected rows?") With {
                    .Severity = Tone.Warning,
                    .Details = Function() c.SelectedKeys,
                    .Answers = {New DialogAnswer("cancel", "Cancel", AnswerRole.Cancel) With {.IsDefault = True},
                                New DialogAnswer("delete", "Delete", AnswerRole.Destructive)}}}
        }
        list.DefaultCommand = "open"
        list.DefaultSort = "name"
        list.Filter = True
        Return list
    End Function

    Friend Shared Function ListWithColumns() As PageNode
        Dim list = BaseList("ui-25-items")
        list.Checked = Function(row) row.Ok
        list.SetChecked = Sub(row, value) row.Ok = value
        list.CheckCaption = "Included"
        list.MultiSelect = True
        list.RowTone = Function(row) If(row.Ok, Tone.Neutral, Tone.Warning)
        list.DetailsPlace = DetailsPlace.Below
        list.Details = Function(row) New SettingGroup() {
            New SettingGroup("row-details", row.Name) With {
                .Rows = New SettingBase() {
                    New InfoSetting("d-source", "Source") With {.Value = Function() row.Source, .IsData = True},
                    New InfoSetting("d-result", "Result") With {.Value = Function() row.Result}
                }
            }
        }
        Dim page As New ListPage With {.List = list}
        Return New PageNode("ui-25", "UI-25 List with columns", "view.grid") With {
            .Purpose = "Raised surface in a frame, header 24, rows 20, zebra fill, no grid lines.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function Selection() As PageNode
        Dim list = BaseList("ui-26-items")
        list.MultiSelect = False
        list.Checked = Nothing
        list.SetChecked = Nothing
        list.DetailsPlace = DetailsPlace.None
        Dim page As New ListPage With {.List = list}
        Return New PageNode("ui-26", "UI-26 Selection", "action.confirm") With {
            .Purpose = "Selected focused and not, hovered, the row menu row; the open page marked by more than colour.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function DetailsPane() As PageNode
        Dim list = BaseList("ui-27-items")
        list.MultiSelect = False
        list.Checked = Nothing
        list.SetChecked = Nothing
        list.DetailsPlace = DetailsPlace.Below
        list.Details = Function(row) New SettingGroup() {
            New SettingGroup("details", row.Name) With {
                .Rows = New SettingBase() {
                    New InfoSetting("d-source", "Source") With {.Value = Function() row.Source, .IsData = True},
                    New InfoSetting("d-action", "Action") With {.Value = Function() row.Action},
                    New InfoSetting("d-result", "Result") With {.Value = Function() row.Result},
                    New InfoSetting("d-next", "Next run") With {
                        .Value = Function() If(row.NextRun.HasValue, row.NextRun.Value.ToString("g"), "Not scheduled")}
                }
            }
        }
        Dim page As New ListPage With {.List = list}
        Return New PageNode("ui-27", "UI-27 Details pane", "content.document") With {
            .Purpose = "Under the list: the selected name in weight 600, then muted key and selectable value pairs.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function Placeholders() As PageNode
        Dim filled = BaseList("ui-28-filled")
        filled.Checked = Nothing
        filled.SetChecked = Nothing
        filled.DetailsPlace = DetailsPlace.None

        Dim emptyList As New ListSpec(Of GalleryItem)(
            "ui-28-empty",
            Function(row) row.Id,
            Function(cancel) Task.FromResult(Of IReadOnlyList(Of GalleryItem))(Array.Empty(Of GalleryItem)()))
        emptyList.Columns = filled.Columns
        emptyList.Commands = filled.Commands
        emptyList.DefaultCommand = "new"
        emptyList.Empty = Function() New EmptyState("No items yet.") With {
            .Detail = "Create the first one - it will appear in this list.",
            .Command = New KitCommand("new", "New..", Function(c) Task.CompletedTask) With {
                .Glyph = "action.add", .Rank = CommandRank.Primary}}

        Dim loadingList As New ListSpec(Of GalleryItem)(
            "ui-28-loading",
            Function(row) row.Id,
            Async Function(cancel As CancellationToken) As Task(Of IReadOnlyList(Of GalleryItem))
                Await Task.Delay(1500, cancel)
                Return Data.ToArray()
            End Function)
        loadingList.Columns = filled.Columns
        loadingList.Commands = filled.Commands

        Dim errorList As New ListSpec(Of GalleryItem)(
            "ui-28-error",
            Function(row) row.Id,
            Function(cancel) Task.FromResult(Of IReadOnlyList(Of GalleryItem))(Array.Empty(Of GalleryItem)()))
        errorList.Columns = filled.Columns
        errorList.Commands = filled.Commands
        errorList.Empty = Function() New EmptyState("The list could not be read.") With {
            .Detail = "The store answered with an error.",
            .Glyph = "status.error",
            .Command = New KitCommand("retry", "Retry", Function(c) Task.CompletedTask) With {.Glyph = "action.refresh"}}

        Dim page As New ListPage With {
            .Views = New ListPageView() {
                New ListPageView("filled", "Filled", filled),
                New ListPageView("empty", "Empty", emptyList),
                New ListPageView("loading", "Loading", loadingList),
                New ListPageView("error", "Error", errorList)
            }
        }
        Return New PageNode("ui-28", "UI-28 Placeholder, empty, loading, error", "status.unknown") With {
            .Purpose = "A muted line that says why the place is empty, loading with its bar, an error with its one command.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function Tabs() As PageNode
        Dim flat = BaseList("ui-34-flat")
        flat.Checked = Nothing
        flat.SetChecked = Nothing
        flat.DetailsPlace = DetailsPlace.None

        Dim grouped = BaseList("ui-34-grouped")
        grouped.Checked = Nothing
        grouped.SetChecked = Nothing
        grouped.DetailsPlace = DetailsPlace.None
        grouped.GroupKey = Function(row) row.Action
        grouped.GroupCaption = Function(key) key
        grouped.Facets = {
            New ListFacet(Of GalleryItem)(
                "state", "State",
                Function() New ChoiceItem() {
                    New ChoiceItem("", "All"),
                    New ChoiceItem("ok", "Done"),
                    New ChoiceItem("failed", "Failed")
                },
                Function(row, choiceId)
                    If String.Equals(choiceId, "ok", StringComparison.Ordinal) Then Return row.Ok
                    If String.Equals(choiceId, "failed", StringComparison.Ordinal) Then Return Not row.Ok
                    Return True
                End Function)
        }

        Dim page As New ListPage With {
            .Views = New ListPageView() {
                New ListPageView("flat", "All items", flat),
                New ListPageView("grouped", "By action", grouped)
            }
        }
        Return New PageNode("ui-34", "UI-34 Tabs", "media.slideshow") With {
            .Purpose = "24 high on a hairline, the selected tab ringed; tabs divide the views of one object.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function BodyControls() As PageNode
        Dim page As New CustomPage With {
            .Create = Function(session) BuildBody(session)
        }
        Return New PageNode("ui-29", "UI-29 Controls of a hand-written body", "action.choose-folder") With {
            .Purpose = "A body composed only from the kit's public controls: path bar, chips, split, tree, text box, answer row.",
            .Content = Function() page
        }
    End Function

    Friend Shared Function BuildBody(session As IPageSession) As FrameworkElement
        Dim root As New DockPanel With {.LastChildFill = True}

        Dim pathSpec As New PathBarSpec(
            Function() New PathCrumb() {
                New PathCrumb("D:\", "D:\") With {.Glyph = "nav.back"},
                New PathCrumb("D:\Gallery", "Gallery") With {.Glyph = "nav.back"},
                New PathCrumb("D:\Gallery\2026", "2026") With {.Glyph = "nav.back"}
            },
            Function(path) Task.FromResult(Of String)(Nothing)) With {
            .EditText = Function() "D:\Gallery\2026"
        }
        Dim pathBar As New KitPathBar(pathSpec)
        DockPanel.SetDock(pathBar, Dock.Top)
        root.Children.Add(pathBar)

        Dim chips As New KitChipStrip(
            Function() New KitChip() {
                New KitChip("chip-1", "1", "Archive") With {.Tone = Tone.Ok},
                New KitChip("chip-2", "2", "Favourites") With {.Tone = Tone.Info},
                New KitChip("chip-3", "3", "To delete") With {.Tone = Tone.Danger}
            })
        DockPanel.SetDock(chips, Dock.Bottom)
        root.Children.Add(chips)

        Dim treeSpec As New TreeSpec(
            "body-places",
            Function() New TreeNodeSpec() {
                New TreeNodeSpec("body-photos", "Photos", "content.folder") With {.HasChildren = True},
                New TreeNodeSpec("body-videos", "Videos", "content.video") With {.HasChildren = False}
            },
            Function(parentId, ct)
                Return Task.FromResult(New TreeNodeSpec() {
                    New TreeNodeSpec("body-2025", "2025", "content.folder") With {.HasChildren = False},
                    New TreeNodeSpec("body-2026", "2026", "content.folder") With {.HasChildren = False}
                })
            End Function)
        Dim tree As New KitTree(treeSpec, session)

        Dim right As New DockPanel With {.LastChildFill = True}
        Dim textBox As New KitTextBox With {.Placeholder = "Filter this pane.."}
        DockPanel.SetDock(textBox, Dock.Top)
        right.Children.Add(textBox)
        Dim answerRow As New KitAnswerRow(New KitCommand() {
                New KitCommand("apply", "Apply", Function(c) Task.CompletedTask) With {
                    .Rank = CommandRank.Primary},
                New KitCommand("cancel", "Cancel", Function(c) Task.CompletedTask)
            },
            Function() New CommandContext(Array.Empty(Of String)(), Array.Empty(Of Object)(), session))
        DockPanel.SetDock(answerRow, Dock.Bottom)
        right.Children.Add(answerRow)
        right.Children.Add(New TextBlock With {
            .Text = "The body of a window that is not declared: only public kit controls, no private variants.",
            .Margin = New Thickness(12),
            .VerticalAlignment = VerticalAlignment.Center
        })

        Dim split As New KitSplit With {.First = tree, .Second = right, .Ratio = 0.4}
        root.Children.Add(split)
        Return root
    End Function

End Class
