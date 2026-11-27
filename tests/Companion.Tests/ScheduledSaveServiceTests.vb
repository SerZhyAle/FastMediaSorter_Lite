Option Strict On
Option Infer On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Security
Imports System.Threading
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' The save transaction, the preview service and the side of an issue (ticket FMSWIN-0403, slice 14-A3): a trivial password saves
''' nothing, a sealed backup without a password is refused before anything is stored, a credential store that cannot write
''' leaves the operation saved and says so, a resource issue knows its side, and the preview answers in the order of
''' structure/sm-scheduled.md 6.3. Everything runs on scratch folders under an isolated settings hive.
''' </summary>
<Collection(ScheduledCollection.Name)>
Public Class ScheduledSaveServiceTests

    Private NotInheritable Class Kit
        Implements IDisposable

        Friend ReadOnly Tree As New ScratchTree()
        Friend ReadOnly Hive As New ScratchHive()
        Friend ReadOnly Engine As ScheduledEngine

        Friend Sub New()
            Dim folder As String = Tree.Dir("state")
            Engine = New ScheduledEngine(New ScheduledStore(folder), New ScheduledJournal(folder),
                                         New ScheduledServices With {.Clock = Function() New DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Unspecified)},
                                         New RecordingTimers()) With {.CatchUpDelay = TimeSpan.Zero}
        End Sub

        Friend Function PathLocation(name As String) As ScheduledLocation
            Return New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = Tree.Dir(name)}
        End Function

        ''' <summary>A valid draft of one action over two scratch folders.</summary>
        Friend Function Draft(action As ScheduledAction, Optional sealedBackup As Boolean = False) As ScheduledOperationDraft
            Dim d As ScheduledOperationDraft = ScheduledOperationDraft.NewDefault("", New DateTime(2026, 11, 26, 12, 0, 0))
            d.Name = "save-service"
            d.Action = action
            d.Source = PathLocation("src")
            d.Destination = PathLocation("dst")
            d.Sealed = sealedBackup
            Return d
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            Engine.Dispose()
            Hive.Dispose()
            Tree.Dispose()
        End Sub
    End Class

    Private Shared Function Secret(text As String) As SecureString
        Dim s As New SecureString()
        For Each ch As Char In text
            s.AppendChar(ch)
        Next
        s.MakeReadOnly()
        Return s
    End Function

    ' --- the save transaction ---------------------------------------------------------------------------

    <Fact>
    Public Sub A_trivial_password_saves_nothing()
        Using kit As New Kit()
            Using password As SecureString = Secret("abc")
                Dim result As ScheduledSaveResult = ScheduledSaveService.Save(kit.Draft(ScheduledAction.Backup, True), Nothing, password, kit.Engine)
                Assert.True(result.TrivialPassword)
                Assert.Empty(result.Issues)
                Assert.Equal("", result.SavedId)
                Assert.False(result.PasswordStoreFailed)
            End Using
            Assert.Empty(kit.Engine.Snapshot())
        End Using
    End Sub

    <Fact>
    Public Sub A_repeated_character_password_is_trivial_too()
        Using kit As New Kit()
            Using password As SecureString = Secret("aaaaaaaaaaaa")
                Dim result As ScheduledSaveResult = ScheduledSaveService.Save(kit.Draft(ScheduledAction.Backup, True), Nothing, password, kit.Engine)
                Assert.True(result.TrivialPassword)
            End Using
            Assert.Empty(kit.Engine.Snapshot())
        End Using
    End Sub

    <Fact>
    Public Sub A_sealed_save_with_no_password_and_none_stored_is_refused_before_anything_is_saved()
        Using kit As New Kit()
            Dim result As ScheduledSaveResult = ScheduledSaveService.Save(kit.Draft(ScheduledAction.Backup, True), Nothing, Nothing, kit.Engine)
            Assert.Single(result.Issues)
            Assert.Equal(ScheduledIssueCode.BackupPasswordMissing, result.Issues(0).Code)
            Assert.False(result.TrivialPassword)
            Assert.Equal("", result.SavedId)
            Assert.Empty(kit.Engine.Snapshot())
        End Using
    End Sub

    <Fact>
    Public Sub A_credential_store_that_cannot_write_leaves_the_operation_saved_and_says_so()
        Using kit As New Kit()
            ' A store whose folder path is an existing FILE cannot create its subfolder, so Write answers False.
            Dim failing As New ScheduledBackupCredentialStore(kit.Tree.Write("not-a-folder.txt"))
            Using password As SecureString = Secret("correct horse 42")
                Dim result As ScheduledSaveResult = ScheduledSaveService.Save(kit.Draft(ScheduledAction.Backup, True), Nothing, password, kit.Engine, failing)
                Assert.Empty(result.Issues)
                Assert.False(result.TrivialPassword)
                Assert.True(result.PasswordStoreFailed)
                Assert.NotEqual("", result.SavedId)
                Assert.NotNull(kit.Engine.TryGet(result.SavedId))
            End Using
            Assert.Single(kit.Engine.Snapshot())
        End Using
    End Sub

    <Fact>
    Public Sub A_plain_operation_saves_without_touching_the_password_store()
        Using kit As New Kit()
            Using password As SecureString = Secret("ignored for a copy")
                Dim result As ScheduledSaveResult = ScheduledSaveService.Save(kit.Draft(ScheduledAction.Copy), Nothing, password, kit.Engine)
                Assert.Empty(result.Issues)
                Assert.False(result.TrivialPassword)
                Assert.False(result.PasswordStoreFailed)
                Assert.NotEqual("", result.SavedId)
                Assert.False(kit.Engine.StoreInstance.BackupCredentials.Has(result.SavedId))
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub A_definition_the_engine_refuses_comes_back_as_issues_with_nothing_saved()
        Using kit As New Kit()
            Dim draft As ScheduledOperationDraft = kit.Draft(ScheduledAction.Copy)
            draft.Source = New ScheduledLocation()
            Dim result As ScheduledSaveResult = ScheduledSaveService.Save(draft, Nothing, Nothing, kit.Engine)
            Assert.Contains(result.Issues, Function(i) i.Code = ScheduledIssueCode.SourceMissing)
            Assert.Equal("", result.SavedId)
            Assert.Empty(kit.Engine.Snapshot())
        End Using
    End Sub

    ' --- the side of an issue ---------------------------------------------------------------------------

    Private Shared Function MissingResource(id As String) As Func(Of String, ScheduledResourceFacts)
        Return Function(resourceId As String) New ScheduledResourceFacts With {.Exists = False}
    End Function

    Private Shared Function Resource(folder As String) As ScheduledLocation
        Return New ScheduledLocation With {.Kind = ScheduledLocationKind.Resource, .ResourceId = "r1", .ResourceName = "NAS", .Path = folder}
    End Function

    <Fact>
    Public Sub A_resource_issue_carries_the_side_it_is_about()
        Using tree As New ScratchTree()
            Dim local As New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = tree.Dir("local")}
            Dim intoResource As New ScheduledOperation With {.Id = "x", .Name = "n", .Action = ScheduledAction.Copy,
                .Source = local, .Destination = Resource("/data")}
            Dim fromResource As New ScheduledOperation With {.Id = "y", .Name = "n", .Action = ScheduledAction.Copy,
                .Source = Resource("/data"), .Destination = local.Clone()}
            Dim facts As Func(Of String, ScheduledResourceFacts) = MissingResource("r1")

            Dim destination As ScheduledIssue = ScheduledValidation.Validate(intoResource, Nothing, facts).Single(Function(i) i.Code = ScheduledIssueCode.ResourceMissing)
            Dim source As ScheduledIssue = ScheduledValidation.Validate(fromResource, Nothing, facts).Single(Function(i) i.Code = ScheduledIssueCode.ResourceMissing)

            Assert.Equal(ScheduledIssueSide.Destination, destination.Side)
            Assert.Equal(ScheduledIssueSide.Source, source.Side)
        End Using
    End Sub

    <Fact>
    Public Sub Every_resource_issue_code_is_given_its_side()
        Using tree As New ScratchTree()
            Dim local As New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = tree.Dir("local")}
            Dim cases As New List(Of Tuple(Of ScheduledIssueCode, ScheduledResourceFacts)) From {
                Tuple.Create(ScheduledIssueCode.ResourceUnsupported, New ScheduledResourceFacts With {.Exists = True, .IsUnsupported = True}),
                Tuple.Create(ScheduledIssueCode.ResourcePinLocked, New ScheduledResourceFacts With {.Exists = True, .IsPinLocked = True}),
                Tuple.Create(ScheduledIssueCode.ResourceFolderOutsideRoot, New ScheduledResourceFacts With {.Exists = True, .RootPath = "/MOV"}),
                Tuple.Create(ScheduledIssueCode.ResourceReadOnly, New ScheduledResourceFacts With {.Exists = True, .IsReadOnly = True})}
            For Each item As Tuple(Of ScheduledIssueCode, ScheduledResourceFacts) In cases
                Dim facts As ScheduledResourceFacts = item.Item2
                Dim code As ScheduledIssueCode = item.Item1
                Dim op As New ScheduledOperation With {.Id = "x", .Name = "n", .Action = ScheduledAction.Copy,
                    .Source = local, .Destination = Resource("/data")}
                Dim issue As ScheduledIssue = ScheduledValidation.Validate(op, Nothing, Function(id As String) facts).Single(Function(i) i.Code = code)
                Assert.Equal(ScheduledIssueSide.Destination, issue.Side)
            Next
        End Using
    End Sub

    <Fact>
    Public Sub An_issue_without_a_side_says_none()
        Assert.Equal(ScheduledIssueSide.None, New ScheduledIssue(ScheduledIssueCode.SourceMissing).Side)
    End Sub

    ' --- the preview ------------------------------------------------------------------------------------

    <Fact>
    Public Sub A_cancelled_token_answers_cancelled_and_nothing_else()
        Using kit As New Kit()
            Using cts As New CancellationTokenSource()
                cts.Cancel()
                Dim outcome As ScheduledPreviewOutcome = ScheduledPreviewService.RunAsync(kit.Draft(ScheduledAction.Copy), Nothing, kit.Engine, cts.Token).GetAwaiter().GetResult()
                Assert.Equal(ScheduledPreviewKind.Cancelled, outcome.Kind)
                Assert.Null(outcome.Preview)
                Assert.Empty(outcome.Issues)
            End Using
        End Using
    End Sub

    <Fact>
    Public Sub A_missing_source_folder_is_a_problem_outcome()
        Using kit As New Kit()
            Dim draft As ScheduledOperationDraft = kit.Draft(ScheduledAction.Copy)
            draft.Source = New ScheduledLocation With {.Kind = ScheduledLocationKind.Path, .Path = System.IO.Path.Combine(kit.Tree.Root, "never-made")}
            Dim outcome As ScheduledPreviewOutcome = ScheduledPreviewService.RunAsync(draft, Nothing, kit.Engine, CancellationToken.None).GetAwaiter().GetResult()
            Assert.Equal(ScheduledPreviewKind.Problem, outcome.Kind)
            Assert.NotNull(outcome.Preview)
            Assert.True(outcome.Preview.Problem.IsProblem)
            Assert.Empty(outcome.Issues)
        End Using
    End Sub

    <Fact>
    Public Sub A_refused_definition_is_an_issues_outcome_with_at_least_one_issue()
        Using kit As New Kit()
            Dim draft As ScheduledOperationDraft = kit.Draft(ScheduledAction.Copy)
            draft.Source = New ScheduledLocation()
            Dim outcome As ScheduledPreviewOutcome = ScheduledPreviewService.RunAsync(draft, Nothing, kit.Engine, CancellationToken.None).GetAwaiter().GetResult()
            Assert.Equal(ScheduledPreviewKind.Issues, outcome.Kind)
            Assert.Null(outcome.Preview)
            Assert.NotEmpty(outcome.Issues)
        End Using
    End Sub

    <Fact>
    Public Sub A_readable_source_is_a_files_outcome_and_changes_nothing()
        Using kit As New Kit()
            Dim draft As ScheduledOperationDraft = kit.Draft(ScheduledAction.Copy)
            kit.Tree.Write("src\one.txt", "x")
            Dim outcome As ScheduledPreviewOutcome = ScheduledPreviewService.RunAsync(draft, Nothing, kit.Engine, CancellationToken.None).GetAwaiter().GetResult()
            Assert.Equal(ScheduledPreviewKind.Files, outcome.Kind)
            Assert.Equal(1, outcome.Preview.WouldAct)
            Assert.Empty(outcome.Issues)
            Assert.False(kit.Tree.Exists("dst\one.txt"))
            Assert.Empty(kit.Engine.Snapshot())
        End Using
    End Sub

    <Fact>
    Public Sub The_outcome_order_is_issues_then_problem_then_drive_then_files()
        Dim both As New ScheduledPreview With {.Problem = New SideProblem(SideProblemKind.Unreachable, "D:\x"), .DriveSource = True}
        both.Issues.Add(New ScheduledIssue(ScheduledIssueCode.SourceMissing))
        Assert.Equal(ScheduledPreviewKind.Issues, ScheduledPreviewService.OutcomeOf(both).Kind)

        both.Issues.Clear()
        Assert.Equal(ScheduledPreviewKind.Problem, ScheduledPreviewService.OutcomeOf(both).Kind)

        Dim drive As New ScheduledPreview With {.DriveSource = True}
        Assert.Equal(ScheduledPreviewKind.DriveSource, ScheduledPreviewService.OutcomeOf(drive).Kind)

        Assert.Equal(ScheduledPreviewKind.Files, ScheduledPreviewService.OutcomeOf(New ScheduledPreview()).Kind)
    End Sub

End Class
