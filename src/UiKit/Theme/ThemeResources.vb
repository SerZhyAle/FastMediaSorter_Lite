Imports System.Windows
Imports System.Windows.Media

Namespace Theme

    Public NotInheritable Class ThemeResources

        Private Sub New()
        End Sub

        ''' <summary>One frozen SolidColorBrush per base and derived role under the key "Theme.&lt;role&gt;", and the
        ''' same colour as a Color under "Theme.&lt;role&gt;.Color".</summary>
        Public Shared Function Build(palette As Global.Sza.UiKit.Host.KitPalette) As ResourceDictionary
            Return Build(palette, DirectCast(Nothing, IReadOnlyDictionary(Of String, String)))
        End Function

        ''' <summary>Builds the neutral Theme.* resources plus optional aliased consumer keys mapping
        ''' &lt;consumerKey&gt; -> &lt;kitRoleName&gt;.</summary>
        Public Shared Function Build(palette As Global.Sza.UiKit.Host.KitPalette,
                                     keyMap As IReadOnlyDictionary(Of String, String)) As ResourceDictionary
            If palette Is Nothing Then Throw New ArgumentNullException(NameOf(palette))
            Dim dict As New ResourceDictionary()
            For Each role As String In Global.Sza.UiKit.Host.KitPalette.BaseRoles
                AddRole(dict, role, palette.ColorOf(role))
            Next
            For Each role As String In Global.Sza.UiKit.Host.KitPalette.DerivedRoles
                AddRole(dict, role, palette.ColorOf(role))
            Next
            If keyMap IsNot Nothing Then
                For Each pair As KeyValuePair(Of String, String) In keyMap
                    If String.IsNullOrWhiteSpace(pair.Key) Then Continue For
                    Dim color As Color = palette.ColorOf(pair.Value)
                    Dim brush As SolidColorBrush = TryCast(dict(Key(pair.Value)), SolidColorBrush)
                    If brush Is Nothing Then
                        brush = New SolidColorBrush(color)
                        brush.Freeze()
                    End If
                    dict(pair.Key) = brush
                    If Not pair.Key.EndsWith(".Color", StringComparison.Ordinal) Then
                        dict(pair.Key & ".Color") = color
                    End If
                Next
            End If
            Return dict
        End Function

        ''' <summary>Builds the neutral Theme.* resources and applies an optional native-host palette bridge.</summary>
        Public Shared Function Build(palette As Global.Sza.UiKit.Host.KitPalette,
                                     bridge As Global.Sza.UiKit.Host.IKitPaletteBridge) As ResourceDictionary
            Dim dict As ResourceDictionary = Build(palette, bridge?.PaletteKeyMap())
            If bridge IsNot Nothing Then
                bridge.PopulateExtraResources(palette, dict)
            End If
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
