Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Linq
Imports System.Security
Imports System.Threading
Imports System.Threading.Tasks
Imports FastMediaSorterCompanion
Imports Sza.UiKit.Model
Imports Xunit

''' <summary>Model checks for <see cref="SignInDialog"/> shared invitation word mode (FMSWIN-0752).</summary>
<Collection("UiSerial")>
<Trait("Kind", "UiModel")>
Public Class SignInDialogTests

    Private Shared Function MakeSecret(text As String) As SecureString
        Dim s As New SecureString()
        For Each ch As Char In text
            s.AppendChar(ch)
        Next
        Return s
    End Function

    <Fact>
    Public Async Function Shared_invitation_word_mode_toggles_fields_validates_and_stops_at_trust_first() As Task
        Using SceneLanguage.Apply("ru")
            Dim probeCalls As Integer = 0
            Dim flow As New AccountSignInFlow(
                Nothing, Nothing,
                Function(server, ct)
                    probeCalls += 1
                    Return Task.FromResult(New ExchangeCertificateInfo("SHA256:" & New String("A"c, 43), False))
                End Function)
            Dim dlg As EditorDialog = SignInDialog.Create(flow, "exchange.example.org:443", "carol", False, Nothing, "PC")
            Dim whoGroup = dlg.Groups.Single(Function(g) g.Id = "si-who")
            Dim modeRow = DirectCast(whoGroup.Rows.Single(Function(r) r.Id = "si-mode"), ChoiceSetting)
            Dim passwordRow = DirectCast(whoGroup.Rows.Single(Function(r) r.Id = "si-password"), SecretSetting)
            Dim codeRow = DirectCast(whoGroup.Rows.Single(Function(r) r.Id = "si-pairing-code"), SecretSetting)
            Dim wordRow = DirectCast(whoGroup.Rows.Single(Function(r) r.Id = "si-invitation-word"), SecretSetting)
            Dim newPwdRow = DirectCast(whoGroup.Rows.Single(Function(r) r.Id = "si-new-password"), SecretSetting)
            Dim repeatRow = DirectCast(whoGroup.Rows.Single(Function(r) r.Id = "si-new-password-repeat"), SecretSetting)
            Dim noteRow = DirectCast(whoGroup.Rows.Single(Function(r) r.Id = "si-register-note"), InfoSetting)

            Dim choices = modeRow.Choices.Invoke()
            Assert.Equal(3, choices.Length)
            Assert.Contains(choices, Function(c) c.Id = SignInDialog.ModeInvitationWord)
            Assert.False(wordRow.VisibleWhen.Invoke())
            Assert.Equal(FastMediaSorterCompanion.Localization.T("Войти"), dlg.SaveCaptionFor.Invoke(dlg.Draft))

            dlg.Draft.SetValue("si-mode", SignInDialog.ModeInvitationWord)
            Assert.True(wordRow.VisibleWhen.Invoke())
            Assert.True(newPwdRow.VisibleWhen.Invoke())
            Assert.True(repeatRow.VisibleWhen.Invoke())
            Assert.True(noteRow.VisibleWhen.Invoke())
            Assert.False(passwordRow.VisibleWhen.Invoke())
            Assert.False(codeRow.VisibleWhen.Invoke())
            Assert.Equal(FastMediaSorterCompanion.Localization.T("По слову-приглашению будет создана новая учётная запись с этим логином и паролем."),
                         noteRow.Value.Invoke())
            Assert.Equal(FastMediaSorterCompanion.Localization.T("Создать учётную запись"), dlg.SaveCaptionFor.Invoke(dlg.Draft))

            dlg.Draft.SetSecret("si-new-password", MakeSecret("Brand-New-Secret-7"))
            dlg.Draft.SetSecret("si-new-password-repeat", MakeSecret("Brand-New-Secret-7"))
            Dim missingWord = dlg.Validate.Invoke(dlg.Draft)
            Assert.False(missingWord.IsApplied)
            Assert.Equal("si-invitation-word", missingWord.Issues(0).RowId)

            dlg.Draft.SetSecret("si-invitation-word", MakeSecret("Club-Shared-Word-42"))
            Dim trustStop = Await dlg.Save.Invoke(dlg.Draft, CancellationToken.None)
            Assert.False(trustStop.IsApplied)
            Assert.Equal("si-trust", trustStop.Issues(0).RowId)
            Assert.Equal(1, probeCalls)

            Dim built = ExchangeConnectionString.Build("exchange.example.org:443", "", "Club", "carol", "AAAAAAAAAAAAAAAAAAAAAA")
            Assert.True(built.Succeeded)
            Dim refusal As ExchangeConnectionStringResult = Nothing
            dlg.Draft.SetValue("si-string", ExchangeConnectionString.Format(built.Value, refusal))
            Assert.False(modeRow.VisibleWhen.Invoke())
            Assert.False(wordRow.VisibleWhen.Invoke())
            Assert.True(newPwdRow.VisibleWhen.Invoke())
        End Using
    End Function

End Class
