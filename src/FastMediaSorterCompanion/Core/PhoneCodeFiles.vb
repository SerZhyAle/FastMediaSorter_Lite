Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO

''' <summary>
''' The file and the mail of a phone code (ticket FMSWIN-0400, part 11-E1; the bodies of the old package wizard's
''' <c>OnSaveConfig</c>, <c>OnEmail</c> and <c>QrFileBaseName</c>, moved). The file is a key (FMSCFG rule 6): it is written only
''' through <see cref="ShareConfigBuilder.WriteConfigFile"/>, and a refusal is never reported as saved. Every method answers with
''' the sentence for the status line and shows nothing itself. The caller decides first that the code may be offered
''' (<see cref="PhoneCodeAccessCheck.CanOffer"/>).
''' </summary>
Friend NotInheritable Class PhoneCodeFiles

    Private Sub New()
    End Sub

    ''' <summary>Writes the code's file to <paramref name="path"/> and returns the sentence that says what became of it: «Файл
    ''' сохранён.», the two refusals the user can act on (a file system without ACLs, a folder others can write in) or «Не удалось
    ''' сохранить файл.».</summary>
    Friend Shared Function Save(code As PhoneCode, path As String) As String
        If code Is Nothing OrElse String.IsNullOrEmpty(code.Json) Then Return Localization.T("Не удалось сохранить файл.")
        Try
            ShareConfigBuilder.WriteConfigFile(path, code.Json)
            Return Localization.T("Файл сохранён.")
        Catch ex As ConfigWriteRefusedException
            ' Refused for a reason the user can act on - and never reported as saved.
            AppFileLogger.WriteLine("Package wizard: the .fmscfg was not written (" & ex.Outcome.ToString() & ")")
            Select Case ex.Outcome
                Case ConfigWriteOutcome.RefusedNoAcls
                    Return Localization.T("Эта файловая система не умеет ограничивать доступ к файлу, а в нём ключ доступа. Выберите диск с NTFS.")
                Case ConfigWriteOutcome.RefusedUnsafeTarget
                    Return Localization.T("В эту папку могут писать и удалять из неё другие пользователи, а в файле ключ доступа. Выберите папку, доступную только вам.")
                Case Else
                    Return Localization.T("Не удалось сохранить файл.")
            End Select
        Catch ex As Exception
            AppFileLogger.LogException("Package wizard: saving the .fmscfg failed", ex)
            Return Localization.T("Не удалось сохранить файл.")
        End Try
    End Function

    ''' <summary>A meaningful name part for the PNG the zoom window can save: the folder this
    ''' code is for, when it is for exactly one. With several folders there is no honest name,
    ''' so the plain timestamped form is used instead ("").</summary>
    Friend Shared Function SuggestedName(folders As IEnumerable(Of FolderRow)) As String
        Dim only1 As String = Nothing
        If folders Is Nothing Then Return ""
        For Each row As FolderRow In folders
            If row Is Nothing OrElse Not row.Served Then Continue For
            If only1 IsNot Nothing Then Return ""
            only1 = If(row.Params Is Nothing OrElse String.IsNullOrWhiteSpace(row.Params.Label), row.Name, row.Params.Label)
        Next
        Return If(only1, "")
    End Function

    ''' <summary>
    ''' Hands the code to the mail client. The attachment is a key (FMSCFG rule 6), so the body
    ''' says so, and the temporary copy lives only for the call: Simple MAPI has taken the
    ''' attachment by the time MAPISendMail returns, and a copy left in %TEMP% for good is a
    ''' plaintext credential nobody knows is there (ticket 034 phase 1). Each send gets its own
    ''' folder, so the recipient still sees the plain file name. Returns Nothing when the mail client took it, else the sentence
    ''' for the status line.
    ''' </summary>
    Friend Shared Function Mail(code As PhoneCode) As String
        If code Is Nothing OrElse String.IsNullOrEmpty(code.Json) Then Return Localization.T("Не удалось отправить письмо.")
        Dim root As String = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FastMediaSorterCompanion", "mail")
        Dim dir As String = Path.Combine(root, "mail-" & Guid.NewGuid().ToString("N"))
        Dim ownedDirectory As Boolean = False
        Try
            If Not ProtectedConfigWriter.CreatePrivateDirectory(root) Then Throw New ConfigWriteRefusedException(ConfigWriteOutcome.RefusedUnsafeTarget)
            ShareConfigBuilder.DeleteStaleConfigCopies(root)
            ' A folder only this user can touch: a shared TEMP is not a safe place for a key.
            If Not ProtectedConfigWriter.CreatePrivateDirectory(dir) Then Throw New ConfigWriteRefusedException(ConfigWriteOutcome.Failed)
            ownedDirectory = True
            Dim cfgFile As String = Path.Combine(dir, "FastMediaSorter.fmscfg")
            ShareConfigBuilder.WriteConfigFile(cfgFile, code.Json)
            Dim subject As String = Localization.TF("Доступ к папкам {0}", ProductNames.Compact)
            Dim body As String = Localization.T("Импортируйте вложенный файл .fmscfg в приложении для Android.") &
                Environment.NewLine & Environment.NewLine &
                Localization.T("Этот файл открывает доступ к папкам: не пересылайте его и удалите после импорта.")
            If Not MailSender.SendFile(cfgFile, subject, body) Then
                Return Localization.T("Не удалось открыть почтовый клиент.")
            End If
            Return Nothing
        Catch ex As Exception
            AppFileLogger.LogException("Package wizard: preparing the e-mail failed", ex)
            Return Localization.T("Не удалось отправить письмо.")
        Finally
            Try
                If ownedDirectory AndAlso Directory.Exists(dir) Then Directory.Delete(dir, recursive:=True)
            Catch
            End Try
        End Try
    End Function

End Class
