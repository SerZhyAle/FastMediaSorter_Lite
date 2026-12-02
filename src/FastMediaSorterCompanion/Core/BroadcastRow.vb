Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

''' <summary>One row of the broadcasts list, wrapping a <see cref="WorkerBroadcast"/> (FMSWIN-0393 stage 16-A2,
''' structure/sm-broadcasts.md 3.3 and 10.3). No UI or kit type.</summary>
Friend NotInheritable Class BroadcastRow

    Private Sub New(source As WorkerBroadcast)
        Me.Source = source
        Me.Id = If(source.Id, "")
        Me.Title = If(source.Title, "")
        Me.IsFolder = String.Equals(source.Kind, "folder", StringComparison.OrdinalIgnoreCase)
        Me.ItemCount = source.ItemCount
        Me.KindText = If(Me.IsFolder, Localization.TF("Папка ({0})", source.ItemCount), Localization.T("Файл"))
        Me.Created = BroadcastMessages.FormatStamp(source.CreatedAt)
        Me.CreatedSort = If(source.CreatedAt, "")
        Me.Expires = BroadcastMessages.ExpiryCell(source)
        Me.ExpiresSort = BuildExpiresSort(source)
        Me.Hits = source.Hits
        Me.HostPath = If(source.HostPath, "")
        Me.BytesServed = source.BytesServed
        Dim token As String = If(source.Token, "")
        Me.TokenPrefix = If(token.Length > 6, token.Substring(0, 6) & "..", token)
    End Sub

    Friend Shared Function From(b As WorkerBroadcast) As BroadcastRow
        If b Is Nothing Then Throw New ArgumentNullException(NameOf(b))
        Return New BroadcastRow(b)
    End Function

    Friend ReadOnly Property Source As WorkerBroadcast
    Friend ReadOnly Property Id As String
    Friend ReadOnly Property Title As String
    Friend ReadOnly Property IsFolder As Boolean
    Friend ReadOnly Property ItemCount As Integer
    Friend ReadOnly Property KindText As String
    Friend ReadOnly Property Created As String
    Friend ReadOnly Property CreatedSort As String
    Friend ReadOnly Property Expires As String
    Friend ReadOnly Property ExpiresSort As String
    Friend ReadOnly Property Hits As Long
    Friend ReadOnly Property HostPath As String
    Friend ReadOnly Property BytesServed As Long
    Friend ReadOnly Property TokenPrefix As String

    Private Shared Function BuildExpiresSort(b As WorkerBroadcast) As String
        If b.Expired Then Return "0|" & If(b.ExpiresAt, "")
        If String.IsNullOrEmpty(b.ExpiresAt) Then Return "2|"
        Return "1|" & b.ExpiresAt
    End Function

    Friend Shared Function SameAs(a As BroadcastRow, b As BroadcastRow) As Boolean
        If ReferenceEquals(a, b) Then Return True
        If a Is Nothing OrElse b Is Nothing Then Return False
        Return String.Equals(a.Id, b.Id, StringComparison.Ordinal) AndAlso
               String.Equals(a.Title, b.Title, StringComparison.Ordinal) AndAlso
               a.IsFolder = b.IsFolder AndAlso
               a.ItemCount = b.ItemCount AndAlso
               String.Equals(a.CreatedSort, b.CreatedSort, StringComparison.Ordinal) AndAlso
               String.Equals(a.ExpiresSort, b.ExpiresSort, StringComparison.Ordinal) AndAlso
               a.Source.Expired = b.Source.Expired AndAlso
               a.Hits = b.Hits AndAlso
               a.BytesServed = b.BytesServed AndAlso
               String.Equals(a.HostPath, b.HostPath, StringComparison.Ordinal) AndAlso
               String.Equals(a.TokenPrefix, b.TokenPrefix, StringComparison.Ordinal)
    End Function

End Class
