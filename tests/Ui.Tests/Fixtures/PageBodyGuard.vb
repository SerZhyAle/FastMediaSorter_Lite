Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections
Imports System.Reflection
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows
Imports Sza.UiKit.Shell

Namespace Fixtures

    ''' <summary>Installs a temporary <see cref="PageHost"/> body factory and restores the previous one on Dispose,
    ''' so tests that register a stub SettingsPage body cannot poison later Probe/Layout tests in the same process.</summary>
    Friend NotInheritable Class PageBodyGuard
        Implements IDisposable

        Private Shared ReadOnly FactoriesField As FieldInfo =
            GetType(PageHost).GetField("BodyFactories", BindingFlags.NonPublic Or BindingFlags.Static)

        Private ReadOnly _contentType As Type
        Private ReadOnly _hadPrevious As Boolean
        Private ReadOnly _previous As Object
        Private _disposed As Boolean

        Private Sub New(contentType As Type, factory As Func(Of PageNode, PageContent, IPageSession, Sza.UiKit.Host.IKitHost, IPageBody))
            _contentType = contentType
            Dim factories As IDictionary = DirectCast(FactoriesField.GetValue(Nothing), IDictionary)
            SyncLock factories
                _hadPrevious = factories.Contains(contentType)
                _previous = If(_hadPrevious, factories(contentType), Nothing)
            End SyncLock
            PageHost.RegisterBody(contentType, factory)
        End Sub

        Friend Shared Function Use(contentType As Type,
                                   factory As Func(Of PageNode, PageContent, IPageSession, Sza.UiKit.Host.IKitHost, IPageBody)) As IDisposable
            Return New PageBodyGuard(contentType, factory)
        End Function

        Friend Shared Sub RestoreDefaultSettingsBody()
            PageHost.RegisterBody(GetType(SettingsPage),
                                  Function(p, c, s, h) SettingsPageBody.Create(p, DirectCast(c, SettingsPage), s, h))
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            If _disposed Then Return
            _disposed = True
            Dim factories As IDictionary = DirectCast(FactoriesField.GetValue(Nothing), IDictionary)
            SyncLock factories
                If _hadPrevious Then
                    factories(_contentType) = _previous
                Else
                    factories.Remove(_contentType)
                End If
            End SyncLock
        End Sub

    End Class

End Namespace
