Imports System.Threading.Tasks
Imports System.Windows
Imports System.Windows.Controls
Imports System.Windows.Media
Imports Sza.UiKit.Host
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows

Namespace Shell

    Friend NotInheritable Class PageHeader
        Inherits Control

        Private _page As PageNode
        Private _content As PageContent
        Private _body As IPageBody
        Private _session As PageSession
        Private _host As IKitHost
        Private _window As WindowSpec
        Private _helpButton As Button
        Private _pairExpandCaption As String
        Private _pairCollapseCaption As String

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(PageHeader),
                                                     New FrameworkPropertyMetadata(GetType(PageHeader)))
            FocusableProperty.OverrideMetadata(GetType(PageHeader), New FrameworkPropertyMetadata(False))
            IsTabStopProperty.OverrideMetadata(GetType(PageHeader), New FrameworkPropertyMetadata(False))
        End Sub

        Private Shared ReadOnly GlyphPropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(Glyph), GetType(String), GetType(PageHeader), New FrameworkPropertyMetadata(Nothing))
        Public Shared ReadOnly GlyphProperty As DependencyProperty = GlyphPropertyKey.DependencyProperty

        Private Shared ReadOnly GlyphInkPropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(GlyphInk), GetType(Brush), GetType(PageHeader), New FrameworkPropertyMetadata(Nothing))
        Public Shared ReadOnly GlyphInkProperty As DependencyProperty = GlyphInkPropertyKey.DependencyProperty

        Private Shared ReadOnly TitlePropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(Title), GetType(String), GetType(PageHeader), New FrameworkPropertyMetadata(Nothing))
        Public Shared ReadOnly TitleProperty As DependencyProperty = TitlePropertyKey.DependencyProperty

        Private Shared ReadOnly PurposePropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(Purpose), GetType(String), GetType(PageHeader), New FrameworkPropertyMetadata(Nothing))
        Public Shared ReadOnly PurposeProperty As DependencyProperty = PurposePropertyKey.DependencyProperty

        Private Shared ReadOnly PurposeBelowPropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(PurposeBelow), GetType(Boolean), GetType(PageHeader), New FrameworkPropertyMetadata(False))
        Public Shared ReadOnly PurposeBelowProperty As DependencyProperty = PurposeBelowPropertyKey.DependencyProperty

        Private Shared ReadOnly AsOfTextPropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(AsOfText), GetType(String), GetType(PageHeader), New FrameworkPropertyMetadata(Nothing))
        Public Shared ReadOnly AsOfTextProperty As DependencyProperty = AsOfTextPropertyKey.DependencyProperty

        Private Shared ReadOnly ToolsPropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(Tools), GetType(Object), GetType(PageHeader), New FrameworkPropertyMetadata(Nothing))
        Public Shared ReadOnly ToolsProperty As DependencyProperty = ToolsPropertyKey.DependencyProperty

        Private Shared ReadOnly CommandBarPropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(CommandBar), GetType(Object), GetType(PageHeader), New FrameworkPropertyMetadata(Nothing))
        Public Shared ReadOnly CommandBarProperty As DependencyProperty = CommandBarPropertyKey.DependencyProperty

        Private Shared ReadOnly PairBarPropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(PairBar), GetType(Object), GetType(PageHeader), New FrameworkPropertyMetadata(Nothing))
        Public Shared ReadOnly PairBarProperty As DependencyProperty = PairBarPropertyKey.DependencyProperty

        Private Shared ReadOnly HasHelpPropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(HasHelp), GetType(Boolean), GetType(PageHeader), New FrameworkPropertyMetadata(False))
        Public Shared ReadOnly HasHelpProperty As DependencyProperty = HasHelpPropertyKey.DependencyProperty

        Private Shared ReadOnly HelpTipPropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(HelpTip), GetType(String), GetType(PageHeader), New FrameworkPropertyMetadata(Nothing))
        Public Shared ReadOnly HelpTipProperty As DependencyProperty = HelpTipPropertyKey.DependencyProperty

        Private Shared ReadOnly HelpNamePropertyKey As DependencyPropertyKey = DependencyProperty.RegisterReadOnly(
            NameOf(HelpName), GetType(String), GetType(PageHeader), New FrameworkPropertyMetadata(Nothing))
        Public Shared ReadOnly HelpNameProperty As DependencyProperty = HelpNamePropertyKey.DependencyProperty

        Public ReadOnly Property Glyph As String
            Get
                Return DirectCast(GetValue(GlyphProperty), String)
            End Get
        End Property

        Public ReadOnly Property GlyphInk As Brush
            Get
                Return DirectCast(GetValue(GlyphInkProperty), Brush)
            End Get
        End Property

        Public ReadOnly Property Title As String
            Get
                Return DirectCast(GetValue(TitleProperty), String)
            End Get
        End Property

        Public ReadOnly Property Purpose As String
            Get
                Return DirectCast(GetValue(PurposeProperty), String)
            End Get
        End Property

        Public ReadOnly Property PurposeBelow As Boolean
            Get
                Return CBool(GetValue(PurposeBelowProperty))
            End Get
        End Property

        Public ReadOnly Property AsOfText As String
            Get
                Return DirectCast(GetValue(AsOfTextProperty), String)
            End Get
        End Property

        ''' <summary>The bar line a page body handed to the header (Rows.IHeaderToolsBody).</summary>
        Public ReadOnly Property Tools As Object
            Get
                Return GetValue(ToolsProperty)
            End Get
        End Property

        Public ReadOnly Property CommandBar As Object
            Get
                Return GetValue(CommandBarProperty)
            End Get
        End Property

        Public ReadOnly Property PairBar As Object
            Get
                Return GetValue(PairBarProperty)
            End Get
        End Property

        Public ReadOnly Property HasHelp As Boolean
            Get
                Return CBool(GetValue(HasHelpProperty))
            End Get
        End Property

        Public ReadOnly Property HelpTip As String
            Get
                Return DirectCast(GetValue(HelpTipProperty), String)
            End Get
        End Property

        Public ReadOnly Property HelpName As String
            Get
                Return DirectCast(GetValue(HelpNameProperty), String)
            End Get
        End Property

        Friend ReadOnly Property CanExpandAll As Boolean
            Get
                Return _body IsNot Nothing AndAlso _body.HasCollapsibleGroups AndAlso Not _body.AllExpanded
            End Get
        End Property

        Friend ReadOnly Property CanCollapseAll As Boolean
            Get
                Return _body IsNot Nothing AndAlso _body.HasCollapsibleGroups AndAlso Not _body.AllCollapsed
            End Get
        End Property

        Friend Sub SetPage(page As PageNode, content As PageContent, body As IPageBody,
                           session As PageSession, host As IKitHost, window As WindowSpec)
            _page = page
            _content = content
            _body = body
            _session = session
            _host = host
            _window = window

            If page Is Nothing OrElse host Is Nothing OrElse window Is Nothing Then
                Clear()
                Return
            End If

            SetValue(GlyphPropertyKey, page.Glyph)
            SetValue(TitlePropertyKey, ShellRules.PlainCaption(page.Caption))
            SetValue(PurposePropertyKey, page.Purpose)

            SetValue(HasHelpPropertyKey, host.HelpExists(HelpRoute.PageHelpId(host, window, page), Nothing))
            SetValue(HelpTipPropertyKey, If(host.Strings IsNot Nothing, host.Strings.PageHelpTip, Nothing))
            SetValue(HelpNamePropertyKey, If(host.Strings IsNot Nothing, host.Strings.Help, Nothing))
            SetValue(ToolsPropertyKey, TryCast(body, IHeaderToolsBody)?.TakeHeaderTools())

            Dim barCommands As KitCommand() = PageResetController.CommandsOf(content, host)
            If barCommands.Length > 0 Then
                Dim ctxFactory As Func(Of CommandContext) = If(session IsNot Nothing, AddressOf session.NewContext, Function() New CommandContext(Nothing, Nothing, Nothing))
                SetValue(CommandBarPropertyKey, New ShellCommandHost(barCommands, ctxFactory))
            Else
                SetValue(CommandBarPropertyKey, Nothing)
            End If

            SetValue(PairBarPropertyKey, Nothing)
            _pairExpandCaption = Nothing
            _pairCollapseCaption = Nothing

            RefreshState()
            UpdatePurposeWrap(ActualWidth)
        End Sub

        Friend Sub Clear()
            _page = Nothing
            _content = Nothing
            _body = Nothing
            _session = Nothing
            SetValue(GlyphPropertyKey, Nothing)
            SetValue(GlyphInkPropertyKey, Nothing)
            SetValue(TitlePropertyKey, Nothing)
            SetValue(PurposePropertyKey, Nothing)
            SetValue(PurposeBelowPropertyKey, False)
            SetValue(AsOfTextPropertyKey, Nothing)
            SetValue(ToolsPropertyKey, Nothing)
            SetValue(CommandBarPropertyKey, Nothing)
            SetValue(PairBarPropertyKey, Nothing)
            _pairExpandCaption = Nothing
            _pairCollapseCaption = Nothing
            SetValue(HasHelpPropertyKey, False)
        End Sub

        Friend Sub RefreshState()
            If _page Is Nothing OrElse _host Is Nothing Then Return

            SetValue(GlyphInkPropertyKey, ResolveInk(_page, _host))

            If _content IsNot Nothing AndAlso _content.AsOf IsNot Nothing Then
                Dim dt As DateTime? = _content.AsOf.Invoke()
                If dt.HasValue Then
                    ' The regional format, like every other time the programs show: the interface language would
                    ' turn this one clock 12-hour in Arabic beside 24-hour times on the same page.
                    SetValue(AsOfTextPropertyKey, dt.Value.ToString("t", Globalization.CultureInfo.CurrentCulture))
                Else
                    SetValue(AsOfTextPropertyKey, Nothing)
                End If
            Else
                SetValue(AsOfTextPropertyKey, Nothing)
            End If

            Dim cmdHost As ShellCommandHost = TryCast(CommandBar, ShellCommandHost)
            If cmdHost IsNot Nothing Then cmdHost.RefreshEnabled()

            If _body IsNot Nothing AndAlso _body.HasCollapsibleGroups Then
                Dim strings As IKitStrings = _host.Strings
                Dim expandCaption As String = If(strings IsNot Nothing, strings.ExpandAll, "ExpandAll")
                Dim collapseCaption As String = If(strings IsNot Nothing, strings.CollapseAll, "CollapseAll")
                Dim pairHost As ShellCommandHost = TryCast(PairBar, ShellCommandHost)
                If pairHost Is Nothing OrElse
                   Not String.Equals(_pairExpandCaption, expandCaption, StringComparison.Ordinal) OrElse
                   Not String.Equals(_pairCollapseCaption, collapseCaption, StringComparison.Ordinal) Then
                    Dim expandCmd As New KitCommand("@expand-all", expandCaption,
                                                    Function(ctx)
                                                        ExpandAll()
                                                        Return Task.CompletedTask
                                                    End Function) With {
                        .Glyph = "nav.expand",
                        .CanRun = Function(ctx) _body IsNot Nothing AndAlso Not _body.AllExpanded
                    }
                    Dim collapseCmd As New KitCommand("@collapse-all", collapseCaption,
                                                      Function(ctx)
                                                          CollapseAll()
                                                          Return Task.CompletedTask
                                                      End Function) With {
                        .Glyph = "nav.collapse",
                        .CanRun = Function(ctx) _body IsNot Nothing AndAlso Not _body.AllCollapsed
                    }
                    Dim ctxFactory As Func(Of CommandContext) = If(_session IsNot Nothing, AddressOf _session.NewContext, Function() New CommandContext(Nothing, Nothing, Nothing))
                    ' Glyph-only: the two captions took the width the title and purpose need.
                    pairHost = New ShellCommandHost(New KitCommand() {expandCmd, collapseCmd}, ctxFactory,
                                                    glyphOnly:=True)
                    _pairExpandCaption = expandCaption
                    _pairCollapseCaption = collapseCaption
                    SetValue(PairBarPropertyKey, pairHost)
                Else
                    pairHost.RefreshEnabled()
                End If
            Else
                _pairExpandCaption = Nothing
                _pairCollapseCaption = Nothing
                SetValue(PairBarPropertyKey, Nothing)
            End If

            UpdatePurposeWrap(ActualWidth)
        End Sub

        Friend Sub ExpandAll()
            If _body Is Nothing Then Return
            _body.SetAllGroups(True)
            RefreshState()
        End Sub

        Friend Sub CollapseAll()
            If _body Is Nothing Then Return
            _body.SetAllGroups(False)
            RefreshState()
        End Sub

        Friend Sub OpenHelp(focused As DependencyObject)
            If _host Is Nothing OrElse _window Is Nothing OrElse _page Is Nothing Then Return
            HelpRoute.Open(_host, _window, _page, focused)
        End Sub

        Public Overrides Sub OnApplyTemplate()
            MyBase.OnApplyTemplate()
            If _helpButton IsNot Nothing Then
                RemoveHandler _helpButton.Click, AddressOf OnHelpButtonClick
            End If
            _helpButton = TryCast(GetTemplateChild("PART_Help"), Button)
            If _helpButton IsNot Nothing Then
                AddHandler _helpButton.Click, AddressOf OnHelpButtonClick
            End If
        End Sub

        Protected Overrides Sub OnRenderSizeChanged(sizeInfo As SizeChangedInfo)
            MyBase.OnRenderSizeChanged(sizeInfo)
            UpdatePurposeWrap(sizeInfo.NewSize.Width)
        End Sub

        Private Sub OnHelpButtonClick(sender As Object, e As RoutedEventArgs)
            OpenHelp(Nothing)
        End Sub

        Private Function ResolveInk(page As PageNode, host As IKitHost) As Brush
            If host.IsHighContrast Then
                Return ResolveBrush("Theme.TextPrimary", Brushes.White)
            End If
            If Not String.IsNullOrEmpty(page.IdentityInk) Then
                Dim custom As Color? = host.IdentityInk(page.IdentityInk)
                If custom.HasValue Then
                    Dim brush As New SolidColorBrush(custom.Value)
                    brush.Freeze()
                    Return brush
                End If
            End If
            Return ResolveBrush("Theme.AccentRing", Brushes.SteelBlue)
        End Function

        Private Function ResolveBrush(key As String, fallback As Brush) As Brush
            Dim res As Object = TryFindResource(key)
            Dim b As Brush = TryCast(res, Brush)
            If b IsNot Nothing Then Return b
            If Application.Current IsNot Nothing Then
                b = TryCast(Application.Current.TryFindResource(key), Brush)
                If b IsNot Nothing Then Return b
            End If
            If _host IsNot Nothing Then
                Dim pal As KitPalette = _host.Palette()
                If pal IsNot Nothing Then
                    Dim role As String = If(key.StartsWith("Theme.", StringComparison.Ordinal), key.Substring(6), key)
                    Try
                        Dim sb As New SolidColorBrush(pal.ColorOf(role))
                        sb.Freeze()
                        Return sb
                    Catch
                    End Try
                End If
            End If
            Return fallback
        End Function

        Private Sub UpdatePurposeWrap(totalWidth As Double)
            If String.IsNullOrEmpty(Purpose) Then
                SetValue(PurposeBelowPropertyKey, False)
                Return
            End If
            If totalWidth <= 0.0 OrElse _host Is Nothing Then Return

            Dim m As KitMetrics = _host.Metrics()
            Dim wrapMin As Double = m.PurposeWrap
            Dim titleWidth As Double = MeasureTitleWidth(Title, m)
            Dim endWidth As Double = MeasureOptionalWidth(TryCast(Tools, FrameworkElement)) +
                                     MeasureOptionalWidth(TryCast(CommandBar, FrameworkElement)) +
                                     MeasureOptionalWidth(TryCast(PairBar, FrameworkElement)) +
                                     If(HasHelp, m.ControlHeight + m.Gap, 0.0)
            Dim fixedWidth As Double = (2.0 * m.Gutter) + m.HeaderGlyph + (3.0 * m.Gap) + titleWidth + endWidth
            Dim remaining As Double = totalWidth - fixedWidth
            SetValue(PurposeBelowPropertyKey, remaining < wrapMin)
        End Sub

        Private Function MeasureTitleWidth(text As String, m As KitMetrics) As Double
            If String.IsNullOrEmpty(text) Then Return 0.0
            Dim tb As New TextBlock With {
                .Text = text,
                .FontSize = m.TitleText,
                .FontWeight = FontWeights.SemiBold
            }
            If FontFamily IsNot Nothing Then tb.FontFamily = FontFamily
            tb.Measure(New Size(Double.PositiveInfinity, Double.PositiveInfinity))
            Return tb.DesiredSize.Width
        End Function

        Private Shared Function MeasureOptionalWidth(el As FrameworkElement) As Double
            If el Is Nothing Then Return 0.0
            If el.ActualWidth > 0.0 Then Return el.ActualWidth
            el.Measure(New Size(Double.PositiveInfinity, Double.PositiveInfinity))
            Return el.DesiredSize.Width
        End Function

    End Class

End Namespace
