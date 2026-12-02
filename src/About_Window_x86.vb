#If NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

''' <summary>
''' The About window of the 32-bit fallback (ticket FMSWIN-0450, ABOUT-PAGE 1.1 rules 1-4). Its settings window has no
''' About page, so a button there opens this one: the product's name, what it is, the running version, the author block
''' (once), the program's own page and its help. Opening it contacts nothing - an address is opened on a click only. RU and
''' EN, like the rest of the fallback.
'''
''' A plain <see cref="Form"/> filled here, not a Form class of its own: the context help map and its gate cover the .NET
''' programs only (the fallback has no help button and no F1), so this window has no row to declare there.
''' </summary>
Friend NotInheritable Class AboutWindowX86

    Private Const OpenButtonName As String = "btnAboutX86"
    Private Const TextWidth As Integer = 420

    Private Sub New()
    End Sub

    ''' <summary>Puts the button that opens the window into the bottom corner of <paramref name="settings"/>, once, and
    ''' writes its caption again on every call, so a language switch is followed.</summary>
    Friend Shared Sub AttachTo(settings As Form)
        Dim open As Button = TryCast(settings.Controls(OpenButtonName), Button)
        If open Is Nothing Then
            open = New Button With {.Name = OpenButtonName, .Size = New Size(140, 26),
                .Anchor = AnchorStyles.Bottom Or AnchorStyles.Right, .UseVisualStyleBackColor = True}
            open.Location = New Point(settings.ClientSize.Width - open.Width - 8, settings.ClientSize.Height - open.Height - 4)
            AddHandler open.Click, Sub() ShowOver(settings)
            settings.Controls.Add(open)
        End If
        open.Text = Localization.T("О программе")
    End Sub

    Private Shared Sub ShowOver(owner As Form)
        Using font As New Font("Segoe UI", 9.0F), window As Form = Build(font)
            window.ShowDialog(owner)
        End Using
    End Sub

    Private Shared Function Build(font As Font) As Form
        Dim window As New Form With {
            .Text = Localization.T("О программе"), .Font = font, .FormBorderStyle = FormBorderStyle.FixedDialog,
            .MaximizeBox = False, .MinimizeBox = False, .ShowIcon = False, .ShowInTaskbar = False,
            .StartPosition = FormStartPosition.CenterParent, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink}
        Dim body As New FlowLayoutPanel With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .FlowDirection = FlowDirection.TopDown, .WrapContents = False, .Padding = New Padding(16, 12, 16, 12)}
        Dim language As String = Localization.CurrentCode

        body.Controls.Add(TextLine(ProductNames.FullForLabel, 0))
        body.Controls.Add(TextLine(Localization.TF("Медиа- и файловый менеджер: просмотр и сортировка фото и видео одной клавишей, работа с файлами в папках, на серверах и устройствах." & vbCrLf & "Версия {0}",
                                                   Application.ProductVersion.Split("+"c)(0)), 8))

        ' The author block (ABOUT-PAGE 1.1 rule 3): the localized label, the name in Latin letters, the personal page.
        body.Controls.Add(TextLine(Localization.T("Автор"), 12))
        body.Controls.Add(TextLine(AboutAuthor.Name, 0))
        body.Controls.Add(LinkLine(window, AboutAuthor.SiteUrl, AboutAuthor.SiteUrl, 0))

        ' The program's own page, its address readable as text, and the help.
        Dim site As String = ProductLinks.Url(ProductLinks.Site, language)
        body.Controls.Add(TextLine(Localization.T("Сайт проекта"), 12))
        body.Controls.Add(LinkLine(window, site, site, 0))
        body.Controls.Add(LinkLine(window, Localization.T("Справка по программе"), ProductLinks.HelpOnline(language), 8))

        Dim close As New Button With {.Text = Localization.T("Закрыть"), .Size = New Size(100, 26), .Anchor = AnchorStyles.Right,
            .Margin = New Padding(3, 16, 3, 3), .DialogResult = DialogResult.Cancel, .UseVisualStyleBackColor = True}
        body.Controls.Add(close)
        window.Controls.Add(body)
        window.AcceptButton = close
        window.CancelButton = close
        Return window
    End Function

    Private Shared Function TextLine(text As String, gapAbove As Integer) As Label
        Return New Label With {.Text = text, .AutoSize = True, .MaximumSize = New Size(TextWidth, 0),
            .Margin = New Padding(3, gapAbove, 3, 2)}
    End Function

    Private Shared Function LinkLine(window As Form, text As String, address As String, gapAbove As Integer) As LinkLabel
        Dim link As New LinkLabel With {.Text = text, .AccessibleName = text, .AutoSize = True,
            .MaximumSize = New Size(TextWidth, 0), .Margin = New Padding(3, gapAbove, 3, 2), .TabStop = True}
        AddHandler link.LinkClicked, Sub() OpenAddress(window, address)
        Return link
    End Function

    ''' <summary>The one place an address of this window is opened, from a click only. A failure shows the address, so it
    ''' can be opened by hand (APP-BEHAVIOUR rule 6).</summary>
    Private Shared Sub OpenAddress(window As Form, address As String)
        Try
            Process.Start(New ProcessStartInfo(address) With {.UseShellExecute = True})
        Catch ex As Exception
            ViewerBox.Show(window, Localization.TF("Не удалось открыть ссылку в браузере. Откройте её вручную: {0}", address),
                           window.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End Try
    End Sub

End Class
#End If
