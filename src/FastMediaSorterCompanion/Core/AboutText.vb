Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Windows.Forms
Imports Sza.UiKit.About

''' <summary>
''' The texts of the About page that depend on a value or on which parts are installed, without a control
''' (ticket FMSWIN-0401, part 12-A5; spec 12 section 4.1). The old window and the kit row of 12-E read the same figures.
''' </summary>
Friend Module AboutText
    ''' <summary>The licence's name as the About rows show it - a name, not a sentence, so it is not translated; it is a
    ''' constant (and not a literal argument) so that a placeholder can carry it and the parity scan does not read it as a key.</summary>
    Friend Const LicenseName As String = "MIT"

    ''' <summary>The part ids in the POSITIONING order, the order <see cref="NotInstalledList"/> names them in.</summary>
    Private ReadOnly PartIds As String() = {"viewer", "sharing", "scheduling"}

    ''' <summary>The display name of a part id. The default returns the id itself; 12-E sets the real names.</summary>
    Friend PartName As Func(Of String, String) = Function(id As String) id

    ''' <summary>The running version without the build metadata after the plus sign.</summary>
    Friend Function Version() As String
        Return KitAboutVersion.Normalize(Application.ProductVersion)
    End Function

    ''' <summary>The description of the installed parts: the sharing sentence, then the scheduling sentence, each only
    ''' when <paramref name="has"/> says its part is installed; one space between them, "" when neither.</summary>
    Friend Function Description(has As Func(Of String, Boolean)) As String
        Dim parts As New List(Of String)()
        If has("sharing") Then
            parts.Add(Localization.T("Локальная служба раздачи: раздаёт папки этого компьютера телефонам и SFTP-клиентам и подключает компьютер к учётной записи обмена."))
        End If
        If has("scheduling") Then
            parts.Add(Localization.T("Файловые операции по расписанию: копируют, перемещают, удаляют и архивируют файлы в заданное время. Устанавливаются вместе с Менеджером общего доступа и выполняются, пока он работает в вашем сеансе входа.") & " " & Localization.T("Если включить службу расписания, операции выполняются и без запущенной программы."))
        End If
        Return String.Join(" ", parts)
    End Function

    ''' <summary>The names of the parts <paramref name="has"/> reports as missing, in the POSITIONING order, joined by
    ''' a comma and a space; "" when none is missing.</summary>
    Friend Function NotInstalledList(has As Func(Of String, Boolean),
                                     Optional partNameResolver As Func(Of String, String) = Nothing) As String
        Dim resolve As Func(Of String, String) = If(partNameResolver, PartName)
        Dim names As New List(Of String)()
        For Each id In PartIds
            If Not has(id) Then names.Add(resolve(id))
        Next
        Return String.Join(", ", names)
    End Function

    ''' <summary>Localized display name of a product part id (ticket FMSWIN-0401, slice 12-E).</summary>
    Friend Function LocalizedPartName(id As String) As String
        Select Case id
            Case "viewer" : Return Localization.T("Медиа- и файловый менеджер")
            Case "sharing" : Return Localization.T("Локальная раздача")
            Case "scheduling" : Return Localization.T("Файловые операции по расписанию")
            Case Else : Return id
        End Select
    End Function

    Private _licenseCache As String

    ''' <summary>Reads the bundled LICENSE asset once and caches it; falls back to the localized notice on failure.</summary>
    Friend Function LicenseText() As String
        If _licenseCache IsNot Nothing Then Return _licenseCache
        Try
            Using s As IO.Stream = CompanionAssets.OpenBundledAsset("LICENSE")
                If s IsNot Nothing Then
                    Using r As New IO.StreamReader(s, System.Text.Encoding.UTF8)
                        Dim text As String = r.ReadToEnd().Trim()
                        If text.Length > 0 Then
                            _licenseCache = text
                            Return text
                        End If
                    End Using
                End If
            End Using
        Catch ex As Exception
            AppFileLogger.LogException("Manager About: reading the licence", ex)
        End Try
        Return Localization.T("Текст лицензии не найден рядом с программой.")
    End Function
End Module
