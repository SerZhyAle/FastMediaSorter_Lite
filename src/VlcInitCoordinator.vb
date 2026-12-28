#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Threading.Tasks

''' <summary>
''' Coordinates cold LibVLC engine and player initialization off the UI thread while keeping
''' single-flight deduplication and shutdown-lease safety.
'''
''' Pure (no LibVLC, no WinForms): native object creation runs on a thread-pool thread under
''' <see cref="VlcNativeLease"/>, UI attachment runs back on the caller's synchronization context,
''' and any engine/player created while the window closed or whose attachment failed is disposed
''' in reverse order (player then engine).
''' </summary>
Friend NotInheritable Class VlcInitCoordinator(Of TEngine As Class, TPlayer As Class)

    Private NotInheritable Class CreatedPair
        Friend ReadOnly Engine As TEngine
        Friend ReadOnly Player As TPlayer

        Friend Sub New(engine As TEngine, player As TPlayer)
            Me.Engine = engine
            Me.Player = player
        End Sub
    End Class

    Private ReadOnly lease As VlcNativeLease
    Private inFlight As Task(Of Boolean)

    Friend Sub New(lease As VlcNativeLease)
        If lease Is Nothing Then Throw New ArgumentNullException(NameOf(lease))
        Me.lease = lease
    End Sub

    ''' <summary>
    ''' Returns the shared initialization task so concurrent callers (playback, audio metadata,
    ''' file details, live broadcast) await one attempt. A failed, faulted, or cancelled attempt
    ''' is not cached so a later call can retry.
    ''' </summary>
    Friend Function EnsureInitializedAsync(
        isReady As Func(Of Boolean),
        isClosing As Func(Of Boolean),
        prepareRuntimeAsync As Func(Of Task(Of Boolean)),
        tryTakePrewarmedAsync As Func(Of Task(Of TEngine)),
        createEngine As Func(Of TEngine),
        createPlayer As Func(Of TEngine, TPlayer),
        attachOnUi As Action(Of TEngine, TPlayer),
        disposePlayer As Action(Of TPlayer),
        disposeEngine As Action(Of TEngine),
        Optional onError As Action(Of Exception) = Nothing) As Task(Of Boolean)

        If isReady Is Nothing Then Throw New ArgumentNullException(NameOf(isReady))
        If isClosing Is Nothing Then Throw New ArgumentNullException(NameOf(isClosing))
        If createEngine Is Nothing Then Throw New ArgumentNullException(NameOf(createEngine))
        If createPlayer Is Nothing Then Throw New ArgumentNullException(NameOf(createPlayer))
        If attachOnUi Is Nothing Then Throw New ArgumentNullException(NameOf(attachOnUi))

        If isReady() Then Return Task.FromResult(True)
        If isClosing() OrElse lease.IsClosing Then Return Task.FromResult(False)

        If inFlight Is Nothing OrElse AttemptFailed(inFlight) Then
            inFlight = RunCoreAsync(isClosing, prepareRuntimeAsync, tryTakePrewarmedAsync,
                                    createEngine, createPlayer, attachOnUi,
                                    disposePlayer, disposeEngine, onError)
        End If
        Return inFlight
    End Function

    ''' <summary>True when a finished attempt did not yield a usable player and should be retried.</summary>
    Friend Shared Function AttemptFailed(attempt As Task(Of Boolean)) As Boolean
        If attempt Is Nothing Then Return True
        If Not attempt.IsCompleted Then Return False
        If attempt.IsFaulted OrElse attempt.IsCanceled Then Return True
        Return Not attempt.Result
    End Function

    Private Async Function RunCoreAsync(
        isClosing As Func(Of Boolean),
        prepareRuntimeAsync As Func(Of Task(Of Boolean)),
        tryTakePrewarmedAsync As Func(Of Task(Of TEngine)),
        createEngine As Func(Of TEngine),
        createPlayer As Func(Of TEngine, TPlayer),
        attachOnUi As Action(Of TEngine, TPlayer),
        disposePlayer As Action(Of TPlayer),
        disposeEngine As Action(Of TEngine),
        onError As Action(Of Exception)) As Task(Of Boolean)

        Dim prewarmed As TEngine = Nothing
        Try
            If isClosing() OrElse lease.IsClosing Then Return False

            If prepareRuntimeAsync IsNot Nothing Then
                If Not Await prepareRuntimeAsync().ConfigureAwait(True) Then Return False
                If isClosing() OrElse lease.IsClosing Then Return False
            End If

            If tryTakePrewarmedAsync IsNot Nothing Then
                prewarmed = Await tryTakePrewarmedAsync().ConfigureAwait(True)
                If isClosing() OrElse lease.IsClosing Then
                    DisposeQuietly(prewarmed, disposeEngine)
                    prewarmed = Nothing
                    Return False
                End If
            End If

            If Not lease.TryEnter() Then
                DisposeQuietly(prewarmed, disposeEngine)
                prewarmed = Nothing
                Return False
            End If

            Dim carriedEngine As TEngine = prewarmed
            prewarmed = Nothing

            Dim pair As CreatedPair = Await Task.Run(
                Function() As CreatedPair
                    Dim engine As TEngine = carriedEngine
                    Dim player As TPlayer = Nothing
                    Try
                        If lease.IsClosing Then
                            DisposeQuietly(engine, disposeEngine)
                            Return Nothing
                        End If
                        If engine Is Nothing Then
                            engine = createEngine()
                        End If
                        If engine Is Nothing OrElse lease.IsClosing Then
                            DisposeQuietly(engine, disposeEngine)
                            Return Nothing
                        End If
                        player = createPlayer(engine)
                        If player Is Nothing OrElse lease.IsClosing Then
                            DisposeQuietly(player, disposePlayer)
                            DisposeQuietly(engine, disposeEngine)
                            Return Nothing
                        End If
                        Return New CreatedPair(engine, player)
                    Catch
                        DisposeQuietly(player, disposePlayer)
                        DisposeQuietly(engine, disposeEngine)
                        Throw
                    Finally
                        lease.Leave()
                    End Try
                End Function).ConfigureAwait(True)

            If pair Is Nothing Then Return False
            If isClosing() OrElse lease.IsClosing Then
                DisposeQuietly(pair.Player, disposePlayer)
                DisposeQuietly(pair.Engine, disposeEngine)
                Return False
            End If

            Try
                attachOnUi(pair.Engine, pair.Player)
                Return True
            Catch
                DisposeQuietly(pair.Player, disposePlayer)
                DisposeQuietly(pair.Engine, disposeEngine)
                Throw
            End Try
        Catch ex As Exception
            DisposeQuietly(prewarmed, disposeEngine)
            If onError IsNot Nothing Then
                Try
                    onError(ex)
                Catch
                End Try
            End If
            Return False
        End Try
    End Function

    Private Shared Sub DisposeQuietly(Of T As Class)(target As T, disposer As Action(Of T))
        If target Is Nothing OrElse disposer Is Nothing Then Return
        Try
            disposer(target)
        Catch
        End Try
    End Sub

End Class
#End If
