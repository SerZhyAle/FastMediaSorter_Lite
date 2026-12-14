Imports System.Windows
Imports System.Windows.Controls
Imports Sza.UiKit.Dialogs
Imports Sza.UiKit.Host
Imports Sza.UiKit.Lists
Imports Sza.UiKit.Model
Imports Sza.UiKit.Shell

Namespace Controls
    ''' <summary>Reusable answer row for Canvas bodies: optional leading element at reading start
    ''' and framed commands in declared order at reading end.</summary>
    Public NotInheritable Class KitAnswerRow
        Inherits Control

        Private ReadOnly _context As Func(Of CommandContext)
        Private ReadOnly _sourceCommands As KitCommand()
        Private _runner As CommandRunner
        Private _surface As ContentControl
        Private _leading As FrameworkElement
        Private _builtLeading As FrameworkElement
        Private _shown As List(Of KitCommand)
        Private _buttons As KitCommandButton() = Array.Empty(Of KitCommandButton)()
        Private _listening As Boolean

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(KitAnswerRow), New FrameworkPropertyMetadata(GetType(KitAnswerRow)))
        End Sub

        Public Sub New(commands As KitCommand(), context As Func(Of CommandContext), Optional leading As FrameworkElement = Nothing)
            If context Is Nothing Then Throw New ArgumentNullException(NameOf(context))
            _sourceCommands = If(commands, Array.Empty(Of KitCommand)()).ToArray()
            Me.Commands = Array.AsReadOnly(_sourceCommands)
            _context = context
            _leading = leading
            Focusable = False
            SetResourceReference(TemplateProperty, "Kit.AnswerRowTemplate")
            AddHandler Loaded, AddressOf OnLoaded
            AddHandler Unloaded, AddressOf OnUnloaded
        End Sub

        Public ReadOnly Property Commands As IReadOnlyList(Of KitCommand)

        ''' <summary>Optional leading content placed at the reading start of the row.</summary>
        Public Property Leading As FrameworkElement
            Get
                Return _leading
            End Get
            Set(value As FrameworkElement)
                If Object.ReferenceEquals(value, _leading) Then Return
                _leading = value
                _shown = Nothing
                If _surface IsNot Nothing Then Refresh()
            End Set
        End Property

        Public Overrides Sub OnApplyTemplate()
            If _surface IsNot Nothing Then _surface.Content = Nothing
            MyBase.OnApplyTemplate()
            _surface = TryCast(GetTemplateChild("PART_Items"), ContentControl)
            _shown = Nothing
            Refresh()
        End Sub

        Public Sub Refresh()
            If _surface Is Nothing Then Return
            If _runner Is Nothing Then _runner = New CommandRunner(_context()?.Session, KitApp.Host)
            If IsLoaded AndAlso Not _listening Then
                AddHandler _runner.StateChanged, AddressOf OnCommandStateChanged
                _listening = True
            End If
            Dim host = _runner.Host
            FlowDirection = If(If(host?.IsRightToLeft, False), FlowDirection.RightToLeft, FlowDirection.LeftToRight)
            Dim hasPart As Func(Of String, Boolean) = Function(part) If(host?.Parts?.Has(part), False)
            Dim desired As New List(Of KitCommand)()
            For Each item As KitCommand In _sourceCommands
                If item Is Nothing Then Continue For
                If item.Visible IsNot Nothing AndAlso Not item.Visible.Invoke() Then Continue For
                If Not String.IsNullOrEmpty(item.Part) AndAlso Not hasPart(item.Part) Then Continue For
                desired.Add(item)
            Next

            Dim metrics = If(host?.Metrics(), KitMetrics.ForProfile(KitProfile.Compact, 1.0))
            If _shown Is Nothing OrElse Not _shown.SequenceEqual(desired) OrElse Not Object.ReferenceEquals(_builtLeading, _leading) Then
                _shown = desired
                _builtLeading = _leading
                Rebuild(metrics)
            End If
            For Each button As KitCommandButton In _buttons
                button.Refresh()
            Next
        End Sub

        Private Sub Rebuild(metrics As KitMetrics)
            Dim startPanel As New StackPanel With {
                .Orientation = Orientation.Horizontal,
                .VerticalAlignment = VerticalAlignment.Center,
                .Margin = If(_leading IsNot Nothing, New Thickness(0, 0, metrics.Gap, 0), New Thickness(0))
            }
            If _leading IsNot Nothing Then
                Dim oldParent = TryCast(_leading.Parent, Panel)
                If oldParent IsNot Nothing Then oldParent.Children.Remove(_leading)
                startPanel.Children.Add(_leading)
            End If

            Dim endPanel As New EndWrapPanel With {
                .Orientation = Orientation.Horizontal,
                .VerticalAlignment = VerticalAlignment.Center
            }
            _buttons = _shown.Select(Function(command) New KitCommandButton(command, _context, _runner, CommandLook.Framed)).ToArray()
            For i As Integer = 0 To _buttons.Length - 1
                _buttons(i).MinWidth = metrics.AnswerMinWidth
                _buttons(i).Margin = New Thickness(If(i = 0, 0.0, metrics.AnswerGap), metrics.ToolbarGap, 0, metrics.ToolbarGap)
                endPanel.Children.Add(_buttons(i))
            Next

            Dim slots As New AnswerSlots()
            slots.Children.Add(startPanel)
            slots.Children.Add(endPanel)
            _surface.Content = slots
        End Sub

        Private Sub OnLoaded(sender As Object, e As RoutedEventArgs)
            Refresh()
        End Sub

        Private Sub OnUnloaded(sender As Object, e As RoutedEventArgs)
            StopListening()
        End Sub

        Private Sub OnCommandStateChanged(sender As Object, e As EventArgs)
            Refresh()
        End Sub

        Private Sub StopListening()
            If Not _listening Then Return
            RemoveHandler _runner.StateChanged, AddressOf OnCommandStateChanged
            _listening = False
        End Sub
    End Class
End Namespace
