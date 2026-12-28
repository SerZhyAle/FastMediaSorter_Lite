Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Controls
Imports System.Windows.Input
Imports System.Windows.Media
Imports Sza.UiKit.Model
Imports Sza.UiKit.Rows

Namespace About

    ''' <summary>Ready, product-neutral ABOUT-PAGE 1.1 WPF view driven by <see cref="KitAboutModel"/>.
    ''' Places the author block above updates, links, credits, and companion mentions; reads PRODUCT-IDENTITY
    ''' metadata and assembly version data; uses only Theme.* and Metric.* resources; performs zero network
    ''' or file I/O and delegates all link opening to the host.</summary>
    Public NotInheritable Class KitAboutView
        Inherits UserControl

        Public Shared ReadOnly ModelProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Model), GetType(KitAboutModel), GetType(KitAboutView),
                                        New FrameworkPropertyMetadata(Nothing, AddressOf OnModelChanged))

        Private ReadOnly _scroll As ScrollViewer
        Private ReadOnly _content As StackPanel

        Public Sub New()
            Me.New(Nothing)
        End Sub

        Public Sub New(model As KitAboutModel)
            AutomationProperties.SetAutomationId(Me, "about.root")
            SetResourceReference(BackgroundProperty, "Theme.SurfaceWindow")
            SetResourceReference(ForegroundProperty, "Theme.TextPrimary")
            SetResourceReference(FontSizeProperty, "Metric.Text")

            _content = New StackPanel With {
                .Orientation = Orientation.Vertical
            }
            KeyboardNavigation.SetTabNavigation(_content, KeyboardNavigationMode.Continue)

            _scroll = New ScrollViewer With {
                .Focusable = False,
                .IsTabStop = False,
                .HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                .VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                .Content = _content
            }
            Content = _scroll

            If model IsNot Nothing Then
                Me.Model = model
            Else
                Rebuild()
            End If
        End Sub

        Public Property Model As KitAboutModel
            Get
                Return TryCast(GetValue(ModelProperty), KitAboutModel)
            End Get
            Set(value As KitAboutModel)
                SetValue(ModelProperty, value)
            End Set
        End Property

        ''' <summary>Wraps this view in a kit <see cref="CustomPage"/> for shell hosting.</summary>
        Public Shared Function CreateCustomPage(model As KitAboutModel) As CustomPage
            Return New CustomPage With {
                .Create = Function(session) New KitAboutView(model)
            }
        End Function

        ''' <summary>Creates a <see cref="PageNode"/> presenting this About view inside a <see cref="Model.NavTree"/>.</summary>
        Public Shared Function CreatePage(model As KitAboutModel,
                                          Optional pageId As String = "about",
                                          Optional helpId As String = Nothing,
                                          Optional glyph As String = "app.info",
                                          Optional purpose As String = Nothing) As PageNode
            Dim labels As KitAboutLabels = If(model IsNot Nothing, model.EffectiveLabels(), New KitAboutLabels())
            Return New PageNode(pageId, labels.About, glyph) With {
                .Purpose = If(purpose, labels.About),
                .HelpId = helpId,
                .Content = Function() CreateCustomPage(model)
            }
        End Function

        Private Shared Sub OnModelChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Dim view As KitAboutView = TryCast(d, KitAboutView)
            If view IsNot Nothing Then view.Rebuild()
        End Sub

        Private Sub Rebuild()
            _content.Children.Clear()

            Dim model As KitAboutModel = Me.Model
            If model Is Nothing Then Return

            Dim gutter As Double = ReadMetric("Metric.Gutter", 12.0)
            Dim gap As Double = ReadMetric("Metric.Gap", 8.0)
            Dim groupGap As Double = ReadMetric("Metric.GroupGap", 4.0)
            _content.Margin = New Thickness(gutter)

            Dim labels As KitAboutLabels = model.EffectiveLabels()
            Dim productName As String = model.EffectiveProductName()
            Dim version As String = model.EffectiveVersion()

            ' 1. Header: optional logo + product name + optional description.
            Dim headerElement As FrameworkElement = BuildHeader(model, productName, gap, groupGap)
            If headerElement IsNot Nothing Then
                headerElement.Margin = New Thickness(0, 0, 0, gap)
                _content.Children.Add(headerElement)
            End If

            ' 2. Running version (LTR selectable read-only box).
            If Not String.IsNullOrEmpty(version) Then
                Dim verSection As StackPanel = CreateLabeledBlock(labels.Version, "about.version")
                Dim verBox As TextBox = CreateReadOnlyValueBox(version, leftToRight:=True, automationId:="about.version.value")
                AutomationProperties.SetName(verBox, labels.Version)
                verSection.Children.Add(verBox)
                verSection.Margin = New Thickness(0, 0, 0, gap)
                _content.Children.Add(verSection)
            End If

            ' 3. Author block (ABOUT-PAGE rule 3: always above updates, links, credits, and related items).
            Dim authorSection As FrameworkElement = BuildAuthorBlock(model, labels, gap, groupGap)
            If authorSection IsNot Nothing Then
                authorSection.Margin = New Thickness(0, 0, 0, gap)
                _content.Children.Add(authorSection)
            End If

            ' 4. Optional updates note.
            If Not String.IsNullOrWhiteSpace(model.UpdatesNote) Then
                Dim updatesSection As StackPanel = CreateLabeledBlock(labels.Updates, "about.updates")
                Dim updatesText As New TextBlock With {
                    .Text = model.UpdatesNote,
                    .TextWrapping = TextWrapping.Wrap
                }
                updatesText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                updatesSection.Children.Add(updatesText)
                updatesSection.Margin = New Thickness(0, 0, 0, gap)
                _content.Children.Add(updatesSection)
            End If

            ' 5. Links (product's own page, help links, resource links; dead links omitted per rule 2).
            Dim linksSection As FrameworkElement = BuildLinksSection(model, labels, gap, groupGap)
            If linksSection IsNot Nothing Then
                linksSection.Margin = New Thickness(0, 0, 0, gap)
                _content.Children.Add(linksSection)
            End If

            ' 6. Optional credits / third-party attribution.
            Dim creditsSection As FrameworkElement = BuildCreditsSection(model, labels, gap, groupGap)
            If creditsSection IsNot Nothing Then
                creditsSection.Margin = New Thickness(0, 0, 0, gap)
                _content.Children.Add(creditsSection)
            End If

            ' 7. Optional companions / related mentions (ABOUT-PAGE rule 7: text-only when linkless).
            Dim companionsSection As FrameworkElement = BuildCompanionsSection(model, labels, gap, groupGap)
            If companionsSection IsNot Nothing Then
                companionsSection.Margin = New Thickness(0, 0, 0, gap)
                _content.Children.Add(companionsSection)
            End If

            ' 8. Optional host extension slot.
            If model.ExtraContent IsNot Nothing Then
                Dim extraEl As FrameworkElement = model.ExtraContent.Invoke()
                If extraEl IsNot Nothing Then
                    Dim extraSection As New StackPanel With {.Orientation = Orientation.Vertical}
                    AutomationProperties.SetAutomationId(extraSection, "about.extra")
                    If Not String.IsNullOrWhiteSpace(model.ExtraContentTitle) Then
                        extraSection.Children.Add(CreateSectionHeading(model.ExtraContentTitle, groupGap))
                    End If
                    extraSection.Children.Add(extraEl)
                    _content.Children.Add(extraSection)
                End If
            End If
        End Sub

        Private Function BuildHeader(model As KitAboutModel, productName As String,
                                     gap As Double, groupGap As Double) As FrameworkElement
            Dim logoSource As ImageSource = model.EffectiveLogo()
            Dim hasName As Boolean = Not String.IsNullOrEmpty(productName)
            Dim hasDesc As Boolean = Not String.IsNullOrWhiteSpace(model.Description)
            If logoSource Is Nothing AndAlso Not hasName AndAlso Not hasDesc Then Return Nothing

            Dim header As New Grid()
            Dim textCol As Integer = 0
            If logoSource IsNot Nothing Then
                header.ColumnDefinitions.Add(New ColumnDefinition With {.Width = GridLength.Auto})
                header.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
                Dim iconEdge As Double = ReadMetric("Metric.HeaderGlyph", 20.0) * 2.0
                Dim img As New Image With {
                    .Source = logoSource,
                    .Width = iconEdge,
                    .Height = iconEdge,
                    .Stretch = Stretch.Uniform,
                    .FlowDirection = FlowDirection.LeftToRight,
                    .VerticalAlignment = VerticalAlignment.Top,
                    .Margin = New Thickness(0, 0, gap, 0)
                }
                AutomationProperties.SetAutomationId(img, "about.logo")
                ' PRODUCT-IDENTITY rule 11: empty alt beside the product name; full name when standalone.
                AutomationProperties.SetName(img, If(hasName, "", productName))
                Grid.SetColumn(img, 0)
                header.Children.Add(img)
                textCol = 1
            Else
                header.ColumnDefinitions.Add(New ColumnDefinition With {.Width = New GridLength(1, GridUnitType.Star)})
            End If

            Dim textStack As New StackPanel With {.Orientation = Orientation.Vertical, .VerticalAlignment = VerticalAlignment.Center}
            If hasName Then
                Dim nameTb As New TextBlock With {
                    .Text = productName,
                    .FontWeight = FontWeights.SemiBold,
                    .TextWrapping = TextWrapping.Wrap
                }
                nameTb.SetResourceReference(TextBlock.FontSizeProperty, "Metric.TitleText")
                nameTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
                AutomationProperties.SetAutomationId(nameTb, "about.product-name")
                textStack.Children.Add(nameTb)
            End If
            If hasDesc Then
                Dim descTb As New TextBlock With {
                    .Text = model.Description,
                    .TextWrapping = TextWrapping.Wrap,
                    .Margin = If(hasName, New Thickness(0, groupGap, 0, 0), New Thickness(0))
                }
                descTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                AutomationProperties.SetAutomationId(descTb, "about.description")
                textStack.Children.Add(descTb)
            End If
            Grid.SetColumn(textStack, textCol)
            header.Children.Add(textStack)
            Return header
        End Function

        Private Function BuildAuthorBlock(model As KitAboutModel, labels As KitAboutLabels,
                                          gap As Double, groupGap As Double) As FrameworkElement
            Dim hasName As Boolean = Not String.IsNullOrWhiteSpace(model.AuthorName)
            Dim trimmedUrl As String = If(model.AuthorUrl, "").Trim()
            Dim hasUrl As Boolean = trimmedUrl.Length > 0
            If Not hasName AndAlso Not hasUrl Then Return Nothing

            Dim heading As String = If(String.IsNullOrWhiteSpace(model.AuthorLabel), labels.Author, model.AuthorLabel)
            Dim section As StackPanel = CreateLabeledBlock(heading, "about.author")

            Dim row As New WrapPanel With {.Orientation = Orientation.Horizontal}
            If hasName Then
                Dim nameTb As New TextBlock With {
                    .Text = model.AuthorName,
                    .FlowDirection = FlowDirection.LeftToRight,
                    .TextWrapping = TextWrapping.Wrap,
                    .VerticalAlignment = VerticalAlignment.Center,
                    .Margin = If(hasUrl, New Thickness(0, 0, gap, 0), New Thickness(0))
                }
                nameTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
                AutomationProperties.SetAutomationId(nameTb, "about.author-name")
                row.Children.Add(nameTb)
            End If

            If hasUrl Then
                Dim authorLink As New KitAboutLink(trimmedUrl, trimmedUrl, "about.author-url") With {
                    .HelpAnchor = model.AuthorHelpAnchor
                }
                If model.CanOpen(authorLink) Then
                    Dim btn As Button = CreateLinkButton(model, authorLink, leftToRight:=True)
                    AutomationProperties.SetAutomationId(btn, "about.author-url")
                    btn.VerticalAlignment = VerticalAlignment.Center
                    row.Children.Add(btn)
                Else
                    Dim urlBox As TextBox = CreateReadOnlyValueBox(trimmedUrl, leftToRight:=True, automationId:="about.author-url")
                    AutomationProperties.SetName(urlBox, heading)
                    urlBox.VerticalAlignment = VerticalAlignment.Center
                    row.Children.Add(urlBox)
                End If
            End If

            section.Children.Add(row)
            Return section
        End Function

        Private Function BuildLinksSection(model As KitAboutModel, labels As KitAboutLabels,
                                           gap As Double, groupGap As Double) As FrameworkElement
            Dim validLinks As New List(Of KitAboutLink)()
            If model.WebsiteLink IsNot Nothing AndAlso model.WebsiteLink.HasActionOrAddress Then
                validLinks.Add(model.WebsiteLink)
            End If
            If model.HelpLinks IsNot Nothing Then
                For Each link As KitAboutLink In model.HelpLinks
                    If link IsNot Nothing AndAlso link.HasActionOrAddress Then validLinks.Add(link)
                Next
            End If
            If model.Links IsNot Nothing Then
                For Each link As KitAboutLink In model.Links
                    If link IsNot Nothing AndAlso link.HasActionOrAddress Then validLinks.Add(link)
                Next
            End If
            If validLinks.Count = 0 Then Return Nothing

            Dim section As New StackPanel With {.Orientation = Orientation.Vertical}
            AutomationProperties.SetAutomationId(section, "about.links")
            section.Children.Add(CreateSectionHeading(labels.Links, groupGap))

            For Each link As KitAboutLink In validLinks
                Dim item As FrameworkElement = CreateLinkEntry(model, link, groupGap)
                item.Margin = New Thickness(0, 0, 0, groupGap)
                section.Children.Add(item)
            Next
            Return section
        End Function

        Private Function BuildCreditsSection(model As KitAboutModel, labels As KitAboutLabels,
                                             gap As Double, groupGap As Double) As FrameworkElement
            If model.Credits Is Nothing OrElse model.Credits.Count = 0 Then Return Nothing

            Dim section As New StackPanel With {.Orientation = Orientation.Vertical}
            AutomationProperties.SetAutomationId(section, "about.credits")
            section.Children.Add(CreateSectionHeading(labels.Credits, groupGap))

            For Each credit As KitAboutCredit In model.Credits
                If credit Is Nothing Then Continue For
                If String.IsNullOrWhiteSpace(credit.Name) AndAlso String.IsNullOrWhiteSpace(credit.Detail) AndAlso
                   String.IsNullOrWhiteSpace(credit.Address) AndAlso credit.OpenAction Is Nothing Then
                    Continue For
                End If

                Dim entry As New StackPanel With {.Orientation = Orientation.Vertical, .Margin = New Thickness(0, 0, 0, groupGap)}
                If Not String.IsNullOrWhiteSpace(credit.Label) Then
                    Dim lbl As New TextBlock With {.Text = credit.Label, .TextWrapping = TextWrapping.Wrap}
                    lbl.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                    lbl.SetResourceReference(TextBlock.FontSizeProperty, "Metric.TextSmall")
                    entry.Children.Add(lbl)
                End If

                Dim creditLink As KitAboutLink = Nothing
                If Not String.IsNullOrWhiteSpace(credit.Address) OrElse credit.OpenAction IsNot Nothing Then
                    Dim linkLabel As String = If(String.IsNullOrWhiteSpace(credit.Name), credit.Address, credit.Name)
                    creditLink = New KitAboutLink(linkLabel, credit.Address) With {
                        .HelpAnchor = credit.HelpAnchor,
                        .OpenAction = credit.OpenAction
                    }
                End If

                If creditLink IsNot Nothing AndAlso model.CanOpen(creditLink) Then
                    entry.Children.Add(CreateLinkButton(model, creditLink, leftToRight:=False))
                ElseIf Not String.IsNullOrWhiteSpace(credit.Name) Then
                    Dim nameTb As New TextBlock With {.Text = credit.Name, .TextWrapping = TextWrapping.Wrap}
                    nameTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
                    entry.Children.Add(nameTb)
                    If creditLink IsNot Nothing AndAlso creditLink.HasAddress Then
                        entry.Children.Add(CreateReadOnlyValueBox(creditLink.Address, leftToRight:=True))
                    End If
                ElseIf creditLink IsNot Nothing AndAlso creditLink.HasAddress Then
                    entry.Children.Add(CreateReadOnlyValueBox(creditLink.Address, leftToRight:=True))
                End If

                If Not String.IsNullOrWhiteSpace(credit.Detail) Then
                    Dim detailTb As New TextBlock With {.Text = credit.Detail, .TextWrapping = TextWrapping.Wrap}
                    detailTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                    detailTb.SetResourceReference(TextBlock.FontSizeProperty, "Metric.TextSmall")
                    entry.Children.Add(detailTb)
                End If
                section.Children.Add(entry)
            Next

            If section.Children.Count <= 1 Then Return Nothing
            Return section
        End Function

        Private Function BuildCompanionsSection(model As KitAboutModel, labels As KitAboutLabels,
                                                gap As Double, groupGap As Double) As FrameworkElement
            If model.Companions Is Nothing OrElse model.Companions.Count = 0 Then Return Nothing

            Dim section As New StackPanel With {.Orientation = Orientation.Vertical}
            AutomationProperties.SetAutomationId(section, "about.companions")
            section.Children.Add(CreateSectionHeading(labels.Companions, groupGap))

            For Each companion As KitAboutLink In model.Companions
                If companion Is Nothing Then Continue For
                If String.IsNullOrWhiteSpace(companion.Label) AndAlso Not companion.HasAddress Then Continue For

                Dim entry As New StackPanel With {.Orientation = Orientation.Vertical, .Margin = New Thickness(0, 0, 0, groupGap)}
                If companion.HasActionOrAddress AndAlso model.CanOpen(companion) Then
                    entry.Children.Add(CreateLinkButton(model, companion, leftToRight:=False))
                Else
                    Dim text As String = If(String.IsNullOrWhiteSpace(companion.Label), companion.Address, companion.Label)
                    Dim tb As New TextBlock With {.Text = text, .TextWrapping = TextWrapping.Wrap}
                    tb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
                    entry.Children.Add(tb)
                    If companion.HasAddress AndAlso Not String.Equals(companion.Address, text, StringComparison.Ordinal) Then
                        entry.Children.Add(CreateReadOnlyValueBox(companion.Address, leftToRight:=True))
                    End If
                End If
                If Not String.IsNullOrWhiteSpace(companion.Description) Then
                    Dim descTb As New TextBlock With {.Text = companion.Description, .TextWrapping = TextWrapping.Wrap}
                    descTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                    descTb.SetResourceReference(TextBlock.FontSizeProperty, "Metric.TextSmall")
                    entry.Children.Add(descTb)
                End If
                section.Children.Add(entry)
            Next

            If section.Children.Count <= 1 Then Return Nothing
            Return section
        End Function

        Private Function CreateLinkEntry(model As KitAboutModel, link As KitAboutLink, groupGap As Double) As FrameworkElement
            Dim entry As New StackPanel With {.Orientation = Orientation.Vertical}
            If model.CanOpen(link) Then
                entry.Children.Add(CreateLinkButton(model, link, leftToRight:=IsBareUrl(link)))
            Else
                Dim labelText As String = If(String.IsNullOrWhiteSpace(link.Label), link.Address, link.Label)
                If Not String.Equals(labelText, link.Address, StringComparison.Ordinal) Then
                    Dim lbl As New TextBlock With {.Text = labelText, .TextWrapping = TextWrapping.Wrap}
                    lbl.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
                    entry.Children.Add(lbl)
                End If
                If link.HasAddress Then
                    Dim box As TextBox = CreateReadOnlyValueBox(link.Address, leftToRight:=True,
                                                                automationId:=If(String.IsNullOrEmpty(link.Id), Nothing, link.Id))
                    AutomationProperties.SetName(box, labelText)
                    entry.Children.Add(box)
                End If
            End If
            If Not String.IsNullOrWhiteSpace(link.Description) Then
                Dim descTb As New TextBlock With {
                    .Text = link.Description,
                    .TextWrapping = TextWrapping.Wrap,
                    .Margin = New Thickness(0, groupGap * 0.5, 0, 0)
                }
                descTb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                descTb.SetResourceReference(TextBlock.FontSizeProperty, "Metric.TextSmall")
                entry.Children.Add(descTb)
            End If
            Return entry
        End Function

        Private Shared Function CreateLinkButton(model As KitAboutModel, link As KitAboutLink,
                                                 leftToRight As Boolean) As Button
            Dim displayLabel As String = If(String.IsNullOrWhiteSpace(link.Label), link.Address, link.Label)
            Dim tb As New TextBlock With {
                .Text = displayLabel,
                .TextWrapping = TextWrapping.Wrap,
                .VerticalAlignment = VerticalAlignment.Center
            }
            If leftToRight Then tb.FlowDirection = FlowDirection.LeftToRight

            Dim btn As New Button With {
                .Content = tb,
                .HorizontalAlignment = HorizontalAlignment.Left,
                .IsTabStop = True,
                .Focusable = True
            }
            If leftToRight Then btn.FlowDirection = FlowDirection.LeftToRight
            btn.SetResourceReference(FrameworkElement.StyleProperty, "Kit.Link")
            AutomationProperties.SetName(btn, displayLabel)
            If Not String.IsNullOrEmpty(link.Id) Then
                AutomationProperties.SetAutomationId(btn, link.Id)
            End If
            If link.HasAddress AndAlso Not String.Equals(link.Address, displayLabel, StringComparison.Ordinal) Then
                btn.ToolTip = link.Address
            End If
            If Not String.IsNullOrEmpty(link.HelpAnchor) Then
                RowHelp.SetAnchor(btn, link.HelpAnchor)
            End If

            Dim capturedModel As KitAboutModel = model
            Dim capturedLink As KitAboutLink = link
            AddHandler btn.Click,
                Sub(sender, e)
                    e.Handled = True
                    capturedModel.InvokeOpen(capturedLink)
                End Sub
            Return btn
        End Function

        Private Shared Function CreateReadOnlyValueBox(value As String, leftToRight As Boolean,
                                                       Optional automationId As String = Nothing) As TextBox
            Dim box As New TextBox With {
                .Text = value,
                .IsReadOnly = True,
                .TextWrapping = TextWrapping.Wrap,
                .HorizontalAlignment = HorizontalAlignment.Left,
                .VerticalAlignment = VerticalAlignment.Center
            }
            If leftToRight Then box.FlowDirection = FlowDirection.LeftToRight
            box.SetResourceReference(FrameworkElement.StyleProperty, "Kit.ReadOnlyText")
            If Not String.IsNullOrEmpty(automationId) Then
                AutomationProperties.SetAutomationId(box, automationId)
            End If
            Return box
        End Function

        Private Shared Function CreateLabeledBlock(label As String, automationId As String) As StackPanel
            Dim section As New StackPanel With {.Orientation = Orientation.Vertical}
            AutomationProperties.SetAutomationId(section, automationId)
            If Not String.IsNullOrWhiteSpace(label) Then
                Dim lbl As New TextBlock With {
                    .Text = label,
                    .FontWeight = FontWeights.SemiBold,
                    .TextWrapping = TextWrapping.Wrap
                }
                lbl.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextMuted")
                lbl.SetResourceReference(TextBlock.FontSizeProperty, "Metric.TextSmall")
                section.Children.Add(lbl)
            End If
            Return section
        End Function

        Private Shared Function CreateSectionHeading(heading As String, groupGap As Double) As TextBlock
            Dim tb As New TextBlock With {
                .Text = heading,
                .FontWeight = FontWeights.SemiBold,
                .TextWrapping = TextWrapping.Wrap,
                .Margin = New Thickness(0, 0, 0, groupGap)
            }
            tb.SetResourceReference(TextBlock.ForegroundProperty, "Theme.TextPrimary")
            Return tb
        End Function

        Private Shared Function IsBareUrl(link As KitAboutLink) As Boolean
            If link Is Nothing OrElse Not link.HasAddress Then Return False
            Return String.IsNullOrWhiteSpace(link.Label) OrElse
                   String.Equals(link.Label, link.Address, StringComparison.Ordinal)
        End Function

        Private Function ReadMetric(key As String, fallback As Double) As Double
            Dim res As Object = TryFindResource(key)
            If TypeOf res Is Double Then Return CDbl(res)
            If Application.Current IsNot Nothing Then
                res = Application.Current.TryFindResource(key)
                If TypeOf res Is Double Then Return CDbl(res)
            End If
            Return fallback
        End Function

    End Class

End Namespace
