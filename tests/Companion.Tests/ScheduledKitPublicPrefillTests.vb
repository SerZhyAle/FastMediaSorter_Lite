#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System.Linq
Imports System.Reflection
Imports System.Threading.Tasks
Imports Microsoft.VisualBasic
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

    ''' <summary>FMSWIN-1147: public feature-switch alignment on ScheduledKitSession and journal/editor string rows.</summary>
    <Collection(ScheduledCollection.Name)>
    Public Class ScheduledKitFeatureSwitchTests

        Private NotInheritable Class SchedulingTestHost
            Inherits DefaultScheduledKitHost

            Private ReadOnly _settingsApp As String

            Friend Sub New(settingsApp As String)
                _settingsApp = settingsApp
            End Sub

            Public Overrides ReadOnly Property SettingsApplication As String
                Get
                    Return _settingsApp
                End Get
            End Property

            Public Overrides ReadOnly Property UiLanguage As String
                Get
                    Return "en"
                End Get
            End Property

            Public Overrides Function FeatureOffered(feature As String) As Boolean
                Return String.Equals(feature, "scheduled", StringComparison.OrdinalIgnoreCase)
            End Function
        End Class

        <Fact>
        Public Sub PublicSurface_ExposesFeatureSwitchProperties()
            Dim featureProp As PropertyInfo = GetType(ScheduledKitSession).GetProperty(
                "FeatureEnabled", BindingFlags.Public Or BindingFlags.Instance)
            Assert.NotNull(featureProp)
            Assert.Equal(GetType(Boolean), featureProp.PropertyType)
            Assert.True(featureProp.CanRead AndAlso featureProp.CanWrite)

            Dim readProp As PropertyInfo = GetType(ScheduledKitSession).GetProperty(
                "ReadFeatureEnabled", BindingFlags.Public Or BindingFlags.Instance)
            Assert.NotNull(readProp)
            Assert.Equal(GetType(Func(Of Boolean)), readProp.PropertyType)
            Assert.True(readProp.CanRead AndAlso readProp.CanWrite)

            Dim writeProp As PropertyInfo = GetType(ScheduledKitSession).GetProperty(
                "WriteFeatureEnabled", BindingFlags.Public Or BindingFlags.Instance)
            Assert.NotNull(writeProp)
            Assert.Equal(GetType(Action(Of Boolean)), writeProp.PropertyType)
            Assert.True(writeProp.CanRead AndAlso writeProp.CanWrite)
        End Sub

        <Fact>
        Public Sub FeatureSwitchOverride_AlignsManagerPageWhenListIsEmpty()
            Dim scratchApp As String = "FmsSchedSwitchTest_" & Guid.NewGuid().ToString("N")
            Dim previousHost As IScheduledKitHost = ScheduledKitHost.Current
            ScheduledKitHost.Install(New SchedulingTestHost(scratchApp))
            Try
                Using tree As New ScratchTree(), session As New ScheduledKitSession(tree.Dir("store"))
                    ScheduledSettings.FollowList(0)
                    Assert.False(session.FeatureEnabled)

                    Dim hostWorkerOn As Boolean = True
                    session.ReadFeatureEnabled = Function() hostWorkerOn
                    session.WriteFeatureEnabled = Sub(value)
                                                      hostWorkerOn = value
                                                      session.FeatureEnabled = value
                                                  End Sub

                    Dim spec As WindowSpec = session.ManagerWindow()
                    Dim node As PageNode = DirectCast(spec.Tree.Invoke().Sections.SelectMany(Function(s) s.Entries).Single(), PageNode)
                    Dim page As ListPage = DirectCast(node.Content.Invoke(), ListPage)
                    Dim head As SettingGroup = page.Above.Single(Function(g) g.Id = "operations")
                    Dim feature As BoolSetting = DirectCast(head.Rows.Single(Function(r) r.Id = "managerSchedFeature"), BoolSetting)

                    Assert.True(feature.Read.Invoke())
                    Assert.StartsWith("on", head.Summary.Invoke(), StringComparison.OrdinalIgnoreCase)
                    Assert.Null(head.OpenWhen.Invoke())

                    feature.Write.Invoke(False)
                    Assert.False(hostWorkerOn)
                    Assert.False(session.FeatureEnabled)
                    Assert.False(feature.Read.Invoke())
                    Assert.StartsWith("off", head.Summary.Invoke(), StringComparison.OrdinalIgnoreCase)
                    Assert.True(head.OpenWhen.Invoke())
                End Using
            Finally
                ScheduledKitHost.Install(previousHost)
                Try : Interaction.DeleteSetting(scratchApp) : Catch : End Try
            End Try
        End Sub

        <Fact>
        Public Sub SharedStrings_LocalizeBrowseAndJournalTrigger()
            Assert.Equal("Browse..", ScheduledKitStrings.Lookup("Обзор..", "en"))
            Assert.Equal("Trigger", ScheduledKitStrings.Lookup("Запуск", "en"))
        End Sub

    End Class

End Namespace
#End If
