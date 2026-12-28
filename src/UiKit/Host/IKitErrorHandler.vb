Namespace Host

    ''' <summary>Optional host hook for unexpected kit command and dialog-action exceptions.
    ''' Hosts implement this alongside <see cref="IKitHost"/> to observe the full exception
    ''' (for structured logging, telemetry, or diagnostics) and optionally return a concise
    ''' user-facing message in place of <see cref="IKitStrings.CommandFailed"/>.</summary>
    Public Interface IKitErrorHandler
        ''' <summary>Called after the kit traces an unexpected exception with its full stack trace.
        ''' Return a non-empty user-facing message to show instead of <see cref="IKitStrings.CommandFailed"/>,
        ''' or Nothing / whitespace to keep the default generic message.</summary>
        Function FormatCommandError(commandId As String, ex As Exception) As String
    End Interface

End Namespace
