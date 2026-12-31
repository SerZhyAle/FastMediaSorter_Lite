Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Ui.Tests.Fixtures

Friend NotInheritable Class Catalogs

    Friend Const Viewer As String = "viewer"
    Friend Const Manager As String = "manager"
    Friend Const Fixture As String = FixtureCatalog.ProgramId

    ''' <summary>The pseudo-window of the question dialogs; both programs declare dialogs under it (KIT_API 7.2).</summary>
    Friend Const AskWindow As String = "ask"

    Private Sub New()
    End Sub

    Friend Shared Function Build(program As String, state As String, Optional setId As String = Nothing) As KitCatalog
        Select Case program
            Case Viewer
                Return Global.fmsl.ViewerUiCatalog.Catalog(ViewerFixture.Context(state))
            Case Manager
                Return Global.FastMediaSorterCompanion.ManagerUiCatalog.Catalog(ManagerFixture.Context(state, setId))
            Case Fixture
                Return FixtureCatalog.Catalog()
            Case Else
                Throw New ArgumentException("Unknown program id: " & If(program, "(null)"), NameOf(program))
        End Select
    End Function

    Friend Shared Function Host(program As String) As IKitHost
        Select Case program
            Case Viewer, Fixture
                Return FixtureHost.ForViewer()
            Case Manager
                Return FixtureHost.ForManager()
            Case Else
                Throw New ArgumentException("Unknown program id: " & If(program, "(null)"), NameOf(program))
        End Select
    End Function

    Friend Shared Function ProgramOf(windowId As String) As String
        Select Case windowId
            Case "settings", "files", "editor", "ask", "hotkeys", "photo-compare", "my-devices"
                Return Viewer
            Case "share-main", "scheduled-manager", "scheduled-history", "exchange-server", "offered-screen"
                Return Manager
            Case FixtureCatalog.WindowId
                Return Fixture
            Case Else
                Throw New ArgumentException("Unknown window id: " & If(windowId, "(null)"), NameOf(windowId))
        End Select
    End Function

    ''' <summary>Every program whose catalog is walked for a window id.</summary>
    Friend Shared Function ProgramsOf(windowId As String) As String()
        If String.Equals(windowId, AskWindow, StringComparison.Ordinal) OrElse
           String.Equals(windowId, "external-control", StringComparison.Ordinal) Then
            Return New String() {Viewer, Manager}
        End If
        Return New String() {ProgramOf(windowId)}
    End Function

    ''' <summary>The program whose catalog is asked for a dialog of a window. A window of one program answers that
    ''' program; «ask» answers the one catalog that declares the dialog and throws when none or both do.</summary>
    Friend Shared Function ProgramOfDialog(windowId As String, dialogId As String) As String
        Dim programs As String() = ProgramsOf(windowId)
        If programs.Length = 1 Then Return programs(0)
        Dim owners As String() = programs.Where(
            Function(program) Build(program, "default").Dialogs.Any(
                Function(d) d IsNot Nothing AndAlso
                            String.Equals(d.WindowId, windowId, StringComparison.Ordinal) AndAlso
                            String.Equals(d.Id, dialogId, StringComparison.Ordinal))).ToArray()
        If owners.Length <> 1 Then
            Throw New InvalidOperationException(
                $"Dialog '{dialogId}' of window '{windowId}' is declared by {owners.Length} programs, expected 1")
        End If
        Return owners(0)
    End Function

    Friend Shared Function Produces(program As String, state As String) As Boolean
        If String.IsNullOrEmpty(state) Then Return False
        Select Case program
            Case Viewer
                Return ViewerFixture.States.Contains(state, StringComparer.Ordinal)
            Case Manager
                Return ManagerFixture.States.Contains(state, StringComparer.Ordinal)
            Case Fixture
                Return String.Equals(state, "default", StringComparison.Ordinal)
            Case Else
                Return False
        End Select
    End Function

End Class
