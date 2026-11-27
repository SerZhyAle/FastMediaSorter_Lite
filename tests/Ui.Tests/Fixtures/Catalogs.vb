Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Fms.UiKit.Host
Imports Fms.UiKit.Model
Imports Ui.Tests.Fixtures

Friend NotInheritable Class Catalogs

    Friend Const Viewer As String = "viewer"
    Friend Const Manager As String = "manager"
    Friend Const Fixture As String = FixtureCatalog.ProgramId

    Private Sub New()
    End Sub

    Friend Shared Function Build(program As String, state As String) As KitCatalog
        Select Case program
            Case Viewer
                Return Global.fmsl.ViewerUiCatalog.Catalog(ViewerFixture.Context(state))
            Case Manager
                Return Global.FastMediaSorterCompanion.ManagerUiCatalog.Catalog(ManagerFixture.Context(state))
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
            Case "settings", "files", "editor", "ask", "hotkeys", "spike-text"
                Return Viewer
            Case "share-main", "scheduled-manager", "exchange-server"
                Return Manager
            Case FixtureCatalog.WindowId
                Return Fixture
            Case Else
                Throw New ArgumentException("Unknown window id: " & If(windowId, "(null)"), NameOf(windowId))
        End Select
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
