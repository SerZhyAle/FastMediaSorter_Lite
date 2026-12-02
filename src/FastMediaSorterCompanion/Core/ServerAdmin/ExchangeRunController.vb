Option Strict On

Imports System.Threading
Imports System.Threading.Tasks

''' <summary>One outcome line of a server action: the words and whether they are good news.</summary>
Friend NotInheritable Class ServerActionResult
    Friend Sub New(text As String, ok As Boolean, Optional rowId As String = "")
        Me.Text = If(text, "")
        Me.Ok = ok
        Me.RowId = If(rowId, "")
    End Sub
    Friend ReadOnly Property Text As String
    Friend ReadOnly Property Ok As Boolean
    Friend ReadOnly Property RowId As String
End Class

''' <summary>The console start and stop of the exchange server window, without the window. FMSWIN-0393 stage 15-A1.</summary>
Friend NotInheritable Class ExchangeRunController
    Private ReadOnly _settings As ExchangeSettings
    Private ReadOnly _start As Func(Of ExchangeProcess.StartOutcome)
    Private ReadOnly _stop As Func(Of ExchangeProcess.StopOutcome)
    Private _attached As Boolean

    Friend Sub New(settings As ExchangeSettings)
        Me.New(settings, Function() ExchangeProcess.Start(), Function() ExchangeProcess.StopServer())
        AddHandler ExchangeProcess.ConsoleExited, AddressOf OnConsoleExited
        _attached = True
    End Sub

    ''' <summary>Test seam: the start and stop delegates replace the process calls.</summary>
    Friend Sub New(settings As ExchangeSettings, start As Func(Of ExchangeProcess.StartOutcome), [stop] As Func(Of ExchangeProcess.StopOutcome))
        _settings = settings
        _start = start
        _stop = [stop]
    End Sub

    ''' <summary>Raised after a start that set EverStarted and saved the settings.</summary>
    Friend Event SettingsSaved As EventHandler

    ''' <summary>Re-raised from ExchangeProcess.ConsoleExited on the raising thread; the subscriber marshals.</summary>
    Friend Event ConsoleExited As EventHandler

    Friend Async Function StartAsync(shownPort As Integer, ct As CancellationToken) As Task(Of ServerActionResult)
        Dim outcome As ExchangeProcess.StartOutcome = Await Task.Run(_start, ct)
        If outcome = ExchangeProcess.StartOutcome.Started AndAlso _settings IsNot Nothing Then
            _settings.EverStarted = True
            Try
                _settings.Save()
                RaiseEvent SettingsSaved(Me, EventArgs.Empty)
            Catch ex As Exception
                AppFileLogger.LogException("Exchange: save after start", ex)
            End Try
        End If
        Return New ServerActionResult(ExchangeText.StartResult(outcome, shownPort),
                                      outcome = ExchangeProcess.StartOutcome.Started OrElse outcome = ExchangeProcess.StartOutcome.AlreadyRunning)
    End Function

    Friend Async Function StopAsync(ct As CancellationToken) As Task(Of ServerActionResult)
        Dim outcome As ExchangeProcess.StopOutcome = Await Task.Run(_stop, ct)
        Return New ServerActionResult(ExchangeText.StopResult(outcome),
                                      outcome = ExchangeProcess.StopOutcome.Stopped OrElse outcome = ExchangeProcess.StopOutcome.NotRunning)
    End Function

    Private Sub OnConsoleExited(sender As Object, e As EventArgs)
        RaiseEvent ConsoleExited(Me, e)
    End Sub

    Friend Sub Dispose()
        If _attached Then
            RemoveHandler ExchangeProcess.ConsoleExited, AddressOf OnConsoleExited
            _attached = False
        End If
    End Sub
End Class
