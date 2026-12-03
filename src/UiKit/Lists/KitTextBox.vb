Imports System.Windows
Imports System.Windows.Controls

Namespace Controls

    ''' <summary>Public text box in the Kit.TextBox style with a built-in muted placeholder.</summary>
    Public NotInheritable Class KitTextBox
        Inherits TextBox

        Public Shared ReadOnly PlaceholderProperty As DependencyProperty =
            DependencyProperty.Register(NameOf(Placeholder), GetType(String), GetType(KitTextBox),
                                        New PropertyMetadata(Nothing, AddressOf OnPlaceholderChanged))

        Public Sub New()
            SetResourceReference(StyleProperty, "Kit.TextBox")
        End Sub

        Public Property Placeholder As String
            Get
                Return TryCast(GetValue(PlaceholderProperty), String)
            End Get
            Set(value As String)
                SetValue(PlaceholderProperty, value)
            End Set
        End Property

        Private Shared Sub OnPlaceholderChanged(d As DependencyObject, e As DependencyPropertyChangedEventArgs)
            Rows.EditorHooks.SetPlaceholder(d, TryCast(e.NewValue, String))
        End Sub

    End Class

End Namespace
