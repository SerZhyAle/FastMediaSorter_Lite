Option Strict On

Imports System.Globalization
Imports System.Windows
Imports Fms.UiKit.Dialogs
Imports Fms.UiKit.Model
Imports Xunit

''' <summary>The kit windows built outside KitWindow carry the interface language, so WPF picks glyphs, fonts and
''' line breaks for it, as on a page and in a probe capture.</summary>
<Trait("Kind", "UiKit")>
<Collection("UiSerial")>
Public NotInheritable Class LanguageTagFacts

    <Fact>
    Public Sub Dialog_and_notice_carry_the_interface_language()
        Sta.Run(
            Sub()
                Dim host = ListTestHost.EnsureHost()
                host.LanguageCode = "ar"
                host.UiCulture = New CultureInfo("ar")
                host.IsRightToLeft = True

                Dim dialog = KitDialogs.Build(DialogFixtures.DeleteFiles({"a.jpg"}), host)
                Assert.Equal("ar", dialog.Language.IetfLanguageTag)
                Assert.Equal(FlowDirection.RightToLeft, dialog.FlowDirection)

                Dim notice = KitNotices.Build(New NoticeSpec("language", NoticeKind.Toast, Function() "x"), host)
                Try
                    Assert.Equal("ar", notice.Language.IetfLanguageTag)

                    ' An open notice follows a live language switch.
                    host.LanguageCode = "de"
                    host.UiCulture = New CultureInfo("de")
                    host.IsRightToLeft = False
                    host.RaiseLanguageChanged()
                    Assert.Equal("de", notice.Language.IetfLanguageTag)
                    Assert.Equal(FlowDirection.LeftToRight, notice.FlowDirection)
                Finally
                    notice.Dispose()
                End Try
            End Sub)
    End Sub

End Class
