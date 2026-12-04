Imports System.Globalization
Imports System.IO
Imports System.Text.Json
Imports System.Windows
Imports System.Windows.Media
Imports Sza.UiKit.Host

Namespace Theme

    ''' <summary>The kit's design tokens as one machine-readable JSON file - the single source the
    ''' web component library (FMSWIN-0578) and the documentation table (FMSWIN-0580) are built
    ''' from, generated from the same theme resources the templates render with, so no size, colour
    ''' role or spacing value is typed twice (FMSWIN-0576).</summary>
    Public NotInheritable Class TokenExport

        Private Sub New()
        End Sub

        ''' <summary>The token file content: the three named themes with every base and derived
        ''' colour role, and the metric resources of every profile at factor 1.0.</summary>
        Public Shared Function Json() As String
            Dim stream As New MemoryStream()
            Dim writer As New Utf8JsonWriter(stream, New JsonWriterOptions With {.Indented = True})
            Try
                writer.WriteStartObject()
                writer.WriteString("generator", "Sza.UiKit")

                writer.WriteStartObject("themes")
                For Each themeName As String In KitThemes.Names
                    Dim palette As KitPalette = KitThemes.For(themeName)
                    writer.WriteStartObject(themeName)
                    writer.WriteBoolean("isDark", palette.IsDark)
                    writer.WriteBoolean("isHighContrast", palette.IsHighContrast)
                    writer.WriteStartObject("roles")
                    For Each role As String In AllRoles()
                        writer.WriteString(role, HexOf(palette.ColorOf(role)))
                    Next
                    writer.WriteEndObject()
                    writer.WriteEndObject()
                Next
                writer.WriteEndObject()

                writer.WriteStartObject("profiles")
                For Each profileName As String In ProfileNames()
                    Dim profile As KitProfile = DirectCast([Enum].Parse(GetType(KitProfile), profileName), KitProfile)
                    Dim metrics As KitMetrics = KitMetrics.ForProfile(profile, 1.0)
                    Dim resources As ResourceDictionary = MetricResources.Build(metrics)
                    writer.WriteStartObject(profileName.ToLowerInvariant())
                    writer.WriteNumber("factor", metrics.Factor)
                    writer.WriteStartObject("metrics")
                    For Each key As String In resources.Keys.Cast(Of String).OrderBy(Function(k) k, StringComparer.Ordinal)
                        WriteMetric(writer, key, resources(key))
                    Next
                    writer.WriteEndObject()
                    writer.WriteEndObject()
                Next
                writer.WriteEndObject()

                writer.WriteEndObject()
            Finally
                writer.Dispose()
            End Try
            Return Text.Encoding.UTF8.GetString(stream.ToArray())
        End Function

        ''' <summary>Writes the token file; the directory is created when missing.</summary>
        Public Shared Sub WriteToFile(path As String)
            If String.IsNullOrWhiteSpace(path) Then Throw New ArgumentException("The token output path is empty.", NameOf(path))
            Dim full As String = IO.Path.GetFullPath(path)
            Dim parentDir As String = IO.Path.GetDirectoryName(full)
            If Not String.IsNullOrEmpty(parentDir) AndAlso Not Directory.Exists(parentDir) Then
                Directory.CreateDirectory(parentDir)
            End If
            File.WriteAllText(full, Json(), New Text.UTF8Encoding(False))
        End Sub

        Private Shared Function AllRoles() As String()
            Return KitPalette.BaseRoles.Concat(KitPalette.DerivedRoles).ToArray()
        End Function

        Private Shared Function ProfileNames() As String()
            Return [Enum].GetNames(GetType(KitProfile))
        End Function

        Private Shared Sub WriteMetric(writer As Utf8JsonWriter, key As String, value As Object)
            If TypeOf value Is Double Then
                writer.WriteNumber(key, CDbl(value))
                Return
            End If
            If TypeOf value Is CornerRadius Then
                Dim corner As CornerRadius = DirectCast(value, CornerRadius)
                writer.WriteNumber(key, corner.TopLeft)
                Return
            End If
            If TypeOf value Is Thickness Then
                Dim thickness As Thickness = DirectCast(value, Thickness)
                writer.WriteStartArray(key)
                writer.WriteNumberValue(thickness.Left)
                writer.WriteNumberValue(thickness.Top)
                writer.WriteNumberValue(thickness.Right)
                writer.WriteNumberValue(thickness.Bottom)
                writer.WriteEndArray()
                Return
            End If
            Throw New NotSupportedException($"Metric resource '{key}' holds an unsupported value type {value.GetType().Name}.")
        End Sub

        Private Shared Function HexOf(color As Color) As String
            Return "#" & color.R.ToString("X2", CultureInfo.InvariantCulture) &
                          color.G.ToString("X2", CultureInfo.InvariantCulture) &
                          color.B.ToString("X2", CultureInfo.InvariantCulture)
        End Function

    End Class

End Namespace
