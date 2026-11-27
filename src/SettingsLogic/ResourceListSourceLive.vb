#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

' FMSWIN-0393 specs/21 slice 21-A3: the real world of ResourceListSource. NOT linked into Lite.Tests: it names Main_Form
' (ShareComponentInstalled, src/Main_Form.ShareLauncher.vb), which that project does not link. A VB class cannot name
' a type conditionally, so Live() is the second half of the Partial class of ResourceListSource.vb, as
' CacheLocationsLive.vb is the live half of StorageMeasurements. The modern project picks it up through ..\**\*.vb;
' src/FastMediaSorter.vbproj gets no entry.

Friend NotInheritable Partial Class ResourceListSource

    ''' <summary>The real world: the machine's registry, its DPAPI store and its share list (every argument is the
    ''' default the old panel used when it was passed Nothing), with the mirror read only while the Share Manager is
    ''' installed.</summary>
    ''' <param name="exchangeStateOf">The state of an attached resource for the type text (the "My devices" list); Nothing = no state text.</param>
    Friend Shared Function Live(Optional exchangeStateOf As Func(Of ResourceDescriptor, ExchangeResourceState?) = Nothing) As ResourceListSource
        Return New ResourceListSource(shareInstalledProbe:=AddressOf Main_Form.ShareComponentInstalled,
                                      exchangeStateOf:=exchangeStateOf)
    End Function

End Class
#End If
