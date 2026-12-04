Imports System.Windows
Imports System.Windows.Controls
Imports Sza.UiKit.Model

Namespace Shell

    ''' <summary>The content of a KitWindow. Parts are plain objects the window sets; Nothing hides a part.</summary>
    Friend NotInheritable Class ShellView
        Inherits Control

        Shared Sub New()
            DefaultStyleKeyProperty.OverrideMetadata(GetType(ShellView),
                                                     New FrameworkPropertyMetadata(GetType(ShellView)))
            FocusableProperty.OverrideMetadata(GetType(ShellView), New FrameworkPropertyMetadata(False))
            IsTabStopProperty.OverrideMetadata(GetType(ShellView), New FrameworkPropertyMetadata(False))
        End Sub

        Public Shared ReadOnly KindProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(Kind), GetType(WindowKind), GetType(ShellView),
            New FrameworkPropertyMetadata(WindowKind.Shell))

        Public Shared ReadOnly SearchProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(Search), GetType(Object), GetType(ShellView),
            New FrameworkPropertyMetadata(Nothing))

        Public Shared ReadOnly RailProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(Rail), GetType(Object), GetType(ShellView),
            New FrameworkPropertyMetadata(Nothing))

        Public Shared ReadOnly HeaderProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(Header), GetType(Object), GetType(ShellView),
            New FrameworkPropertyMetadata(Nothing))

        Public Shared ReadOnly BodyProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(Body), GetType(Object), GetType(ShellView),
            New FrameworkPropertyMetadata(Nothing))

        Public Shared ReadOnly StatusProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(Status), GetType(Object), GetType(ShellView),
            New FrameworkPropertyMetadata(Nothing))

        Public Shared ReadOnly RailWidthProperty As DependencyProperty = DependencyProperty.Register(
            NameOf(RailWidth), GetType(Double), GetType(ShellView),
            New FrameworkPropertyMetadata(216.0))

        Public Property Kind As WindowKind
            Get
                Return DirectCast(GetValue(KindProperty), WindowKind)
            End Get
            Set(value As WindowKind)
                SetValue(KindProperty, value)
            End Set
        End Property

        Public Property Search As Object
            Get
                Return GetValue(SearchProperty)
            End Get
            Set(value As Object)
                SetValue(SearchProperty, value)
            End Set
        End Property

        Public Property Rail As Object
            Get
                Return GetValue(RailProperty)
            End Get
            Set(value As Object)
                SetValue(RailProperty, value)
            End Set
        End Property

        Public Property Header As Object
            Get
                Return GetValue(HeaderProperty)
            End Get
            Set(value As Object)
                SetValue(HeaderProperty, value)
            End Set
        End Property

        Public Property Body As Object
            Get
                Return GetValue(BodyProperty)
            End Get
            Set(value As Object)
                SetValue(BodyProperty, value)
            End Set
        End Property

        Public Property Status As Object
            Get
                Return GetValue(StatusProperty)
            End Get
            Set(value As Object)
                SetValue(StatusProperty, value)
            End Set
        End Property

        Public Property RailWidth As Double
            Get
                Return CDbl(GetValue(RailWidthProperty))
            End Get
            Set(value As Double)
                SetValue(RailWidthProperty, value)
            End Set
        End Property

    End Class

End Namespace
