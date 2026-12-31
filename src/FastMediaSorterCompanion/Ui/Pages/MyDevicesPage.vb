Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Threading
Imports System.Windows.Threading
Imports Sza.UiKit.Model

''' <summary>Page "my-devices" of share-main (FMSWIN-1488): dedicated My devices page directly under Overview,
''' usable with no account and hosting linked devices, folded not-linked records, and folded older duplicates.</summary>
Friend NotInheritable Class MyDevicesPage

    Friend Const PageId As String = ExternalControlElementIds.MyDevices

    Private Sub New()
    End Sub

    Friend Shared Function Node(ctx As ManagerPageContext) As PageNode
        Return New PageNode(PageId, ExternalControlWords.Text(ExternalControlKeys.MyDevices), "content.devices") With {
            .IdentityInk = "settingsNavResources",
            .Purpose = Localization.T("Ваши связанные компьютеры и телефоны, добавление устройства и доступ к их файлам."),
            .Part = "exchange-account",
            .HelpId = "share-settings.external-control",
            .Keywords = New String() {
                ExternalControlWords.Text(ExternalControlKeys.MyDevicesAdd),
                ExternalControlWords.Text(ExternalControlKeys.MyDevicesOpenFiles),
                ExternalControlWords.Text(ExternalControlKeys.Name)},
            .Availability = Function() If(ctx.ExchangeGateOpen, Availability.Ready, Availability.Absent),
            .Content = Function() Build(ctx)}
    End Function

    Friend Shared Function Build(ctx As ManagerPageContext) As SettingsPage
        Return New SettingsPage With {
            .RefreshEvery = TimeSpan.FromSeconds(3),
            .Subscribe = Function(changed) Subscribe(ctx, changed),
            .Groups = New SettingGroup() {
                MyDevicesSection.DevicesGroup(ctx),
                MyDevicesSection.NotLinkedGroup(ctx),
                MyDevicesSection.OlderDuplicatesGroup(ctx)}}
    End Function

    Private Shared Function Subscribe(ctx As ManagerPageContext, changed As Action) As IDisposable
        If changed Is Nothing OrElse ctx Is Nothing Then Return Nothing
        Dim dispatcher As Dispatcher = Dispatcher.CurrentDispatcher
        Dim post As Action = Sub()
                                 Try
                                     dispatcher.BeginInvoke(changed)
                                 Catch
                                 End Try
                             End Sub
        Dim account As IDisposable = ctx.SubscribeAccount(changed)
        Dim circle As IDisposable = ctx.SubscribeCircle(post)
        Dim mode As IDisposable = ctx.SubscribeAccessMode(post)
        Dim offered As IDisposable = ctx.SubscribeOfferedFolders(post)
        Return New Unsubscribe(Sub()
                                   account?.Dispose()
                                   circle?.Dispose()
                                   mode?.Dispose()
                                   offered?.Dispose()
                               End Sub)
    End Function

    Private NotInheritable Class Unsubscribe
        Implements IDisposable

        Private _undo As Action

        Friend Sub New(undo As Action)
            _undo = undo
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            Interlocked.Exchange(_undo, Nothing)?.Invoke()
        End Sub
    End Class

End Class
