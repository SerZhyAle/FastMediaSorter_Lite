Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System
Imports System.Collections.Generic
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model

Namespace Fixtures

    ''' <summary>The window the shell is shown with. It belongs to no program catalog and no program opens it.</summary>
    Friend NotInheritable Class ShellSample
        Private Sub New()
        End Sub

        Friend Const WindowId As String = "shell-sample"
        Friend Const ScheduledId As String = "shell-sample-scheduled"
        Friend Const ServerId As String = "shell-sample-server"

        Friend Shared Property LiveBadge As String = "1"
        Friend Shared Property FoldersState As Availability = Nothing
        Friend Shared Property Status As StatusLine =
            New StatusLine With {.Text = "Общий доступ работает", .Tone = Tone.Ok}
        Friend Shared Property JumpCount As Integer

        Friend Shared Sub Reset()
            LiveBadge = "1"
            FoldersState = Nothing
            Status = New StatusLine With {.Text = "Общий доступ работает", .Tone = Tone.Ok}
            JumpCount = 0
        End Sub

        Friend Shared Function Catalog() As KitCatalog
            Return New KitCatalog("manager",
                                  New WindowSpec() {Window(), Target(ScheduledId, "Операции по расписанию", "app.schedule"),
                                                    Target(ServerId, "Сервер обмена", "source.exchange-server")},
                                  Array.Empty(Of DialogScene)())
        End Function

        Friend Shared Function Window() As WindowSpec
            Return New WindowSpec(WindowId, Function() "Образец окна", AddressOf Tree) With {
                .ContextKey = "ShellSample_Context",
                .PlacementKey = "ShellSample_Bounds",
                .HelpSurface = "share-main",
                .FirstPage = "overview",
                .Aliases = New Dictionary(Of String, String) From {{"shares", "folders"}},
                .StatusLine = Function() Status}
        End Function

        Private Shared Function Target(id As String, title As String, glyph As String) As WindowSpec
            Dim page = NewPage("main", title, glyph, "Окно, которое открывает строка перехода.", 1)
            Return New WindowSpec(id, Function() title, Function() NavTree.Single(page)) With {
                .Kind = WindowKind.SinglePage}
        End Function

        Friend Shared Function Tree() As NavTree
            Dim overview = NewPage("overview", "Обзор", "app.info",
                                   "Состояние частей программы.", 2)

            Dim folders = NewPage("folders", "Общие папки", "content.folder",
                                  "Папки этого компьютера, открытые другим устройствам.", 3)
            folders.Part = "sharing"
            folders.IdentityInk = "sample"
            folders.Keywords = New String() {"доступ", "шара"}
            folders.Availability = Function() If(FoldersState, Availability.Ready)
            folders.Children = New PageNode() {
                NewPage("folders-smb", "Сетевые папки Windows", "content.folder",
                        "Папки, открытые по сети Windows.", 2),
                NewPage("folders-sftp", "SFTP", "content.folder",
                        "Папки, открытые по SFTP.", 2)}

            Dim live = NewPage("live", "Трансляция", "feature.live-broadcast",
                               "Передача экрана и камеры на другие устройства.", 1)
            live.Part = "sharing"
            live.Badge = Function() LiveBadge
            live.BadgeTone = Function() Tone.Danger

            Dim scheduled = New JumpNode("scheduled", "Операции по расписанию", "app.schedule",
                                         Sub(session)
                                             JumpCount += 1
                                             session.OpenWindow(ScheduledId)
                                         End Sub) With {
                .Part = "scheduling",
                .TargetWindow = ScheduledId,
                .Keywords = New String() {"расписание", "задачи"}}

            Dim server = New JumpNode("server", "Сервер обмена", "source.exchange-server",
                                      Sub(session)
                                          JumpCount += 1
                                          session.OpenWindow(ServerId)
                                      End Sub) With {
                .Part = "exchange-server",
                .TargetWindow = ServerId}

            Dim about = NewPage("about", "О программе", "app.help",
                                "Версия и лицензии.", 0)

            Return New NavTree With {
                .Sections = New NavSection() {
                    New NavSection("work", "Работа") With {.Entries = New NavEntry() {overview, folders}},
                    New NavSection("service", "Сервис") With {.Entries = New NavEntry() {live, scheduled, server}},
                    New NavSection("more", "") With {.Entries = New NavEntry() {about}}}}
        End Function

        Private Shared Function NewPage(id As String, caption As String, glyph As String,
                                        purpose As String, groups As Integer) As PageNode
            Return New PageNode(id, caption, glyph) With {
                .Purpose = purpose,
                .Content = Function() NewContent(id, groups)}
        End Function

        Private Shared Function NewContent(pageId As String, groups As Integer) As PageContent
            Dim list As New List(Of SettingGroup)
            For g = 1 To groups
                Dim values(2) As Boolean
                Dim rows As New List(Of SettingBase)
                For r = 0 To 2
                    Dim slot = r
                    rows.Add(New BoolSetting(pageId & "-g" & g.ToString() & "-r" & (r + 1).ToString(),
                                             "Параметр " & (r + 1).ToString()) With {
                        .Read = Function() values(slot),
                        .Write = Sub(value) values(slot) = value})
                Next
                list.Add(New SettingGroup(pageId & "-g" & g.ToString(), "Группа " & g.ToString()) With {
                    .InitiallyOpen = (g = 1),
                    .Rows = rows.ToArray()})
            Next
            Return New SettingsPage With {.Groups = list.ToArray()}
        End Function
    End Class

End Namespace
