Option Strict On

Imports System.Reflection
Imports System.Windows
Imports Sza.UiKit.Host
Imports Sza.UiKit.Theme
Imports Xunit

<Trait("Kind", "UiKit")>
Public NotInheritable Class RowTokenFacts

    <Theory>
    <InlineData("RowMaxWidth", 832.0)>
    <InlineData("EditorMaxWidth", 240.0)>
    <InlineData("PathMaxWidth", 420.0)>
    <InlineData("NumberWidth", 72.0)>
    <InlineData("SpinWidth", 16.0)>
    <InlineData("KeyBoxMinWidth", 160.0)>
    <InlineData("KeyCapHeight", 18.0)>
    <InlineData("KeyCapMinWidth", 18.0)>
    <InlineData("RowIndent", 22.0)>
    <InlineData("MultiLineMinHeight", 56.0)>
    <InlineData("GroupGutter", 12.0)>
    <InlineData("FlowColumnEditors", 520.0)>
    <InlineData("FlowColumnChecks", 300.0)>
    <InlineData("FlowGap", 24.0)>
    <InlineData("ShortEditorMax", 160.0)>
    Public Sub Row_tokens_scale_and_publish(tokenName As String, expectedAt1 As Double)
        Dim prop As PropertyInfo = GetType(KitMetrics).GetProperty(tokenName, BindingFlags.Public Or BindingFlags.Instance)
        Assert.NotNull(prop)

        Dim m1 As KitMetrics = KitMetrics.ForProfile(KitProfile.Compact, 1.0)
        Assert.Equal(expectedAt1, CDbl(prop.GetValue(m1)))

        Dim m175 As KitMetrics = KitMetrics.ForProfile(KitProfile.Compact, 1.75)
        Assert.Equal(expectedAt1 * 1.75, CDbl(prop.GetValue(m175)))

        Dim dict As ResourceDictionary = MetricResources.Build(m1)
        Dim key As String = MetricResources.Key(tokenName)
        Assert.True(dict.Contains(key), "Missing metric key " & key)
        Assert.Equal(expectedAt1, CDbl(dict(key)))
    End Sub

End Class
