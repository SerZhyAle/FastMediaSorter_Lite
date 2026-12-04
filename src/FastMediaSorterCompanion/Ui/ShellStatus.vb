Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Sza.UiKit.Model

''' <summary>The status line of share-main at rest and while a full check runs (structure/sm-shell.md 1.5).
''' A page's Notify replaces it for 6 s; that is the kit's behaviour.</summary>
Friend NotInheritable Class ShellStatus

    Private Sub New()
    End Sub

    Friend Shared Function Current(ctx As ManagerPageContext) As StatusLine
        Dim service As ManagerSnapshotService = If(ctx IsNot Nothing AndAlso ctx.Snapshot IsNot Nothing, ctx.Snapshot, ManagerSnapshotService.Instance)
        If service.FullRunActive Then
            Return New StatusLine With {
                .Text = Localization.T("Идёт проверка.."),
                .Command = New KitCommand("status-cancel", Localization.T("Отмена"),
                                          Function(c) service.CancelFullRunAsync())}
        End If
        Dim line As String = service.Current.BackgroundLine
        If String.IsNullOrEmpty(line) Then
            Dim isService As Boolean = If(ctx IsNot Nothing AndAlso ctx.IsFixture,
                                          ctx.NetworkServiceHost,
                                          ServerFeatures.HostMode() = ServerHostMode.SystemService)
            line = OverviewState.BackgroundHostLine(isService)
        End If
        Return New StatusLine With {.Text = line}
    End Function

End Class
