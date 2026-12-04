Imports System.Windows
Imports System.Windows.Media

Namespace Theme

    Public NotInheritable Class ThemeResources

        Private Sub New()
        End Sub

        ''' <summary>One frozen SolidColorBrush per base and derived role under the key "Theme.&lt;role&gt;", and the
        ''' same colour as a Color under "Theme.&lt;role&gt;.Color".</summary>
        Public Shared Function Build(palette As Global.Sza.UiKit.Host.KitPalette) As ResourceDictionary
            If palette Is Nothing Then Throw New ArgumentNullException(NameOf(palette))
            Dim dict As New ResourceDictionary()
            For Each role As String In Global.Sza.UiKit.Host.KitPalette.BaseRoles
                AddRole(dict, role, palette.ColorOf(role))
            Next
            For Each role As String In Global.Sza.UiKit.Host.KitPalette.DerivedRoles
                AddRole(dict, role, palette.ColorOf(role))
            Next
            Return dict
        End Function

        Public Shared Function Key(role As String) As String
            Return "Theme." & role
        End Function

        Private Shared Sub AddRole(dict As ResourceDictionary, role As String, color As Color)
            Dim brush As New SolidColorBrush(color)
            brush.Freeze()
            Dim k As String = Key(role)
            dict(k) = brush
            dict(k & ".Color") = color
        End Sub

    End Class

End Namespace
