Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Security
Imports System.Threading.Tasks
Imports Sza.UiKit.Model

Friend Enum DiskOptionsMode
    Add
    Open
    Key
End Enum

''' <summary>D5 `disk-options`: add a .fdd disk, open a closed disk, or enter the autostart key for an encrypted disk
''' (structure/sm-folders.md 5.2, DS-2b). The password leaves only through <see cref="DraftValues.TakeSecret"/>.</summary>
Friend NotInheritable Class DiskOptionsDialog

    Private Const NoDriveLetterToken As String = "none"

    Private ReadOnly _ctx As ManagerPageContext
    Private ReadOnly _mode As DiskOptionsMode
    Private ReadOnly _disk As SharedDisk
    Private ReadOnly _draft As New DraftValues()
    Private _openFailedText As String = ""

    Private Sub New(ctx As ManagerPageContext, mode As DiskOptionsMode, disk As SharedDisk)
        _ctx = ctx
        _mode = mode
        _disk = disk
    End Sub

    Friend Shared Async Function OpenAsync(session As IPageSession, ctx As ManagerPageContext,
                                           mode As DiskOptionsMode, disk As SharedDisk) As Task
        If session Is Nothing Then Return
        If mode <> DiskOptionsMode.Add AndAlso disk Is Nothing Then Return
        Dim editor As New DiskOptionsDialog(ctx, mode, disk)
        Dim outcome As DialogOutcome = Await session.ShowAsync(editor.Build())
        If outcome Is Nothing OrElse Not outcome.IsAffirmative Then Return
        If editor._openFailedText.Length > 0 Then
            Await session.ShowAsync(OpenFailedNotice(editor._openFailedText))
        End If
        Await session.RefreshAsync()
    End Function

    Friend Shared Function Create(ctx As ManagerPageContext, mode As DiskOptionsMode, disk As SharedDisk) As EditorDialog
        Return New DiskOptionsDialog(ctx, mode, disk).Build()
    End Function

    ''' <summary>D1 5.6 row 10: disk registered, but opening it failed. Friend: FolderDialogScenes builds it (M23).</summary>
    Friend Shared Function OpenFailedNotice(failureText As String) As QuestionDialog
        Return New QuestionDialog("disk-open-failed",
                                  Localization.T("Диск не открылся"),
                                  Localization.TF("Диск добавлен в раздачу, но не открылся: {0}", If(failureText, ""))) With {
            .Severity = Tone.Warning,
            .Answers = New DialogAnswer() {
                New DialogAnswer("ok", Localization.T("ОК"), AnswerRole.Affirmative) With {.IsDefault = True}}}
    End Function

    Private Function Build() As EditorDialog
        Dim title As String
        Dim saveCaption As String
        Dim focusId As String
        Select Case _mode
            Case DiskOptionsMode.Add
                title = Localization.T("Подключить .fdd")
                saveCaption = Localization.T("Подключить")
                focusId = "disk.file"
            Case DiskOptionsMode.Open
                title = Localization.T("Открыть диск")
                saveCaption = Localization.T("Открыть")
                focusId = If(_disk IsNot Nothing AndAlso _disk.Encrypted, "disk.password", "disk.letter")
            Case Else
                title = Localization.T("Автозапуск диска")
                saveCaption = Localization.T("Включить автозапуск")
                focusId = "disk.password"
        End Select

        Return New EditorDialog("disk-options", title, New SettingGroup() {BodyGroup()},
                                Function(values, cancel) SaveAsync(values)) With {
            .SaveCaption = saveCaption,
            .Width = DialogWidth.Medium,
            .HelpSurface = "disk-options",
            .InitialFocus = focusId,
            .Draft = _draft}
    End Function

    Private Function BodyGroup() As SettingGroup
        Dim rows As New List(Of SettingBase)()
        Dim adding As Boolean = (_mode = DiskOptionsMode.Add)
        Dim showPassword As Boolean = adding OrElse (_disk IsNot Nothing AndAlso _disk.Encrypted)
        Dim showLetter As Boolean = (adding OrElse _mode = DiskOptionsMode.Open)

        If adding Then
            rows.Add(New PathSetting("disk.file", Localization.T("Файл .fdd")) With {
                .PathKind = PathKind.File,
                .Filter = "FileDO (*.fdd)|*.fdd",
                .MustExist = True,
                .Description = Localization.T("Файл виртуального диска FileDO."),
                .Read = Function() "",
                .Write = Sub(v)
                         End Sub})
            rows.Add(New TextSetting("disk.name", Localization.T("Название")) With {
                .Description = Localization.T("Как диск называется в приложении на телефоне. Пусто = имя файла."),
                .Read = Function() "",
                .Write = Sub(v)
                         End Sub})
            rows.Add(New BoolSetting("disk.readonly", Localization.T("Только чтение")) With {
                .Description = Localization.T("Телефон сможет только смотреть файлы диска, не менять их."),
                .Read = Function() False,
                .Write = Sub(v)
                         End Sub})
            rows.Add(New BoolSetting("disk.opennow", Localization.T("Открыть после регистрации")) With {
                .Description = Localization.T("Диск сразу откроется, и телефон увидит его файлы. Без этого диск попадёт в список закрытым."),
                .Read = Function() True,
                .Write = Sub(v)
                         End Sub})
        End If

        If showPassword Then
            Dim passwordRow As New SecretSetting("disk.password", Localization.T("Пароль")) With {
                .Description = Localization.T("Нужен только для зашифрованного диска. Пароль не сохраняется; исключение - включённый автозапуск: тогда он хранится в защищённом хранилище Windows на этом ПК."),
                .HasValue = Function() False,
                .Write = Sub(v)
                         End Sub}
            If adding Then
                passwordRow.EnabledWhen = Function() Drafted("disk.opennow", True)
            End If
            rows.Add(passwordRow)
        End If

        If showLetter Then
            Dim letterRow As New ChoiceSetting("disk.letter", Localization.T("Буква в текущем сеансе Windows")) With {
                .Style = ChoiceStyle.DropDown,
                .Description = Localization.T("Буква нужна, чтобы открыть диск и в Проводнике этого ПК. Она действует только в текущем сеансе Windows."),
                .Choices = Function() LetterChoices(),
                .Read = Function() NoDriveLetterToken,
                .Write = Sub(v)
                         End Sub}
            If adding Then
                letterRow.EnabledWhen = Function() Drafted("disk.opennow", True)
            End If
            rows.Add(letterRow)
        End If

        rows.Add(New InfoSetting("disk.note", Localization.T("Если диск открыт в FileDO")) With {
            .Value = Function() Localization.T("Если диск уже открыт в FileDO, сохраните изменения и закройте его там перед подключением.")})

        Return New SettingGroup("options", "") With {
            .Collapsible = False,
            .Rows = rows.ToArray()}
    End Function

    Private Function LetterChoices() As ChoiceItem()
        Dim items As New List(Of ChoiceItem)() From {
            New ChoiceItem(NoDriveLetterToken, Localization.T("Без буквы - только шаринг"))}
        For Each drive As String In _ctx.FreeDriveLetters.Invoke()
            items.Add(New ChoiceItem(drive, drive))
        Next
        Return items.ToArray()
    End Function

    Private Async Function SaveAsync(values As DraftValues) As Task(Of DraftResult)
        Dim password As String = TakeSecretText(values, "disk.password")
        Try
            Select Case _mode
                Case DiskOptionsMode.Add
                    Dim filePath As String = Drafted("disk.file", "").Trim().Trim(""""c)
                    If filePath.Length = 0 Then Return DraftResult.Refused(Localization.T("Укажите файл .fdd."), "disk.file")
                    Dim rootName As String = Drafted("disk.name", "").Trim()
                    If rootName.Length = 0 Then rootName = Path.GetFileNameWithoutExtension(filePath)
                    Dim asReadOnly As Boolean = Drafted("disk.readonly", False)
                    Dim openNow As Boolean = Drafted("disk.opennow", True)
                    Dim letter As String = DraftedDriveLetter()
                    Dim registerError As String = ""
                    Dim openError As String = ""
                    Await _ctx.DiskCommands.RunAsync(Async Function()
                                                         Dim registered As SharedDisk = Await DiskCommands.RegisterStepAsync(filePath, rootName, asReadOnly)
                                                         If openNow Then
                                                             Try
                                                                 Await DiskCommands.OpenStepAsync(registered, password, letter, _ctx.ServerRuns)
                                                             Catch ex As Exception
                                                                 openError = DiskSharing.FailureText(ex)
                                                             End Try
                                                         End If
                                                     End Function)
                    If openError.Length > 0 Then
                        _openFailedText = openError
                        Return DraftResult.Applied
                    End If
                    registerError = _ctx.Disks.LastFailure
                    If registerError.Length > 0 Then Return DraftResult.Refused(registerError)
                    Return DraftResult.Applied

                Case DiskOptionsMode.Open
                    Dim letter As String = DraftedDriveLetter()
                    Await _ctx.DiskCommands.OpenAsync(_disk, password, letter, _ctx.ServerRuns)
                    If _ctx.Disks.LastFailure.Length > 0 Then Return DraftResult.Refused(_ctx.Disks.LastFailure)
                    Return DraftResult.Applied

                Case Else
                    Await _ctx.DiskCommands.AutostartOnAsync(_disk, password)
                    If _ctx.Disks.LastFailure.Length > 0 Then Return DraftResult.Refused(_ctx.Disks.LastFailure)
                    Return DraftResult.Applied
            End Select
        Finally
            password = ""
        End Try
    End Function

    Private Shared Function TakeSecretText(values As DraftValues, rowId As String) As String
        If values Is Nothing Then Return ""
        Using secret As SecureString = values.TakeSecret(rowId)
            If secret Is Nothing OrElse secret.Length = 0 Then Return ""
            Return New System.Net.NetworkCredential(String.Empty, secret).Password
        End Using
    End Function

    Private Function DraftedDriveLetter() As String
        Dim raw As String = Drafted("disk.letter", NoDriveLetterToken)
        Return If(String.Equals(raw, NoDriveLetterToken, StringComparison.Ordinal), "", raw)
    End Function

    Private Function Drafted(Of T)(rowId As String, initial As T) As T
        Return If(_draft.IsChanged(rowId), _draft.Get(Of T)(rowId), initial)
    End Function

End Class
