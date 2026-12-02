Option Strict On

Imports System.Linq
Imports System.Drawing
Imports System.IO
Imports System.Reflection
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports FastMediaSorterCompanion
Imports Xunit

<Collection(UiLanguageCollection.Name)>
Public Class ClipboardSlotStatusTests
    <Fact>
    Public Async Function Refresh_uses_device_metadata_without_downloading_or_touching_the_local_clipboard() As Task
        Using populated As New ClipboardTestServer(), empty As New ClipboardTestServer(), rig As New ClipboardTestRig()
            populated.Stored = Encoding.UTF8.GetBytes("private value")
            rig.Targets.Add(ClipboardTestKit.TargetOf(populated, "Home"))
            rig.Targets.Add(ClipboardTestKit.TargetOf(empty, "Other"))
            Dim slots As IReadOnlyList(Of ClipboardSlotStatus) = Await rig.Exchange().QueryClipboardSizeAsync(ClipboardTestKit.Token())
            Assert.Equal(2, slots.Count)
            Assert.Equal("Home", slots(0).Label)
            Assert.True(slots(0).Result.IsDone)
            Assert.True(slots(0).Result.Value.Size >= populated.Stored.LongLength)
            Assert.Equal(ExchangeClipboardOutcome.Empty, slots(1).Result.Outcome)
            Assert.Equal(1, populated.Infos)
            Assert.Equal(1, empty.Infos)
            Assert.Equal(0, populated.Gets)
            Assert.Equal(0, empty.Gets)
            Assert.Equal(0, populated.Puts)
            Assert.Equal(0, rig.Port.Reads)
            Assert.Equal(0, rig.Port.Places)
            Assert.DoesNotContain("private value", String.Join(" ", slots.Select(Function(s) s.DisplayText())))
        End Using
    End Function

    <Fact>
    Public Async Function Refresh_with_no_accounts_opens_no_clipboard() As Task
        Using rig As New ClipboardTestRig()
            Assert.Empty(Await rig.Exchange().QueryClipboardSizeAsync(ClipboardTestKit.Token()))
            Assert.Equal(0, rig.Port.Reads)
            Assert.Equal(0, rig.Port.Places)
        End Using
    End Function
End Class
