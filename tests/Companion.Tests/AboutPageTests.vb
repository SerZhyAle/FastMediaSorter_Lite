Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Reflection
Imports System.Text.RegularExpressions
Imports System.Windows.Forms
Imports FastMediaSorterCompanion
Imports Xunit

''' <summary>
''' The About group of the Share Manager's "Справка" page (ticket 243 T-6, SETTINGS-NAVIGATION 2.0 section 3 rules 3 and 4):
''' every one of the thirteen required items has its control under the name <see cref="AboutItems.ManagerControl"/> gives it,
''' building the page opens nothing (only a click may), a click goes through <see cref="AboutResources"/>, and a link row is a
''' pointer-target high hit area. The viewer's half is Lite.Tests/AboutPageTests.vb.
''' </summary>
<Collection(UiLanguageCollection.Name)>
Public Class AboutPageTests

    Private Const BuilderFile As String = "Ui\Pages\HelpPage.vb"
    Private Const NetworkTokens As String = "Process\.Start|HttpClient|WebClient|WebRequest|HttpWebRequest|TcpClient|\bSocket\b|\bDns\.|\bPing\b"

    <Fact>
    Public Sub TheManagerAboutBuilderStartsNoProcessAndTouchesNoNetwork()
        Dim builder As String = ExchangeTestSupport.CodeOnly(ExchangeTestSupport.ReadSource(BuilderFile))
        Assert.False(Regex.IsMatch(builder, NetworkTokens), "the About builder reaches for a process or the network")
        Assert.Contains("AddressOpener.OpenProductLink(", builder)
        Assert.Contains("AboutResources.Open(", ExchangeTestSupport.ReadSource("Core\AddressOpener.vb"))
    End Sub

    <Fact>
    Public Sub KitHelpPage_HoldsEveryRequiredItemAndStartsNoProcessOnBuild()
        Dim oldStarter As Func(Of String, Boolean) = AddressOpener.Starter
        Dim started As New List(Of String)()
        Try
            AddressOpener.Starter = Function(addr)
                                        started.Add(addr)
                                        Return True
                                    End Function
            Dim ctx As New ManagerPageContext()
            Dim node As Fms.UiKit.Model.PageNode = FastMediaSorterCompanion.HelpPage.Node(ctx)
            Dim sp As Fms.UiKit.Model.SettingsPage = DirectCast(node.Content.Invoke(), Fms.UiKit.Model.SettingsPage)
            Assert.Empty(started)

            Dim ids As New HashSet(Of String)(StringComparer.Ordinal)
            Dim rowsById As New Dictionary(Of String, Fms.UiKit.Model.SettingBase)(StringComparer.Ordinal)
            For Each g As Fms.UiKit.Model.SettingGroup In sp.Groups
                ids.Add(g.Id)
                For Each r As Fms.UiKit.Model.SettingBase In g.Rows
                    ids.Add(r.Id)
                    rowsById(r.Id) = r
                Next
            Next

            For Each item As String In AboutItems.Required
                Dim name As String = AboutItems.ManagerControl(item)
                Assert.Contains(name, ids)
            Next

            Assert.Equal("about", sp.Groups(0).Id)
            Assert.Equal(AboutAuthor.Line, Localization.PlainValue(rowsById("managerAuthor").Description))

            Dim license As Fms.UiKit.Model.InfoSetting = Assert.IsType(Of Fms.UiKit.Model.InfoSetting)(rowsById("managerLicenseText"))
            Assert.True(license.LtrValue)

            Dim bundle As Fms.UiKit.Model.ActionSetting = Assert.IsType(Of Fms.UiKit.Model.ActionSetting)(rowsById("managerSupportBundle"))
            Assert.Single(bundle.Commands)
            Assert.Equal(Localization.T("Экспорт журналов для анализа"), bundle.Commands(0).Caption)
        Finally
            AddressOpener.Starter = oldStarter
        End Try
    End Sub

End Class
