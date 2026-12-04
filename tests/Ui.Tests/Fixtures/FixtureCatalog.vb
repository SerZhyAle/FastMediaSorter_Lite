Option Strict On

Imports Sza.UiKit.Model

Friend NotInheritable Class FixtureCatalog
    Friend Const ProgramId As String = "fixture"
    Friend Const WindowId As String = "kit-fixture"
    Friend Const ContextKey As String = "KitFixture"

    Private Sub New()
    End Sub

    Friend Shared Function Catalog() As KitCatalog
        Dim win As New WindowSpec(
            WindowId,
            Function() "Kit Fixture",
            Function()
                Dim stage04Pages = Stage04Fixture.Pages()
                Dim entries(stage04Pages.Length) As NavEntry
                entries(0) = FixtureWindows.Page(New FixtureWindows.Store())
                Array.Copy(stage04Pages, 0, entries, 1, stage04Pages.Length)
                Return New NavTree With {
                    .Sections = {
                        New NavSection("fixture", "") With {.Entries = entries}
                    }
                }
            End Function) With {
            .Kind = WindowKind.Shell,
            .ContextKey = ContextKey,
            .FirstPage = "list-operations",
            .Searchable = True
        }

        Return New KitCatalog(ProgramId, {win}, Stage04Fixture.Dialogs())
    End Function

End Class
