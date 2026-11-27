Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Threading.Tasks

''' <summary>The router help of the sharing pages (ticket FMSWIN-0401, part 12-A5): finds the router and opens the web
''' search for its model. The page writes its own summary lines around the call.</summary>
Friend Module RouterGuide
    ''' <summary>Detects the router off the calling thread, opens the search for it in the browser and returns the identity.</summary>
    Friend Async Function OpenSearchAsync() As Task(Of RouterIdentity)
        Dim identity As RouterIdentity = Await Task.Run(Function() RouterInfo.Detect())
        NetworkInfo.OpenInBrowser(RouterInfo.SearchUrl(identity))
        Return identity
    End Function
End Module
