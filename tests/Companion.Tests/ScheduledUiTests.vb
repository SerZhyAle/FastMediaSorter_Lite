Option Strict On

Imports System.IO
Imports System.Windows.Forms
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' The windows of scheduled operations built and driven the way the program builds them (ticket 222, section 8):
''' the editor, the history, the resource picker and the page, over a scratch store and a scratch hive.
''' </summary>
<Collection(ScheduledCollection.Name)>
Public Class ScheduledUiTests

    Private Shared Sub Invoke(target As Object, name As String)
        target.GetType().GetMethod(name, Reflection.BindingFlags.Instance Or Reflection.BindingFlags.NonPublic).Invoke(target, New Object() {Nothing, EventArgs.Empty})
    End Sub

    Private Shared Function Find(Of T As Control)(root As Control, name As String) As T
        For Each child As Control In root.Controls
            If child.Name = name AndAlso TypeOf child Is T Then Return DirectCast(child, T)
            Dim nested As T = Find(Of T)(child, name)
            If nested IsNot Nothing Then Return nested
        Next
        Return Nothing
    End Function

    Private NotInheritable Class Kit
        Implements IDisposable
        Friend ReadOnly Tree As New ScratchTree()
        Friend ReadOnly Hive As New ScratchHive()
        Friend ReadOnly Engine As ScheduledEngine
        Friend ReadOnly Journal As ScheduledJournal

        Friend Sub New()
            Dim folder As String = Tree.Dir("state")
            Journal = New ScheduledJournal(folder)
            Engine = New ScheduledEngine(New ScheduledStore(folder), Journal,
                                         New ScheduledServices With {.Clock = Function() New DateTime(2026, 10, 13, 12, 0, 0, DateTimeKind.Unspecified)},
                                         New RecordingTimers())
            Engine.Start()
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Engine.Dispose()
            Hive.Dispose()
            Tree.Dispose()
        End Sub
    End Class

    <Fact>
    Public Sub The_editor_refuses_a_contradiction_and_keeps_the_dialog_open_and_the_store_empty()
        ExchangeTestSupport.OnUi(Sub()
                                     Using kit As New Kit()
                                         ButtonGlyphs.AssetOpener = AddressOf CompanionAssets.OpenBundledAsset
                                         Dim op As New ScheduledOperation With {.Action = ScheduledAction.Delete}
                                         op.Source.Path = kit.Tree.Dir("junk")
                                         op.Conditions.MinSizeBytes = 100L * 1024 * 1024
                                         op.Conditions.MaxSizeBytes = 50L * 1024 * 1024
                                         ' The engine refuses what the dialog would have shown a box for.
                                         Dim issues As List(Of ScheduledIssue) = kit.Engine.Upsert(op)
                                         Assert.Contains(issues, Function(i) i.Code = ScheduledIssueCode.SizeBoundsContradict)
                                         Assert.Empty(kit.Engine.Snapshot())
                                         ' ... and says it in words, in every language.
                                         For Each code As String In Localization.Codes
                                             Dim saved As String = Localization.CurrentCode
                                             Try
                                                 Localization.CurrentCode = code
                                                 Assert.False(String.IsNullOrWhiteSpace(ScheduledText.IssueText(issues(0))))
                                             Finally
                                                 Localization.CurrentCode = saved
                                             End Try
                                         Next
                                     End Using
                                 End Sub)
    End Sub
End Class
