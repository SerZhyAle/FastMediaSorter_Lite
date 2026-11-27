Option Strict On

Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports Fms.UiKit.Dialogs
Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Fms.UiKit.Shell

Friend NotInheritable Class Stage04Fixture
    Private Sub New()
    End Sub

    Friend Shared Function Pages() As PageNode()
        Return {
            New PageNode("list-operations", "Операции", "app.schedule") With {
                .Purpose = "Список операций со сведениями, панелью команд и состояниями.",
                .Content = Function() ListPageFixtures.OperationsPage()
            },
            New PageNode("list-views", "Представления", "app.schedule") With {
                .Purpose = "Переключение между плоским и сгруппированным списком.",
                .Content = Function() ListPageFixtures.TwoViewPage()
            },
            New PageNode("list-editable", "Редактирование", "action.edit") With {
                .Purpose = "Редактирование текста, выбора и сочетаний прямо в строках.",
                .Content = Function() New ListPage With {.List = ListFixtures.Editable(ListFixtures.Rows(10), New List(Of String)())}
            },
            New PageNode("list-files", "Файлы", "nav.folder") With {
                .Purpose = "Таблица, список и плитка с пользовательскими столбцами.",
                .Content = Function() FilesPage()
            },
            New PageNode("body-controls", "Элементы области", "nav.folder") With {
                .Purpose = "Дерево, строка пути, полоса кнопок и разделитель.",
                .Content = Function() BodyControlsFixture.Page()
            },
            New PageNode("notices", "Уведомления", "app.info") With {
                .Purpose = "Всплывающие уведомления, запрос согласия и плавающая плашка.",
                .Content = Function() NoticesPage()
            }
        }
    End Function

    Friend Shared Function Dialogs() As DialogScene()
        Dim winId = FixtureCatalog.WindowId
        Return {
            New DialogScene("fixture-delete-files", winId,
                            Function(state) DialogFixtures.DeleteFiles({"IMG_001.JPG", "IMG_002.JPG", "VID_003.MP4"})) With {.States = {"default"}},
            New DialogScene("fixture-notice", winId,
                            Function(state) DialogFixtures.Notice()) With {.States = {"default"}},
            New DialogScene("fixture-copy", winId,
                            Function(state) DialogFixtures.CopyJob(10, If(state = "failed", 3, -1))) With {.States = {"default", "failed"}},
            New DialogScene("fixture-copy-report", winId,
                            Function(state) DialogFixtures.CopyReport()) With {.States = {"default"}},
            New DialogScene("fixture-secret", winId,
                            Function(state) DialogFixtures.ResourcePassword("secret")) With {.States = {"default", "invalid"}},
            New DialogScene("fixture-rename", winId,
                            Function(state) DialogFixtures.RenameFile("photo.jpg", New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"taken.jpg"})) With {.States = {"default", "invalid"}},
            New DialogScene("fixture-pick-folder", winId,
                            Function(state) DialogFixtures.PickFolder()) With {.States = {"default"}},
            New DialogScene("fixture-pick-device", winId,
                            Function(state) DialogFixtures.PickDevice()) With {.States = {"default"}},
            New DialogScene("fixture-wizard", winId,
                            Function(state) DialogFixtures.SetupWizard()) With {.States = {"default"}},
            New DialogScene("fixture-handover", winId,
                            Function(state) DialogFixtures.Invitation()) With {.States = {"default"}}
        }
    End Function

    Private Shared Function FilesPage() As ListPage
        Dim data = ListFixtures.Rows(20)
        Dim list = ListFixtures.Operations(data, New List(Of String)())
        list.Presentations = ListPresentation.Details Or ListPresentation.Compact Or ListPresentation.Tiles
        list.DefaultPresentation = ListPresentation.Details
        list.Sizing = ColumnSizing.User
        list.DetailsPlace = DetailsPlace.None
        Return New ListPage With {.List = list}
    End Function

    Private Shared Function NoticesPage() As CustomPage
        Return New CustomPage With {
            .Create = Function(session)
                          Dim host As IKitHost = KitApp.Host
                          Dim m = If(host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
                          Dim stack As New StackPanel With {.Margin = New Thickness(m.DialogPad)}
                          Dim specs As NoticeSpec() = {
                              NoticeFixtures.OnAir(DateTime.Now.AddMinutes(-12)),
                              NoticeFixtures.Saved(),
                              NoticeFixtures.Consent()
                          }
                          For i As Integer = 0 To specs.Length - 1
                              Dim body = KitNotices.BuildBody(specs(i), host)
                              body.HorizontalAlignment = HorizontalAlignment.Left
                              If i > 0 Then
                                  body.Margin = New Thickness(0, m.GroupGap, 0, 0)
                              End If
                              stack.Children.Add(body)
                          Next
                          Return stack
                      End Function
        }
    End Function

End Class
