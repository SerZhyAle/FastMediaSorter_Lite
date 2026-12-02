Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Diagnostics
Imports FastMediaSorterCompanion
Imports Fms.UiKit.Model
Imports Fms.UiKit.Probe
Imports Fms.UiKit.Shell
Imports Xunit

''' <summary>FMSWIN-0451: the picker shape of the Share Manager's `mounted-disk` dialog - a Candidates list in a narrow
''' dialog with a fixed drive column and a trimmed volume-label column - laid out filled and empty at the largest
''' scale and again at the plain one. Each layout runs under the walk's watchdog with a bound of five seconds (a scene
''' takes tens of milliseconds), so a stage that stops returning fails here in seconds, with its trail, and not as a
''' hung walk. The dialog is the program's own, built over fixture drives; nothing here touches the machine's disks.</summary>
<Collection("UiSerial")>
<Trait("Kind", "UiKit")>
Public NotInheritable Class PickerShapeFacts

    Private Shared ReadOnly Bound As TimeSpan = TimeSpan.FromSeconds(5)

    ''' <summary>Scale 225 with the interface at 150 is the largest scene of the walk (ProbeMatrix: the extended
    ''' display scales {100, 150, 175, 225} and the extended interface scales {100, 150}).</summary>
    Private Const LargestScale As Integer = 225
    Private Const LargestInterface As Integer = 150

    <Fact>
    Public Sub FilledPickerLaysOutAtTheLargestScaleWithinTheBound()
        Dim faults As IReadOnlyList(Of String) = LayOutBounded(True, LargestScale, LargestInterface)
        Assert.True(faults.Count = 0, String.Join(Environment.NewLine, faults))
    End Sub

    <Fact>
    Public Sub EmptyPickerLaysOutAtTheLargestScaleWithinTheBound()
        Dim faults As IReadOnlyList(Of String) = LayOutBounded(False, LargestScale, LargestInterface)
        Assert.True(faults.Count = 0, String.Join(Environment.NewLine, faults))
    End Sub

    <Fact>
    Public Sub PickerLaysOutAtThePlainScaleWithinTheBound()
        Dim filledFaults As IReadOnlyList(Of String) = LayOutBounded(True, 100, 100)
        Dim emptyFaults As IReadOnlyList(Of String) = LayOutBounded(False, 100, 100)
        Assert.True(filledFaults.Count = 0, String.Join(Environment.NewLine, filledFaults))
        Assert.True(emptyFaults.Count = 0, String.Join(Environment.NewLine, emptyFaults))
    End Sub

    ''' <summary>Lays the dialog out on the shared STA thread under <see cref="Sta.RunBounded"/>: a stall past the bound
    ''' ends with the probe trail (the exception is the fact's failure), a return after the bound is a failure too.</summary>
    Private Shared Function LayOutBounded(filled As Boolean, scalePercent As Integer,
                                          interfacePercent As Integer) As IReadOnlyList(Of String)
        Dim found As IReadOnlyList(Of String) = Array.Empty(Of String)()
        Dim label As String = $"mounted-disk {If(filled, "default", "empty")} scale={scalePercent}% interface={interfacePercent}%"
        ProbeTrail.Reset()
        Dim clock As Stopwatch = Stopwatch.StartNew()
        Try
            ProbeTrail.BeginScene(label)
            Sta.RunBounded(
                Sub() found = LayOut(filled, scalePercent, interfacePercent),
                Function(elapsed) If(elapsed >= Bound, $"{label} did not finish within {Bound.TotalSeconds:0} s - " & ProbeTrail.Describe(), Nothing))
        Finally
            ProbeTrail.Reset()
        End Try
        clock.Stop()
        Assert.True(clock.Elapsed < Bound, $"{label} took {clock.Elapsed.TotalMilliseconds:0} ms, over the {Bound.TotalSeconds:0} s bound.")
        Return found
    End Function

    Private Shared Function LayOut(filled As Boolean, scalePercent As Integer, interfacePercent As Integer) As IReadOnlyList(Of String)
        Using SceneLanguage.Apply("ru")
            Using host As FixtureHost = FixtureHost.ForManager()
                KitApp.EnsureForTest(host, New KitCatalog("fixture", Array.Empty(Of WindowSpec)(), Array.Empty(Of DialogScene)()))
                Dim scene As New ProbeScene With {
                    .Language = "ru",
                    .ScalePercent = scalePercent,
                    .InterfacePercent = interfacePercent,
                    .SetId = "sharing",
                    .State = If(filled, "default", "empty")
                }
                Dim options As New ProbeOptions With {.DataState = True}
                Dim applicable As Boolean = False
                Dim faults As List(Of ProbeFault) = LayoutProbe.CheckDialog(
                    MountedDiskDialog.Create(Drives(filled)), scene, host, options, applicable)
                Assert.True(applicable, "The probe did not apply the state to the dialog.")
                Return faults.Select(Function(fault) fault.ToString()).ToList()
            End Using
        End Using
    End Function

    ''' <summary>Two ordinary drives and one whose label is longer than the narrow dialog's label column, so the trimmed
    ''' column has something to trim; none of them is a disk of this machine.</summary>
    Private Shared Function Drives(filled As Boolean) As Func(Of IReadOnlyList(Of MountedDrive))
        If Not filled Then
            Return Function() Array.Empty(Of MountedDrive)()
        End If
        Return Function() New MountedDrive() {
            New MountedDrive("E:\", Function() "Archive"),
            New MountedDrive("F:\", Function() "Work"),
            New MountedDrive("G:\", Function() "A volume label that is much longer than the label column of a narrow dialog")}
    End Function

End Class
