Imports System.Windows

Namespace Rows

    ''' <summary>The help anchor of the row an element belongs to. Inherited down the element tree.</summary>
    Public NotInheritable Class RowHelp

        Private Sub New()
        End Sub

        Public Shared ReadOnly AnchorProperty As DependencyProperty =
            DependencyProperty.RegisterAttached("Anchor", GetType(String), GetType(RowHelp),
                                                New FrameworkPropertyMetadata(Nothing, FrameworkPropertyMetadataOptions.Inherits))

        Public Shared Function GetAnchor(element As DependencyObject) As String
            If element Is Nothing Then Return Nothing
            Return CType(element.GetValue(AnchorProperty), String)
        End Function

        Public Shared Sub SetAnchor(element As DependencyObject, value As String)
            If element Is Nothing Then Return
            element.SetValue(AnchorProperty, value)
        End Sub

    End Class

End Namespace
