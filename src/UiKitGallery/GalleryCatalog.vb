Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell

''' <summary>The gallery's window inventory (FMSWIN-0576 P3): one shell window whose tree lists
''' every accepted control family of docs/guides/UI_STANDARD_INVENTORY.md by section, one canvas
''' window for the hand-written body and the wrapping command bar, and the jump row that opens it.
''' No product name of this repository appears in any of it.</summary>
Public NotInheritable Class GalleryCatalog

    Friend Const ShellWindowId As String = "gallery"
    Friend Const CanvasWindowId As String = "gallery-canvas"
    Private Const ContextKey As String = "Gallery"

    Private Sub New()
    End Sub

    Friend Shared Function Create(host As GalleryHost) As KitCatalog
        Return New KitCatalog("uikit-gallery",
                              New WindowSpec() {ShellWindow(), CanvasWindow()},
                              Array.Empty(Of DialogScene)())
    End Function

    Friend Shared Function ShellWindow() As WindowSpec
        Return New WindowSpec(ShellWindowId,
                              Function() "Sza UiKit Gallery",
                              Function() Tree()) With {
            .Kind = WindowKind.Shell,
            .ContextKey = ContextKey,
            .PlacementKey = "gallery-shell",
            .Searchable = True,
            .FirstPage = "welcome",
            .StatusLine = Function() New StatusLine With {
                .Text = "Sza.UiKit reference gallery - every accepted control family in its states",
                .Tone = Tone.Neutral}
        }
    End Function

    Friend Shared Function CanvasWindow() As WindowSpec
        Dim body As New PageNode("canvas-body", "Hand-written body", "action.choose-folder") With {
            .Purpose = "The same public controls in a Canvas window: the command bar wraps instead of overflowing.",
            .Content = Function() New CustomPage With {
                .Create = Function(session) ListPages.BuildBody(session)
            }
        }
        Return New WindowSpec(CanvasWindowId,
                               Function() "Gallery canvas",
                               Function() NavTree.[Single](body)) With {
            .Kind = WindowKind.Canvas,
            .ContextKey = ContextKey & "-Canvas",
            .PlacementKey = "gallery-canvas",
            .Searchable = False
        }
    End Function

    Private Shared Function Tree() As NavTree
        Dim jump As New JumpNode("jump-canvas", "Canvas window", "nav.open-external",
                                 Sub(session) session.OpenWindow(CanvasWindowId)) With {
            .TargetWindow = CanvasWindowId
        }

        Return New NavTree With {
            .Sections = New NavSection() {
                New NavSection("s1", "Window and navigation") With {
                    .Entries = New NavEntry() {
                        NavigationPages.Welcome(Host),
                        NavigationPages.WindowShell(),
                        NavigationPages.MenuTree(),
                        NavigationPages.MenuGroups(),
                        NavigationPages.JumpRow(),
                        jump,
                        NavigationPages.DataTree(),
                        NavigationPages.PageHeader(),
                        NavigationPages.SearchBoxes(),
                        NavigationPages.StatusLine(),
                        NavigationPages.SparseFlow()
                    }
                },
                New NavSection("s2", "Groups and rows") With {
                    .Entries = New NavEntry() {
                        RowPages.CollapsibleGroup(),
                        RowPages.SettingRow(),
                        RowPages.ApplyModes(),
                        RowPages.ResetThisPage(),
                        RowPages.SettingsTransfer()
                    }
                },
                New NavSection("s3", "Editors") With {
                    .Entries = New NavEntry() {
                        EditorPages.CheckBoxes(),
                        EditorPages.ChoiceEditor(),
                        EditorPages.TextEditor(),
                        EditorPages.NumberEditor(),
                        EditorPages.ShortcutEditor(),
                        EditorPages.SecretEditor(),
                        EditorPages.EditorStates()
                    }
                },
                New NavSection("s4", "Buttons and commands") With {
                    .Entries = New NavEntry() {
                        CommandPages.Buttons(),
                        CommandPages.GlyphOnlyControls(),
                        CommandPages.CommandBarPage(),
                        CommandPages.Menus(),
                        CommandPages.LinksAndRules()
                    }
                },
                New NavSection("s5", "Lists and details") With {
                    .Entries = New NavEntry() {
                        ListPages.ListWithColumns(),
                        ListPages.Selection(),
                        ListPages.DetailsPane(),
                        ListPages.Placeholders(),
                        ListPages.BodyControls(),
                        ListPages.Tabs()
                    }
                },
                New NavSection("s6", "Feedback and status") With {
                    .Entries = New NavEntry() {
                        FeedbackPages.Bars(),
                        FeedbackPages.PartStates(),
                        FeedbackPages.Progress(),
                        FeedbackPages.Tooltips(),
                        FeedbackPages.ScrollBars(),
                        FeedbackPages.FloatingNotice()
                    }
                },
                New NavSection("s7", "Dialogs") With {
                    .Entries = New NavEntry() {
                        DialogPages.DialogFrame(),
                        DialogPages.NineFrames(),
                        DialogPages.DialogMessage(),
                        DialogPages.OpeningAWindow()
                    }
                },
                New NavSection("s8", "Icons") With {
                    .Entries = New NavEntry() {
                        IconPages.GlyphSet(Host),
                        IconPages.GlyphsInTheTree(),
                        IconPages.HeaderGlyph(),
                        IconPages.StatusGlyphs(Host),
                        IconPages.GlyphDirection()
                    }
                },
                New NavSection("s9", "Cross-cutting") With {
                    .Entries = New NavEntry() {
                        CrossPages.ColourRoles(Host),
                        CrossPages.SizesAndType(Host),
                        CrossPages.Scale(Host),
                        CrossPages.RightToLeft(Host),
                        CrossPages.Keyboard(),
                        CrossPages.ScreenReaderNames(),
                        CrossPages.StringsAndLanguages(),
                        CrossPages.WindowPlacement(),
                        CrossPages.HelpRoute()
                    }
                }
            }
        }
    End Function

    ''' <summary>The one gallery host of the process, set by Program.Main before the tree is built.</summary>
    Private Shared Property Host As GalleryHost

    Friend Shared Sub UseHost(host As GalleryHost)
        Host = host
    End Sub

End Class
