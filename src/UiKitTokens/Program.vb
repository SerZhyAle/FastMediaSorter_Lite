Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports Sza.UiKit.Theme

''' <summary>The token export runner (FMSWIN-0576): writes the kit's design tokens to one
''' machine-readable JSON file. Run by scripts/Export-UiKitTokens.ps1, never by hand.</summary>
Module Program

    Function Main(args As String()) As Integer
        Dim output As String = Nothing
        For Each arg As String In args
            If output Is Nothing AndAlso Not arg.StartsWith("-", StringComparison.Ordinal) Then
                output = arg
            End If
        Next
        If output Is Nothing Then
            Console.Error.WriteLine("usage: UiKitTokens <output-path>")
            Return 1
        End If
        TokenExport.WriteToFile(output)
        Console.Out.WriteLine("tokens: " & output)
        Return 0
    End Function

End Module
