Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO
Imports System.Threading.Tasks

''' <summary>The sentences of the phone-code intake, with the viewer's name taken from <see cref="ProductNames"/> as {0} - never
''' typed (ticket FMSWIN-0400, part 11-E1, finding F-11: the old form spelled the name in the key). No sentence holds the code.</summary>
Friend NotInheritable Class PhoneIntakeText

    Private Sub New()
    End Sub

    ''' <summary>Nothing to read yet.</summary>
    Friend Shared Function Idle() As String
        Return Localization.T("Введите код, вставьте его из буфера или откройте файл или снимок.")
    End Function

    ''' <summary>The hand-over is under way.</summary>
    Friend Shared Function Busy() As String
        Return Localization.TF("Передача в {0}..", ProductNames.Compact)
    End Function

    ''' <summary>A viewer took the code.</summary>
    Friend Shared Function Delivered() As String
        Return Localization.TF("Код передан: подтвердите добавление в окне {0}.", ProductNames.Compact)
    End Function

    ''' <summary>No viewer is installed beside the Share Manager: the code went to the clipboard.</summary>
    Friend Shared Function NoViewer() As String
        Return Localization.TF("{0} не найден на этом компьютере. Код помещён в буфер обмена - установите программу и вставьте код через «Импорт из буфера» в панели ресурсов.", ProductNames.Compact)
    End Function

    ''' <summary>A viewer is there but too old or silent: the code went to the clipboard.</summary>
    Friend Shared Function ViewerNotCapable() As String
        Return Localization.TF("Не удалось передать код: {0} старой версии или не ответил. Код помещён в буфер обмена - вставьте его через «Импорт из буфера» в панели ресурсов.", ProductNames.Compact)
    End Function

    ''' <summary>The clipboard is held by another program.</summary>
    Friend Shared Function ClipboardBusy() As String
        Return Localization.T("Буфер обмена занят другой программой")
    End Function

    ''' <summary>The file carries a schema newer than this program reads.</summary>
    Friend Shared Function UpdateRequired() As String
        Return Localization.TF("Файл создан более новой версией программы. Обновите {0}", ProductNames.Compact)
    End Function

    ''' <summary>The document is not a connection code or a resource settings file.</summary>
    Friend Shared Function Unreadable() As String
        Return Localization.T("Документ не читается как код подключения или файл настроек ресурса")
    End Function

End Class

''' <summary>What one read of an input came to: a code or a file ready to be handed over, or the sentence that says why not.
''' A code is a credential holder: it lives in memory only, is cleared by <see cref="PhoneIntakeFlow.SendAsync"/> and is never
''' logged or written into a sentence.</summary>
Friend NotInheritable Class IntakeRead

    Friend Enum ReadKind
        ''' <summary>Nothing readable: <see cref="Failure"/> says why.</summary>
        None = 0
        ''' <summary>A code text, held in <see cref="Code"/>.</summary>
        Code = 1
        ''' <summary>A document that is relayed as its path (the viewer reads it through its own bounded door).</summary>
        File = 2
    End Enum

    Friend ReadOnly Property Kind As ReadKind
    ''' <summary>The sentence for the status line when nothing was read; "" otherwise.</summary>
    Friend ReadOnly Property Failure As String
    ''' <summary>True when nothing was read because nothing was given (the status is the idle prompt, not an error).</summary>
    Friend ReadOnly Property IsIdle As Boolean
    ''' <summary>The trimmed code text (Kind = Code); a secret.</summary>
    Friend Property Code As String
    ''' <summary>The file path (Kind = File).</summary>
    Friend ReadOnly Property Path As String

    Friend ReadOnly Property Succeeded As Boolean
        Get
            Return Kind <> ReadKind.None
        End Get
    End Property

    Private Sub New(kind As ReadKind, failure As String, isIdle As Boolean, code As String, path As String)
        Me.Kind = kind
        Me.Failure = If(failure, "")
        Me.IsIdle = isIdle
        Me.Code = If(code, "")
        Me.Path = If(path, "")
    End Sub

    Friend Shared Function Failed(sentence As String, Optional idle As Boolean = False) As IntakeRead
        Return New IntakeRead(ReadKind.None, sentence, idle, "", "")
    End Function

    Friend Shared Function OfCode(code As String) As IntakeRead
        Return New IntakeRead(ReadKind.Code, "", False, code, "")
    End Function

    Friend Shared Function OfFile(path As String) As IntakeRead
        Return New IntakeRead(ReadKind.File, "", False, "", path)
    End Function

    ''' <summary>Forgets the code.</summary>
    Friend Sub Clear()
        Code = ""
    End Sub

    ''' <summary>Never the code.</summary>
    Public Overrides Function ToString() As String
        Return "IntakeRead(" & Kind.ToString() & ")"
    End Function

End Class

Friend Enum IntakeOutcomeKind
    ''' <summary>Nothing was handed over: the read had failed.</summary>
    NotSent = 0
    ''' <summary>A viewer took it; the window can close.</summary>
    Delivered = 1
    ''' <summary>No viewer took it; the code is on the clipboard.</summary>
    CodeOnClipboard = 2
    ''' <summary>No viewer took it and the clipboard is held by another program.</summary>
    ClipboardBusy = 3
End Enum

''' <summary>What a hand-over came to, with the one sentence that says it.</summary>
Friend NotInheritable Class IntakeOutcome
    Friend ReadOnly Property Kind As IntakeOutcomeKind
    Friend ReadOnly Property Text As String

    Friend Sub New(kind As IntakeOutcomeKind, text As String)
        Me.Kind = kind
        Me.Text = If(text, "")
    End Sub

    ''' <summary>True when the window of the intake may close (a viewer has the code).</summary>
    Friend ReadOnly Property ClosesWindow As Boolean
        Get
            Return Kind = IntakeOutcomeKind.Delivered
        End Get
    End Property

    ''' <summary>Tone name for kit pages: "Success", "Warning", "Danger" or "Neutral".</summary>
    Friend ReadOnly Property Tone As String
        Get
            Select Case Kind
                Case IntakeOutcomeKind.Delivered : Return "Success"
                Case IntakeOutcomeKind.CodeOnClipboard : Return "Warning"
                Case IntakeOutcomeKind.ClipboardBusy : Return "Danger"
                Case Else : Return "Neutral"
            End Select
        End Get
    End Property
End Class

''' <summary>
''' The phone-code intake without a window (ticket FMSWIN-0400, part 11-E1; the bodies of the old intake form's
''' <c>DroppedIntakeFile</c>, <c>OpenIntakeFile</c>, <c>OnFromClipboard</c>, <c>TakeCode</c>, <c>RelayAsync</c>,
''' <c>ClipboardFallback</c> and <c>ShowFailure</c>, moved): reads a pasted code, a file, a screenshot or the clipboard with the
''' one reader of the viewer (<see cref="PhoneConnectionIntake"/>, <see cref="QrCodeDecoder"/>), and hands the result to the
''' viewer through <see cref="PhoneCodeHandOver"/> - the ONE importer; this class never imports and never writes a second
''' relay. The code is held in memory only, cleared after <see cref="SendAsync"/>, never logged. The window asks and shows.
''' </summary>
Friend NotInheritable Class PhoneIntakeFlow

    Private ReadOnly _relayCode As Func(Of String, Task(Of PhoneCodeRelay.RelayOutcome))
    Private ReadOnly _relayFile As Func(Of String, Task(Of PhoneCodeRelay.RelayOutcome))
    Private ReadOnly _clipboard As Func(Of String, Boolean)
    Private _pending As IntakeRead
    Private _isBusy As Boolean
    Private _stateText As String = ""
    Private _stateTone As String = "Neutral"

    ''' <summary>Cached by the page refresh from <see cref="CameraCaptureSource.EnumerateCameras"/>; never probes on read.</summary>
    Friend Property CameraAvailable As Boolean

    ''' <summary>True while a valid code or file is staged in memory waiting for the Send command.</summary>
    Friend ReadOnly Property HasPending As Boolean
        Get
            Return _pending IsNot Nothing AndAlso _pending.Succeeded
        End Get
    End Property

    Friend ReadOnly Property IsBusy As Boolean
        Get
            Return _isBusy
        End Get
    End Property

    Friend ReadOnly Property StateText As String
        Get
            Return If(String.IsNullOrEmpty(_stateText), PhoneIntakeText.Idle(), _stateText)
        End Get
    End Property

    Friend ReadOnly Property StateTone As String
        Get
            Return _stateTone
        End Get
    End Property

    ''' <summary>Stages a read in memory (or records its failure on the state row). Clears any previous pending code.</summary>
    Friend Sub SetPending(read As IntakeRead)
        _pending?.Clear()
        If read IsNot Nothing AndAlso read.Succeeded Then
            _pending = read
            _stateText = PhoneIntakeText.Idle()
            _stateTone = "Neutral"
        Else
            _pending = Nothing
            If read Is Nothing OrElse read.IsIdle Then
                _stateText = PhoneIntakeText.Idle()
                _stateTone = "Neutral"
            Else
                _stateText = read.Failure
                _stateTone = "Danger"
            End If
        End If
    End Sub

    Friend Sub ClearPending()
        _pending?.Clear()
        _pending = Nothing
        _stateText = ""
        _stateTone = "Neutral"
    End Sub

    ''' <summary>Sends the staged read to the viewer, updates the state row and clears the in-memory code.</summary>
    Friend Async Function SendPendingAsync() As Task(Of IntakeOutcome)
        If _isBusy Then Return New IntakeOutcome(IntakeOutcomeKind.NotSent, StateText)
        Dim read As IntakeRead = _pending
        _pending = Nothing
        If read Is Nothing OrElse Not read.Succeeded Then
            _stateText = PhoneIntakeText.Idle()
            _stateTone = "Neutral"
            Return New IntakeOutcome(IntakeOutcomeKind.NotSent, _stateText)
        End If
        _isBusy = True
        _stateText = PhoneIntakeText.Busy()
        _stateTone = "Neutral"
        Try
            Dim outcome As IntakeOutcome = Await SendAsync(read)
            _stateText = outcome.Text
            _stateTone = outcome.Tone
            Return outcome
        Finally
            _isBusy = False
        End Try
    End Function

    ''' <param name="viewerExePath">The viewer probe the tray's own item uses.</param>
    Friend Sub New(viewerExePath As Func(Of String))
        Me.New(viewerExePath, Nothing, Nothing, Nothing)
    End Sub

    ''' <summary>The same with the three outside effects replaceable (a fact hands in recorders; the product passes Nothing).</summary>
    Friend Sub New(viewerExePath As Func(Of String),
                   relayCode As Func(Of String, Task(Of PhoneCodeRelay.RelayOutcome)),
                   relayFile As Func(Of String, Task(Of PhoneCodeRelay.RelayOutcome)),
                   clipboard As Func(Of String, Boolean))
        Dim handOver As New PhoneCodeHandOver(viewerExePath)
        _relayCode = relayCode
        If _relayCode Is Nothing Then _relayCode = Function(code As String) handOver.RelayAsync(code)
        _relayFile = relayFile
        If _relayFile Is Nothing Then
            _relayFile = Function(path As String) Task.Run(Function() New PhoneCodeRelay(viewerExePath).RelayDocumentFile(path))
        End If
        _clipboard = clipboard
        If _clipboard Is Nothing Then _clipboard = Function(code As String) PhoneCodeHandOver.ClipboardFallback(code)
    End Sub

    ''' <summary>The one supported intake file among dropped paths, or Nothing.</summary>
    Friend Shared Function SupportedFile(paths As IEnumerable(Of String)) As String
        If paths Is Nothing Then Return Nothing
        For Each path As String In paths
            If PhoneConnectionIntake.IsSupportedFile(path) Then Return path
        Next
        Return Nothing
    End Function

    ''' <summary>The sentence of a refused read: the reader's own detail when it has one, else by the class of the failure.</summary>
    Friend Shared Function FailureText(read As FmsConfigReadResult) As String
        If read IsNot Nothing AndAlso read.Detail IsNot Nothing AndAlso read.Detail.Length > 0 Then
            Return read.Detail
        ElseIf read IsNot Nothing AndAlso read.Failure = FmsConfigFailure.UpdateRequired Then
            Return PhoneIntakeText.UpdateRequired()
        End If
        Return PhoneIntakeText.Unreadable()
    End Function

    ''' <summary>One file in hand (opened or dropped): checked by the one reader, then relayed as a path - the viewer reads it
    ''' through its own bounded door, so a multi-line document never has to fit the wake transport.</summary>
    Friend Function FromFile(path As String) As IntakeRead
        Dim read As FmsConfigReadResult = PhoneConnectionIntake.ReadFile(path)
        If Not read.Succeeded Then Return IntakeRead.Failed(FailureText(read))
        Return IntakeRead.OfFile(path)
    End Function

    ''' <summary>A screenshot or text on the clipboard. A refused decode says what the decoder says.</summary>
    Friend Async Function FromClipboardAsync() As Task(Of IntakeRead)
        Dim qr As QrDecodeResult = Await QrCodeDecoder.DecodeClipboardAsync()
        If Not qr.Succeeded Then Return IntakeRead.Failed(qr.FailureMessage)
        Return FromText(qr.Text)
    End Function

    ''' <summary>A code in hand: checked by the one reader. Empty text is the idle prompt, not an error.</summary>
    Friend Function FromText(code As String) As IntakeRead
        Dim payload As String = If(code, "").Trim()
        If payload.Length = 0 Then Return IntakeRead.Failed(PhoneIntakeText.Idle(), idle:=True)
        Dim read As FmsConfigReadResult = PhoneConnectionIntake.ReadText(payload)
        If Not read.Succeeded Then Return IntakeRead.Failed(FailureText(read))
        Return IntakeRead.OfCode(payload)
    End Function

    ''' <summary>Hands what was read to the viewer. The relay runs off the calling thread; the answer comes back on the caller's
    ''' own context, where the clipboard fallback is allowed to run. The code is cleared when this returns.</summary>
    Friend Async Function SendAsync(read As IntakeRead) As Task(Of IntakeOutcome)
        If read Is Nothing OrElse Not read.Succeeded Then
            Return New IntakeOutcome(IntakeOutcomeKind.NotSent, If(read Is Nothing, PhoneIntakeText.Idle(), read.Failure))
        End If
        Try
            Dim relayed As PhoneCodeRelay.RelayOutcome
            If read.Kind = IntakeRead.ReadKind.File Then
                relayed = Await _relayFile(read.Path)
            Else
                relayed = Await _relayCode(read.Code)
            End If
            Select Case relayed
                Case PhoneCodeRelay.RelayOutcome.Delivered
                    Return New IntakeOutcome(IntakeOutcomeKind.Delivered, PhoneIntakeText.Delivered())
                Case PhoneCodeRelay.RelayOutcome.NoViewer
                    Return ClipboardFallback(read, PhoneIntakeText.NoViewer())
                Case Else
                    Return ClipboardFallback(read, PhoneIntakeText.ViewerNotCapable())
            End Select
        Finally
            read.Clear()
        End Try
    End Function

    ''' <summary>The fallback when no viewer took the code: the privacy-marker clipboard door, on the caller's thread, and the one
    ''' sentence that says where the code now is. The code never appears twice.</summary>
    Private Function ClipboardFallback(read As IntakeRead, message As String) As IntakeOutcome
        Dim code As String = If(read.Kind = IntakeRead.ReadKind.File, TextOfFile(read.Path), read.Code)
        If code.Length = 0 OrElse Not _clipboard(code) Then
            Return New IntakeOutcome(IntakeOutcomeKind.ClipboardBusy, PhoneIntakeText.ClipboardBusy())
        End If
        Return New IntakeOutcome(IntakeOutcomeKind.CodeOnClipboard, message)
    End Function

    ''' <summary>The code a file holds, for the clipboard fallback only: a picture is decoded, a document read as UTF-8 within the
    ''' reader's own size bound. "" when it cannot be had again.</summary>
    Private Shared Function TextOfFile(path As String) As String
        Try
            If PhoneConnectionIntake.IsImageFile(path) Then
                Dim qr As QrDecodeResult = QrCodeDecoder.DecodeFile(path)
                Return If(qr.Succeeded, qr.Text.Trim(), "")
            End If
            Dim info As New FileInfo(path)
            If info.Length > PhoneConnectionIntake.MaxFileBytes Then Return ""
            Return System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(path)).Trim()
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
            Return ""
        End Try
    End Function

End Class
