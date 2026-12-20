Option Strict On
' FMSWIN-0942 (FMSWIN-0927 P2): the scheduled and remote schedule tables live in Sza.ScheduledKit. The Share Manager
' imports every row of the library's table into its own string layer at its old place in RegisterStrings, so its windows
' read the same keys as before without a second copy, and the count of its keys is unchanged.
Partial Public NotInheritable Class Localization
    Private Shared Sub AddScheduledKitStrings()
        For Each row As String() In ScheduledKitStrings.Rows
            Add(row(0), row(1), row(2), row(3), row(4), row(5), row(6), row(7), row(8), row(9), row(10), row(11), row(12))
        Next
        ' The library reads the language from its host; a process that loads this string layer is the Share Manager (or
        ' one of its harnesses), so the library speaks the language this layer speaks from the first lookup on.
        ShareManagerScheduledHost.Install()
    End Sub
End Class
