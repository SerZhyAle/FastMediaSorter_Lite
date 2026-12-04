Option Strict On

Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports Sza.UiKit.Controls
Imports Sza.UiKit.Model

Friend NotInheritable Class BodyControlsFixture
    Private Sub New()
    End Sub

    Friend Shared Function Page() As CustomPage
        Return New CustomPage With {
            .Create = Function(session) BuildBody(session)
        }
    End Function

    Private Shared Function BuildBody(session As IPageSession) As FrameworkElement
        Dim root As New DockPanel With {.LastChildFill = True}

        Dim pathSpec As New PathBarSpec(
            Function() {
                New PathCrumb("D:\", "D:\") With {.Glyph = "nav.folder"},
                New PathCrumb("D:\Фото", "Фото") With {.Glyph = "nav.folder"},
                New PathCrumb("D:\Фото\2026", "2026") With {.Glyph = "nav.folder"}
            },
            Function(path) Task.FromResult(Of String)(Nothing)) With {
            .EditText = Function() "D:\Фото\2026"
        }
        Dim pathBar As New KitPathBar(pathSpec)
        DockPanel.SetDock(pathBar, Dock.Top)
        root.Children.Add(pathBar)

        Dim chips As New KitChipStrip(
            Function() {
                New KitChip("dest-1", "1", "Архив") With {.Tone = Tone.Ok},
                New KitChip("dest-2", "2", "Избранное") With {.Tone = Tone.Info},
                New KitChip("dest-3", "3", "На удаление") With {.Tone = Tone.Danger}
            })
        DockPanel.SetDock(chips, Dock.Bottom)
        root.Children.Add(chips)

        Dim treeSpec As New TreeSpec(
            "fixture-tree",
            Function() {
                New TreeNodeSpec("h-places", "Расположения", Nothing) With {.IsHeading = True},
                New TreeNodeSpec("root-photos", "Фото", "nav.folder") With {.HasChildren = True},
                New TreeNodeSpec("root-videos", "Видео", "nav.folder") With {.HasChildren = False}
            },
            Function(parentId, ct)
                If parentId = "root-photos" Then
                    Return Task.FromResult({
                        New TreeNodeSpec("child-2025", "2025", "nav.folder"),
                        New TreeNodeSpec("child-2026", "2026", "nav.folder")
                    })
                End If
                Return Task.FromResult(Array.Empty(Of TreeNodeSpec)())
            End Function)
        Dim tree As New KitTree(treeSpec, session)

        Dim rightText As New TextBlock With {
            .Text = "Область содержимого",
            .Margin = New Thickness(12),
            .VerticalAlignment = VerticalAlignment.Center,
            .HorizontalAlignment = HorizontalAlignment.Center
        }
        Dim split As New KitSplit With {
            .First = tree,
            .Second = rightText,
            .Ratio = 0.35
        }
        root.Children.Add(split)
        Return root
    End Function

End Class
