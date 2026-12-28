Namespace Host

    Friend Module KitErrorReporting

        ''' <summary>Traces the full exception (type, message, inner exceptions, and stack trace) and
        ''' resolves the user-facing status message, letting an optional <see cref="IKitErrorHandler"/>
        ''' on <paramref name="host"/> observe the failure and optionally supply a concise summary.</summary>
        Friend Function ReportCommandFailure(host As IKitHost,
                                             tracePrefix As String,
                                             commandId As String,
                                             ex As Exception,
                                             Optional fallback As String = "") As String
            If ex IsNot Nothing Then
                System.Diagnostics.Trace.TraceError("{0}: {1}", tracePrefix, ex.ToString())
            End If

            Dim defaultMessage As String = If(host?.Strings?.CommandFailed, fallback)
            Dim handler As IKitErrorHandler = TryCast(host, IKitErrorHandler)
            If handler Is Nothing OrElse ex Is Nothing Then Return defaultMessage

            Try
                Dim custom As String = handler.FormatCommandError(If(commandId, ""), ex)
                If Not String.IsNullOrWhiteSpace(custom) Then Return custom.Trim()
            Catch handlerEx As Exception
                System.Diagnostics.Trace.TraceError("IKitErrorHandler.FormatCommandError ({0}): {1}", If(commandId, ""), handlerEx.ToString())
            End Try
            Return defaultMessage
        End Function

    End Module

End Namespace
