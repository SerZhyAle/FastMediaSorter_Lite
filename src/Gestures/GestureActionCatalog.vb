Option Strict On
Option Explicit On
Option Infer On
Option Compare Binary

Imports System.Collections.Generic

Namespace Gestures

    Public Enum GestureActionCategory
        Window
        View
        Navigation
        Playback
        Files
        Tools
        Other
    End Enum

    Public NotInheritable Class GestureActionSpec

        Public ReadOnly Property Id As String
        ''' <summary>The Russian source text, which is the localization key. Show <see cref="LocalizedTitle"/>.</summary>
        Public ReadOnly Property Title As String
        Public ReadOnly Property Category As GestureActionCategory
        Public ReadOnly Property SupportsImage As Boolean
        Public ReadOnly Property SupportsVideo As Boolean

        Public Sub New(id As String, title As String, category As GestureActionCategory, Optional supportsImage As Boolean = True, Optional supportsVideo As Boolean = True)
            Me.Id = id
            Me.Title = title
            Me.Category = category
            Me.SupportsImage = supportsImage
            Me.SupportsVideo = supportsVideo
        End Sub

        ''' <summary>The title in the interface language (a drop-down shows this, so ToString gives it).</summary>
        Public ReadOnly Property LocalizedTitle As String
            Get
                Return Localization.T(Title)
            End Get
        End Property

        Public Overrides Function ToString() As String
            Return LocalizedTitle
        End Function

    End Class

    Public Module GestureActionCatalog

        Private ReadOnly actionsList As New List(Of GestureActionSpec)()
        Private ReadOnly actionsById As New Dictionary(Of String, GestureActionSpec)(StringComparer.OrdinalIgnoreCase)

        Sub New()
            ' Window & View
            Register("ToggleFullScreen", "Развернуть во весь экран / Оконный режим", GestureActionCategory.Window, True, True)
            Register("ToggleMaximizeWindow", "Развернуть окно на рабочий стол", GestureActionCategory.Window, True, True)
            Register("ZoomFit", "Масштаб: Вписать в экран", GestureActionCategory.View, True, False)
            Register("ZoomOriginal", "Масштаб: 1:1 (Реальный размер)", GestureActionCategory.View, True, False)
            Register("RotateClockwise", "Повернуть по часовой стрелке (90°)", GestureActionCategory.View, True, False)
            Register("RotateCounterClockwise", "Повернуть против часовой стрелки", GestureActionCategory.View, True, False)
            Register("FlipHorizontal", "Отразить по горизонтали", GestureActionCategory.View, True, False)
            Register("ToggleSlideshow", "Запустить / остановить слайд-шоу", GestureActionCategory.View, True, False)

            ' Navigation
            Register("NextFile", "Следующий файл", GestureActionCategory.Navigation, True, True)
            Register("PreviousFile", "Предыдущий файл", GestureActionCategory.Navigation, True, True)
            Register("FirstFile", "Первый файл в папке", GestureActionCategory.Navigation, True, True)
            Register("LastFile", "Последний файл в папке", GestureActionCategory.Navigation, True, True)
            Register("JumpForward10", "Вперёд на 10 файлов", GestureActionCategory.Navigation, True, True)
            Register("JumpBackward10", "Назад на 10 файлов", GestureActionCategory.Navigation, True, True)
            Register("RandomFile", "Случайный файл", GestureActionCategory.Navigation, True, True)

            ' Playback
            Register("TogglePlayPause", "Воспроизведение / Пауза", GestureActionCategory.Playback, False, True)
            Register("SeekForward5s", "Перемотка вперёд на 5 сек", GestureActionCategory.Playback, False, True)
            Register("SeekBackward5s", "Перемотка назад на 5 сек", GestureActionCategory.Playback, False, True)
            Register("SeekForward30s", "Перемотка вперёд на 30 сек", GestureActionCategory.Playback, False, True)
            Register("SeekBackward30s", "Перемотка назад на 30 сек", GestureActionCategory.Playback, False, True)
            Register("VolumeUp", "Увеличить громкость (+5%)", GestureActionCategory.Playback, False, True)
            Register("VolumeDown", "Уменьшить громкость (-5%)", GestureActionCategory.Playback, False, True)
            Register("ToggleMute", "Отключить / включить звук", GestureActionCategory.Playback, False, True)

            ' File Operations
            Register("DeleteToRecycleBin", "Отправить файл в корзину", GestureActionCategory.Files, True, True)
            Register("RenameFile", "Переименовать файл", GestureActionCategory.Files, True, True)
            Register("OpenContainingFolder", "Показать папку в Проводнике", GestureActionCategory.Files, True, True)
            Register("OpenWithDefaultApp", "Открыть во внешней программе", GestureActionCategory.Files, True, True)
            Register("CopyFileToClipboard", "Скопировать файл в буфер", GestureActionCategory.Files, True, True)
            Register("CopyPathToClipboard", "Скопировать путь к файлу", GestureActionCategory.Files, True, True)
            Register("ShowProperties", "Свойства файла / EXIF", GestureActionCategory.Files, True, True)

            ' Tools & Special
            Register("TriggerOcr", "Распознать текст (OCR)", GestureActionCategory.Tools, True, False)
            Register("CaptureVideoFrame", "Сохранить видеокадр", GestureActionCategory.Tools, False, True)
            Register("ReloadFile", "Перезагрузить файл", GestureActionCategory.Tools, True, True)
            Register("None", "Не назначено", GestureActionCategory.Other, True, True)
        End Sub

        Private Sub Register(id As String, title As String, category As GestureActionCategory, supportsImage As Boolean, supportsVideo As Boolean)
            Dim spec As New GestureActionSpec(id, title, category, supportsImage, supportsVideo)
            actionsList.Add(spec)
            actionsById(id) = spec
        End Sub

        Public Function AllActions() As IReadOnlyList(Of GestureActionSpec)
            Return actionsList
        End Function

        Public Function TryGetAction(id As String, ByRef spec As GestureActionSpec) As Boolean
            If String.IsNullOrEmpty(id) Then
                spec = Nothing
                Return False
            End If
            Return actionsById.TryGetValue(id, spec)
        End Function

        Public Function GetActionTitle(id As String) As String
            Dim spec As GestureActionSpec = Nothing
            If TryGetAction(id, spec) Then Return spec.LocalizedTitle
            Return id
        End Function

        ''' <summary>Returns default gesture bindings as defined by FMSWIN-0386.</summary>
        Public Function GetDefaultBindings() As Dictionary(Of String, String)
            Dim dict As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            dict("LU") = "ToggleFullScreen"     ' Default required by the spec: Left-Up expands the picture to the full screen
            dict("R") = "NextFile"
            dict("L") = "PreviousFile"
            dict("U") = "ShowProperties"
            dict("D") = "DeleteToRecycleBin"
            dict("RU") = "OpenWithDefaultApp"
            dict("LD") = "OpenContainingFolder"
            dict("RD") = "CopyPathToClipboard"
            dict("DU") = "ToggleSlideshow"
            dict("UD") = "ZoomFit"
            Return dict
        End Function

    End Module

End Namespace
