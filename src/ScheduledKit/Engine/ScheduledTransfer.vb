Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.IO

' Export and import of the scheduled operations as one service with a result object (slice 14-A4, section 3.2 item 14).
'
' It is the orchestration the Share Manager's two buttons used to hold: the format itself stays in ScheduledExportPackage
' (ScheduledStore.vb), which this class only calls. No window, no message box: a surface reads the answer and says it in
' its own words. An exception is logged by its TYPE only - an id or a path from a foreign file does not belong in a log -
' and is never shown.

''' <summary>What an import did: whether the file read as an export at all, how many operations went in or were left out,
''' and (later) a reason per skipped one.</summary>
Friend NotInheritable Class ScheduledImportResult

    Friend Sub New(readable As Boolean, imported As Integer, notImported As Integer, reasons As IReadOnlyList(Of String))
        _readable = readable
        _imported = imported
        _notImported = notImported
        _reasons = If(reasons, New List(Of String)())
    End Sub

    Private ReadOnly _readable As Boolean
    Private ReadOnly _imported As Integer
    Private ReadOnly _notImported As Integer
    Private ReadOnly _reasons As IReadOnlyList(Of String)

    ''' <summary>False when the file is missing, cannot be read or does not read as an export of scheduled operations.</summary>
    Friend ReadOnly Property Readable As Boolean
        Get
            Return _readable
        End Get
    End Property

    Friend ReadOnly Property Imported As Integer
        Get
            Return _imported
        End Get
    End Property

    Friend ReadOnly Property NotImported As Integer
        Get
            Return _notImported
        End Get
    End Property

    ''' <summary>NEW: a reason per skipped operation. Empty until ScheduledExportPackage returns reasons (P4).</summary>
    Friend ReadOnly Property Reasons As IReadOnlyList(Of String)
        Get
            Return _reasons
        End Get
    End Property

    ''' <summary>The answer for a file that did not read.</summary>
    Friend Shared Function Unreadable() As ScheduledImportResult
        Return New ScheduledImportResult(False, 0, 0, Nothing)
    End Function

End Class

Friend NotInheritable Class ScheduledTransfer

    Private Sub New()
    End Sub

    ''' <summary>ScheduledExportPackage.ExportToFile (a Sub, ScheduledStore.vb); False on a write failure (the exception
    ''' type is logged as OnScheduledExport logs it, never shown). A folder that does not exist is a failure too - the
    ''' save dialog only ever answers an existing one, so nothing is created behind the person's back.</summary>
    Friend Shared Function Export(path As String, store As ScheduledStore) As Boolean
        Try
            If String.IsNullOrWhiteSpace(path) Then Return False
            Dim folder As String = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))
            If String.IsNullOrEmpty(folder) OrElse Not Directory.Exists(folder) Then Return False
            ScheduledExportPackage.ExportToFile(store, path)
            Return True
        Catch ex As Exception
            AppFileLogger.WriteLine("Scheduled operations: export failed (" & ex.GetType().Name & ")")
            Return False
        End Try
    End Function

    ''' <summary>ScheduledExportPackage.ImportFromFile with AddressOf ScheduledResourceRegistry.Lookup and the engine; an
    ''' exception is logged by type and answers Readable = False, as OnScheduledImport's Catch does today.</summary>
    Friend Shared Function Import(path As String, store As ScheduledStore, engine As ScheduledEngine) As ScheduledImportResult
        Try
            Dim outcome As ScheduledExportImportResult = ScheduledExportPackage.ImportFromFile(path, store, AddressOf ScheduledResourceRegistry.Lookup, engine)
            Return New ScheduledImportResult(outcome.Readable, outcome.Imported, outcome.NotImported, Nothing)
        Catch ex As Exception
            AppFileLogger.WriteLine("Scheduled operations: import failed (" & ex.GetType().Name & ")")
            Return ScheduledImportResult.Unreadable()
        End Try
    End Function

End Class
