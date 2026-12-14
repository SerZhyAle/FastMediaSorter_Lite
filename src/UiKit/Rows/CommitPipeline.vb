Namespace Rows

    Friend NotInheritable Class CommitPipeline

        Private Sub New()
        End Sub

        ''' <summary>The one order of an at-once commit (KIT_API 2.5): Validate -> Write -> read again -> AfterCommit -> conditions.</summary>
        Friend Shared Function Run(row As RowModel, validate As Func(Of String), write As Action,
                                   readAgain As Action) As Boolean
            Dim message As String = If(validate Is Nothing, Nothing, validate.Invoke())
            If Not String.IsNullOrEmpty(message) Then
                row.Refuse(message)
                Return False
            End If

            Try
                If write IsNot Nothing Then write.Invoke()
            Catch ex As Exception
                Dim fallback As String = If(row.Scope.Host.Strings IsNot Nothing, row.Scope.Host.Strings.CommandFailed, "Failed")
                row.Refuse(fallback)
                If readAgain IsNot Nothing Then row.ReadAgain(readAgain)
                Return False
            End Try

            row.ClearRefusal()
            If readAgain IsNot Nothing Then row.ReadAgain(readAgain)
            Dim after = row.Scope.AfterCommit
            If after IsNot Nothing Then after.Invoke(row.Id)
            Dim again = row.Scope.Reevaluate
            If again IsNot Nothing Then again.Invoke()
            Return True
        End Function

    End Class

End Namespace
