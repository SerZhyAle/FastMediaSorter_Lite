Imports System.Collections.ObjectModel
Imports System.Security
Imports System.Threading.Tasks

Namespace Model

    Public NotInheritable Class DraftValues

        Private _pending As New Dictionary(Of String, Object)(StringComparer.Ordinal)
        Private _readers As New Dictionary(Of String, Func(Of Object))(StringComparer.Ordinal)
        Private ReadOnly _secrets As New Dictionary(Of String, SecureString)(StringComparer.Ordinal)
        Private ReadOnly _takenSecretIds As New HashSet(Of String)(StringComparer.Ordinal)
        Private ReadOnly _handedOut As New List(Of SecureString)()
        Private ReadOnly _order As New List(Of String)()

        Public Sub New()
        End Sub

        Public Function [Get](Of T)(rowId As String) As T
            If String.IsNullOrEmpty(rowId) Then Return Nothing
            If _secrets.ContainsKey(rowId) OrElse _takenSecretIds.Contains(rowId) Then Return Nothing

            Dim pendingSnapshot As Dictionary(Of String, Object) = _pending
            Dim raw As Object = Nothing
            If pendingSnapshot.TryGetValue(rowId, raw) Then
                Return ConvertTo(Of T)(raw)
            End If

            Dim readerSnapshot As Dictionary(Of String, Func(Of Object)) = _readers
            Dim reader As Func(Of Object) = Nothing
            If readerSnapshot.TryGetValue(rowId, reader) AndAlso reader IsNot Nothing Then
                Return ConvertTo(Of T)(reader.Invoke())
            End If

            Return Nothing
        End Function

        Public Function IsChanged(rowId As String) As Boolean
            If String.IsNullOrEmpty(rowId) Then Return False
            Return _pending.ContainsKey(rowId) OrElse _secrets.ContainsKey(rowId) OrElse _takenSecretIds.Contains(rowId)
        End Function

        Public ReadOnly Property ChangedIds As IReadOnlyList(Of String)
            Get
                Return New ReadOnlyCollection(Of String)(_order.ToArray())
            End Get
        End Property

        Public Function TakeSecret(rowId As String) As SecureString
            If String.IsNullOrEmpty(rowId) Then Return Nothing
            Dim s As SecureString = Nothing
            If _secrets.TryGetValue(rowId, s) Then
                _secrets.Remove(rowId)
                _takenSecretIds.Add(rowId)
                If s IsNot Nothing Then _handedOut.Add(s)
                Return s
            End If
            Return Nothing
        End Function

        Public Sub SetValue(rowId As String, value As Object)
            SetPending(rowId, value)
        End Sub

        Public Event Changed As EventHandler

        ''' <summary>The row behind the latest <see cref="Changed"/>; Nothing when the change is not about one row.</summary>
        Friend Property LastChangedId As String

        Friend Sub Bind(rowId As String, read As Func(Of Object))
            If String.IsNullOrEmpty(rowId) Then Return
            Dim copy As New Dictionary(Of String, Func(Of Object))(_readers, StringComparer.Ordinal)
            copy(rowId) = read
            _readers = copy
        End Sub

        Friend Sub SetPending(rowId As String, value As Object)
            If String.IsNullOrEmpty(rowId) Then Return
            Dim hasStored As Boolean = False
            Dim stored As Object = Nothing
            Dim reader As Func(Of Object) = Nothing
            If _readers.TryGetValue(rowId, reader) AndAlso reader IsNot Nothing Then
                stored = reader.Invoke()
                hasStored = True
            End If

            If hasStored AndAlso Object.Equals(value, stored) Then
                If _pending.ContainsKey(rowId) Then
                    Dim copy As New Dictionary(Of String, Object)(_pending, StringComparer.Ordinal)
                    copy.Remove(rowId)
                    _pending = copy
                    If Not _secrets.ContainsKey(rowId) AndAlso Not _takenSecretIds.Contains(rowId) Then
                        _order.Remove(rowId)
                    End If
                    LastChangedId = rowId
                    RaiseEvent Changed(Me, EventArgs.Empty)
                End If
                Return
            End If

            Dim existing As Object = Nothing
            If _pending.TryGetValue(rowId, existing) AndAlso Object.Equals(existing, value) Then
                Return
            End If

            Dim nextMap As New Dictionary(Of String, Object)(_pending, StringComparer.Ordinal)
            nextMap(rowId) = value
            _pending = nextMap
            If Not _order.Contains(rowId) Then _order.Add(rowId)
            LastChangedId = rowId
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Friend Sub SetSecret(rowId As String, value As SecureString)
            If String.IsNullOrEmpty(rowId) Then Return
            If value Is Nothing OrElse value.Length = 0 Then
                If value IsNot Nothing Then value.Dispose()
                Dim removed As Boolean = False
                Dim oldSecret As SecureString = Nothing
                If _secrets.TryGetValue(rowId, oldSecret) Then
                    _secrets.Remove(rowId)
                    DisposeQuietly(oldSecret)
                    removed = True
                End If
                If _takenSecretIds.Remove(rowId) Then removed = True
                If removed Then
                    If Not _pending.ContainsKey(rowId) Then _order.Remove(rowId)
                    LastChangedId = rowId
                    RaiseEvent Changed(Me, EventArgs.Empty)
                End If
                Return
            End If

            Dim previous As SecureString = Nothing
            If _secrets.TryGetValue(rowId, previous) Then
                DisposeQuietly(previous)
            End If
            _takenSecretIds.Remove(rowId)
            _secrets(rowId) = value
            If Not _order.Contains(rowId) Then _order.Add(rowId)
            LastChangedId = rowId
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Friend Sub Revert()
            _pending = New Dictionary(Of String, Object)(StringComparer.Ordinal)
            WipeSecrets()
            _takenSecretIds.Clear()
            _order.Clear()
            LastChangedId = Nothing
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Friend Sub WipeSecrets()
            For Each s As SecureString In _secrets.Values
                DisposeQuietly(s)
            Next
            _secrets.Clear()
            For Each s As SecureString In _handedOut
                DisposeQuietly(s)
            Next
            _handedOut.Clear()
        End Sub

        Friend Sub RaiseChanged()
            LastChangedId = Nothing
            RaiseEvent Changed(Me, EventArgs.Empty)
        End Sub

        Private Shared Function ConvertTo(Of T)(raw As Object) As T
            If raw Is Nothing Then Return Nothing
            If TypeOf raw Is T Then Return DirectCast(raw, T)
            Return Nothing
        End Function

        Private Shared Sub DisposeQuietly(secret As SecureString)
            If secret Is Nothing Then Return
            Try
                secret.Dispose()
            Catch
            End Try
        End Sub

    End Class

    Public NotInheritable Class RowIssue
        Public Sub New(rowId As String, message As String)
            Me.RowId = rowId
            Me.Message = message
        End Sub

        Public ReadOnly Property RowId As String           ' Nothing = about the whole set
        Public ReadOnly Property Message As String
    End Class

    Public NotInheritable Class DraftResult
        Private Shared ReadOnly _applied As New DraftResult(True, New ReadOnlyCollection(Of RowIssue)(Array.Empty(Of RowIssue)()))

        Private Sub New(ok As Boolean, issues As IReadOnlyList(Of RowIssue))
            Me.IsApplied = ok
            Me.Issues = issues
        End Sub

        Friend ReadOnly Property IsApplied As Boolean
        Friend ReadOnly Property Issues As IReadOnlyList(Of RowIssue)

        Public Shared ReadOnly Property Applied As DraftResult
            Get
                Return _applied
            End Get
        End Property

        Public Shared Function Refused(message As String, Optional rowId As String = Nothing) As DraftResult
            Return New DraftResult(False, New ReadOnlyCollection(Of RowIssue)(New RowIssue() {New RowIssue(rowId, message)}))
        End Function

        Public Shared Function Refused(issues As IEnumerable(Of RowIssue)) As DraftResult
            Dim arr As RowIssue() = If(issues IsNot Nothing, New List(Of RowIssue)(issues).ToArray(), Array.Empty(Of RowIssue)())
            Return New DraftResult(False, New ReadOnlyCollection(Of RowIssue)(arr))
        End Function
    End Class

    Public NotInheritable Class DraftSet
        Public Sub New(id As String, applyCaption As String, apply As Func(Of DraftValues, Task(Of DraftResult)))
            Me.Id = id
            Me.ApplyCaption = applyCaption
            Me.Apply = apply
        End Sub

        Public ReadOnly Property Id As String
        Public ReadOnly Property ApplyCaption As String
        Public ReadOnly Property Apply As Func(Of DraftValues, Task(Of DraftResult))
        Public Property PendingText As Func(Of DraftValues, String)
        Public Property RevertCaption As String
        Public Property Elevated As Boolean                ' the Apply button carries the shield
        Public Property Values As DraftValues              ' created by the declaration; Nothing = the kit creates one
    End Class

End Namespace
