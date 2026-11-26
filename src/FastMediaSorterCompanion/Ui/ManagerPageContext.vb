Option Strict On

''' <summary>What Share Manager declarations may touch.</summary>
Friend NotInheritable Class ManagerPageContext
    Friend Property Engine As ScheduledEngine
    Friend Property AutostartEnabled As Func(Of Boolean)
    Friend Property FeatureEnabled As Func(Of Boolean)
    Friend Property SetFeatureEnabled As Action(Of Boolean)

    ''' <summary>The live context, built on each read (it holds no state of its own).</summary>
    Friend Shared ReadOnly Property Current As ManagerPageContext
        Get
            Dim engine As ScheduledEngine = ScheduledHost.Engine
            Return New ManagerPageContext With {
                .Engine = engine,
                .AutostartEnabled = AddressOf ReadAutostart,
                .FeatureEnabled = Function() engine.FeatureEnabled,
                .SetFeatureEnabled = Sub(value) engine.FeatureEnabled = value
            }
        End Get
    End Property

    Private Shared Function ReadAutostart() As Boolean
        Try
            Dim settings As New ShareSettings()
            settings.Load()
            Return settings.AutostartEnabled
        Catch
            Return False
        End Try
    End Function
End Class
