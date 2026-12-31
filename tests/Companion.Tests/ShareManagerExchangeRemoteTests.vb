Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports FastMediaSorterCompanion
Imports FastMediaSorterCompanion.AppCommands
Imports Sza.UiKit.Model
Imports Xunit
Imports Sza.AppCommandsKit

''' <summary>
''' FMSWIN-0726 (REMOTE-CONTROL 0.15): unit tests for Share Manager remote observation/management helpers,
''' plain-language first-sign-in dialog copy (rule 8), and controller localization of all remote verbs (rule 25).
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class ShareManagerExchangeRemoteTests

    <Fact>
    Public Sub ResolveSharedFolder_matches_canonical_path_unique_leaf_and_refuses_ambiguous_leaf()
        Dim roots As ShareFolder() = {
            New ShareFolder With {.hostPath = "D:\Media\Photos\", .owner = "fms"},
            New ShareFolder With {.hostPath = "E:\Archive\Vacation", .owner = "fms"},
            New ShareFolder With {.hostPath = "F:\Work\Vacation", .owner = "fms"},
            New ShareFolder With {.hostPath = "D:\PhoneCam", .owner = "phone"}
        }

        Dim matched As String = Nothing
        Dim ambiguous As Boolean = False

        Assert.True(ShareManagerObserve.ResolveSharedFolder(roots, "d:\media\photos", matched, ambiguous))
        Assert.False(ambiguous)
        Assert.Equal("D:\Media\Photos\", matched)

        Assert.True(ShareManagerObserve.ResolveSharedFolder(roots, "Photos", matched, ambiguous))
        Assert.False(ambiguous)
        Assert.Equal("D:\Media\Photos\", matched)

        Assert.False(ShareManagerObserve.ResolveSharedFolder(roots, "Vacation", matched, ambiguous))
        Assert.True(ambiguous)

        Assert.False(ShareManagerObserve.ResolveSharedFolder(roots, "PhoneCam", matched, ambiguous))
        Assert.False(ambiguous)
    End Sub

    <Fact>
    Public Sub BroadcastListData_unifies_http_and_live_without_tokens_or_host_paths()
        Dim http As New WorkerBroadcast With {
            .Id = "bc-http-1",
            .Token = "secret-tok",
            .Kind = "folder",
            .MediaKind = "image",
            .HostPath = "D:\Secret\Folder",
            .Title = "Summer",
            .ItemCount = 12,
            .ExpiresAt = "2026-12-31T23:59:59Z",
            .Expired = False
        }
        Dim live As New LiveProducerState With {
            .BroadcastId = "bc-live-1",
            .Running = True,
            .SourceName = "Studio Mic",
            .Listeners = 2,
            .UploadBytesPerSecond = 131072L
        }

        Dim data As AppJsonValue = ShareManagerObserve.BroadcastListData({http}, live)
        Dim json As String = AppCommandsProtocol.ToJsonLine(data)
        Assert.Contains("bc-http-1", json)
        Assert.Contains("bc-live-1", json)
        Assert.Contains("Studio Mic", json)
        Assert.Contains("""listeners"":2", json)
        Assert.Contains("""uploadBytesPerSecond"":131072", json)
        Assert.DoesNotContain("secret-tok", json, StringComparison.OrdinalIgnoreCase)
        Assert.DoesNotContain("D:\Secret", json, StringComparison.OrdinalIgnoreCase)
        Assert.DoesNotContain("token", json, StringComparison.OrdinalIgnoreCase)
        Assert.DoesNotContain("hostPath", json, StringComparison.OrdinalIgnoreCase)
    End Sub

    <Fact>
    Public Sub FirstSignInQuestion_has_no_preselected_default_and_uses_plain_english_without_technical_terms()
        Dim prevLang As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "en"
            Dim q As QuestionDialog = ExternalControlDialogs.FirstSignInQuestion()
            Assert.Equal(2, q.Answers.Length)
            Assert.False(q.Answers(0).IsDefault)
            Assert.False(q.Answers(1).IsDefault)
            Assert.Equal("not-now", q.Answers(0).Id)
            Assert.Equal("yes", q.Answers(1).Id)

            Dim lowerBody As String = (q.Title & " " & q.Message).ToLowerInvariant()
            For Each forbidden As String In {"remote", "command", "grant", "class"}
                Assert.DoesNotContain(forbidden, lowerBody)
            Next
        Finally
            Localization.CurrentCode = prevLang
        End Try
    End Sub

    <Fact>
    Public Sub RemoteConsentPrompt_VerbWords_returns_localized_text_for_every_remote_verb()
        Dim prevLang As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "en"
            Dim manifest As AppCommandManifest = ShareManagerCommandTable.Build()
            For Each spec As AppManifestCommand In manifest.Commands
                If spec.Remote Is Nothing Then Continue For
                Dim label As String = RemoteConsentPrompt.VerbWords(spec.Name)
                Assert.False(String.IsNullOrWhiteSpace(label), spec.Name)
                Assert.NotEqual(spec.Name, label)
            Next
            For Each viewerVerb As String In {"open", "file current", "file next", "file previous", "file first", "file last", "file goto", "slideshow start", "slideshow stop", "resource list"}
                Dim label As String = RemoteConsentPrompt.VerbWords(viewerVerb)
                Assert.False(String.IsNullOrWhiteSpace(label), viewerVerb)
                Assert.NotEqual(viewerVerb, label)
            Next
        Finally
            Localization.CurrentCode = prevLang
        End Try
    End Sub

End Class
