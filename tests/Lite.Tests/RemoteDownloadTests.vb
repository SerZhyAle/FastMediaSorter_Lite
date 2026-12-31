#If Not NETFRAMEWORK Then
Option Strict On

Imports System.IO
Imports Xunit

''' <summary>FMSWIN-1454 / FMSWIN-1509: when and how a large download of another computer's file is asked about.</summary>
<Collection("LocalizationState")>
Public Class RemoteDownloadTests

    Private Const Mb As Long = 1024L * 1024L
    Private Const Gb As Long = 1024L * Mb

    <Theory>
    <InlineData(True, False, 499L, True, False)>
    <InlineData(True, False, 500L, True, True)>
    <InlineData(True, True, 500L, True, False)>
    <InlineData(False, False, 500L, True, False)>
    <InlineData(True, False, 500L, False, False)>
    Public Sub The_rule(needsMaterialisation As Boolean, isCached As Boolean, megabytes As Long,
                        confirmLargeDownload As Boolean, expected As Boolean)
        Assert.Equal(expected, RemoteDownloadRules.ShouldAsk(needsMaterialisation, isCached, megabytes * Mb,
                                                             confirmLargeDownload:=confirmLargeDownload))
    End Sub

    <Fact>
    Public Sub Computer_name_prefers_exchange_device_name_over_folder_name_and_skips_stand_ins()
        Dim exchange As New ResourceDescriptor With {
            .DisplayName = "walk-media",
            .ExchangeDeviceName = "SZAMEDIA",
            .Host = "192.168.1.50"
        }
        Assert.Equal("SZAMEDIA", RemoteDownloadRules.ComputerNameOf(exchange))

        Dim sftp As New ResourceDescriptor With {
            .DisplayName = "Photos",
            .Host = "nas.local"
        }
        Assert.Equal("nas.local", RemoteDownloadRules.ComputerNameOf(sftp))

        Dim standIn As New ResourceDescriptor With {
            .DisplayName = "walk-media",
            .ExchangeResourceId = "res-123"
        }
        standIn.Host = ResourceAddressNames.StandInHost(standIn)
        Assert.Equal("walk-media", RemoteDownloadRules.ComputerNameOf(standIn))

        Assert.Equal("", RemoteDownloadRules.ComputerNameOf(Nothing))
    End Sub

    <Fact>
    Public Sub Question_text_names_computer_size_free_space_and_temporary_copy()
        Dim resource As New ResourceDescriptor With {
            .DisplayName = "walk-media",
            .ExchangeDeviceName = "SZAMEDIA"
        }
        Dim fileSize As Long = CLng(717.8 * Mb)
        Dim freeSpace As Long = CLng(12.5 * Gb)
        Dim saved As String = Localization.CurrentCode
        Try
            Localization.CurrentCode = "ru"
            Dim ruText As String = RemoteDownloadRules.QuestionText("walk-video-1080p.mp4", fileSize, resource, freeSpace)
            Assert.Contains("walk-video-1080p.mp4", ruText)
            Assert.Contains("717.8 МиБ", ruText)
            Assert.Contains("SZAMEDIA", ruText)
            Assert.DoesNotContain("walk-media", ruText)
            Assert.Contains("12.5 ГиБ", ruText)
            Assert.Contains("временная", ruText)

            Dim ruNoSpace As String = RemoteDownloadRules.QuestionText("walk-video-1080p.mp4", fileSize, resource, Nothing)
            Assert.DoesNotContain("На диске свободно", ruNoSpace)
            Assert.Contains("Копия временная", ruNoSpace)

            Localization.CurrentCode = "en"
            Dim enText As String = RemoteDownloadRules.QuestionText("walk-video-1080p.mp4", fileSize, resource, 640L * Mb)
            Assert.Contains("walk-video-1080p.mp4", enText)
            Assert.Contains("717.8 MiB", enText)
            Assert.Contains("SZAMEDIA", enText)
            Assert.DoesNotContain("walk-media", enText)
            Assert.Contains("640.0 MiB", enText)
            Assert.Contains("temporary", enText)

            Localization.CurrentCode = "ar"
            Dim arText As String = RemoteDownloadRules.QuestionText("walk-video-1080p.mp4", fileSize, resource, freeSpace)
            Assert.Contains(Localization.LtrValue("walk-video-1080p.mp4"), arText)
            Assert.Contains(Localization.LtrValue("SZAMEDIA"), arText)
        Finally
            Localization.CurrentCode = saved
        End Try
    End Sub

    <Fact>
    Public Sub Prefetch_skips_a_large_neighbour_and_the_answer_is_remembered()
        Dim workDir As String = Path.Combine(Path.GetTempPath(), "fms-download-tests-" & Guid.NewGuid().ToString("N"))
        Try
            Dim provider As New ResourceTestProvider(Path.Combine(workDir, "remote"), Nothing)
            provider.PutFile("/MOV/a.jpg", New Byte(99) {})
            provider.PutFile("/MOV/b.jpg", New Byte(299) {})
            Using session As New ResourceSession(
                New ResourceDescriptor With {.Kind = ResourceKind.Sftp, .RootPath = "/MOV"}, provider,
                RemoteCacheStore.CreateSessionUnder(Path.Combine(workDir, "cache")), 1024L * Mb)
                session.AskFromBytes = 200
                session.LoadListing("/MOV", session.Cancellation)
                Dim small As String = session.Entries(0).LocalPath
                Dim large As String = session.Entries(1).LocalPath

                Assert.Equal(EnsureLocalOutcome.Ready, session.TryEnsureLocal(small, prefetch:=True))
                Assert.Equal(EnsureLocalOutcome.NeedsConsent, session.TryEnsureLocal(large, prefetch:=True))
                Assert.False(File.Exists(large))

                Dim declined As Boolean
                Assert.True(session.DownloadNeedsConsent(large, declined))
                Assert.False(declined)
                session.AnswerDownload(large, False)
                Assert.True(session.DownloadNeedsConsent(large, declined))
                Assert.True(declined)
                session.AnswerDownload(large, True)
                Assert.False(session.DownloadNeedsConsent(large, declined))
                Assert.Equal(EnsureLocalOutcome.Ready, session.TryEnsureLocal(large))
            End Using
        Finally
            If Directory.Exists(workDir) Then Directory.Delete(workDir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Remembered_confirmation_off_skips_unanswered_prompts_but_keeps_declined_and_prefetch_guard()
        Dim workDir As String = Path.Combine(Path.GetTempPath(), "fms-download-tests-" & Guid.NewGuid().ToString("N"))
        Try
            Dim provider As New ResourceTestProvider(Path.Combine(workDir, "remote"), Nothing)
            provider.PutFile("/MOV/a.mp4", New Byte(299) {})
            provider.PutFile("/MOV/b.mp4", New Byte(299) {})
            Using session As New ResourceSession(
                New ResourceDescriptor With {.Kind = ResourceKind.Sftp, .RootPath = "/MOV"}, provider,
                RemoteCacheStore.CreateSessionUnder(Path.Combine(workDir, "cache")), 1024L * Mb)
                session.AskFromBytes = 200
                session.LoadListing("/MOV", session.Cancellation)
                Dim fileA As String = session.Entries(0).LocalPath
                Dim fileB As String = session.Entries(1).LocalPath

                session.AnswerDownload(fileA, False)
                session.ConfirmLargeDownload = False

                Dim declined As Boolean
                Assert.True(session.DownloadNeedsConsent(fileA, declined))
                Assert.True(declined)
                Assert.False(session.DownloadNeedsConsent(fileB, declined))
                Assert.False(declined)
                Assert.Equal(EnsureLocalOutcome.NeedsConsent, session.TryEnsureLocal(fileB, prefetch:=True))
            End Using
        Finally
            If Directory.Exists(workDir) Then Directory.Delete(workDir, True)
        End Try
    End Sub

    <Fact>
    Public Sub Confirm_large_remote_download_defaults_true_and_is_in_reset_scope()
        Assert.True(New ModernViewerPreferences().ConfirmLargeRemoteDownload)
        Assert.True(ProfileResetScope.IsResetName("ConfirmLargeRemoteDownload"))
    End Sub

End Class
#End If
