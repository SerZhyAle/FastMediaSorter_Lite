#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Reflection
Imports System.Threading.Tasks
Imports Sza.UiKit.Model
Imports Xunit

Namespace Companion.Tests

    ''' <summary>FMSWIN-0986: public new-operation editor prefill and canonical folder resolution on ScheduledKitSession.</summary>
    Public Class ScheduledKitPublicPrefillTests

        <Fact>
        Public Sub PublicSurface_ExposesEditNewOperationAndCanonicalFolder()
            Dim editMethod As MethodInfo = GetType(ScheduledKitSession).GetMethod(
                "EditNewOperationAsync", BindingFlags.Public Or BindingFlags.Instance)
            Assert.NotNull(editMethod)
            Assert.Equal(GetType(Task), editMethod.ReturnType)
            Dim editParams As ParameterInfo() = editMethod.GetParameters()
            Assert.Equal(2, editParams.Length)
            Assert.Equal(GetType(IPageSession), editParams(0).ParameterType)
            Assert.Equal(GetType(String), editParams(1).ParameterType)
            Assert.True(editParams(1).IsOptional)

            Dim canonicalMethod As MethodInfo = GetType(ScheduledKitSession).GetMethod(
                "CanonicalFolder", BindingFlags.Public Or BindingFlags.Static)
            Assert.NotNull(canonicalMethod)
            Assert.Equal(GetType(String), canonicalMethod.ReturnType)
            Dim canonicalParams As ParameterInfo() = canonicalMethod.GetParameters()
            Assert.Equal(2, canonicalParams.Length)
            Assert.Equal(GetType(String), canonicalParams(0).ParameterType)
            Assert.Equal(GetType(String), canonicalParams(1).ParameterType)
            Assert.True(canonicalParams(1).IsOptional)
        End Sub

        <Fact>
        Public Sub CanonicalFolder_AcceptsDriveUncAndTrimmedRoot()
            Assert.Equal("C:\Photos", ScheduledKitSession.CanonicalFolder("  C:\Photos\  "))
            Assert.Equal("E:\", ScheduledKitSession.CanonicalFolder("E:\"))
            Assert.Equal("E:\", ScheduledKitSession.CanonicalFolder("E:"""))
            Assert.Equal("\\server\share\sub", ScheduledKitSession.CanonicalFolder("\\server\share\sub\"))
        End Sub

        <Fact>
        Public Sub CanonicalFolder_ResolvesRelativeAgainstWorkingDir()
            Assert.Equal("C:\Work\Media\Inbox", ScheduledKitSession.CanonicalFolder("Media\Inbox", "C:\Work"))
            Assert.Equal("C:\Other", ScheduledKitSession.CanonicalFolder("..\Other", "C:\Work"))
            Assert.Equal("", ScheduledKitSession.CanonicalFolder("Media\Inbox"))
            Assert.Equal("", ScheduledKitSession.CanonicalFolder("Media\Inbox", "relative\base"))
        End Sub

        <Fact>
        Public Sub CanonicalFolder_RefusesInvalidSpellings()
            Assert.Equal("", ScheduledKitSession.CanonicalFolder(Nothing))
            Assert.Equal("", ScheduledKitSession.CanonicalFolder("   "))
            Assert.Equal("", ScheduledKitSession.CanonicalFolder("\\?\C:\Photos"))
            Assert.Equal("", ScheduledKitSession.CanonicalFolder("\\.\C:\Photos"))
            Assert.Equal("", ScheduledKitSession.CanonicalFolder("C:\Photos\*"))
            Assert.Equal("", ScheduledKitSession.CanonicalFolder("C:\Photos\..\Other"))
            Assert.Equal("", ScheduledKitSession.CanonicalFolder("\\server"))
        End Sub

    End Class

End Namespace
#End If
