Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports System.IO
Imports System.Text
Imports Sza.UiKit.Host

Namespace Probe

    Friend NotInheritable Class CaptureName

        Private Sub New()
        End Sub

        ''' <summary>window__entry__state__set__language__theme__scale__profile.png (KIT_API 7.7).</summary>
        Friend Shared Function FileName(windowId As String, entryId As String, scene As ProbeScene) As String
            ArgumentNullException.ThrowIfNull(scene)
            Dim stateField As String = BuildStateField(scene)
            Dim setField As String = If(String.IsNullOrEmpty(scene.SetId), "default", scene.SetId)
            Dim langField As String = If(String.IsNullOrEmpty(scene.Language), "ru", scene.Language)
            Dim themeField As String = If(String.IsNullOrEmpty(scene.Theme), "light", scene.Theme)
            Dim scaleField As String = scene.ScalePercent.ToString(CultureInfo.InvariantCulture)
            Dim profileField As String = If(scene.Profile = KitProfile.Touch, "touch", If(scene.Profile = KitProfile.Ordinary, "ordinary", "compact"))

            Dim fields As String() = {windowId, entryId, stateField, setField, langField, themeField, scaleField, profileField}
            For i As Integer = 0 To fields.Length - 1
                Dim f As String = fields(i)
                If String.IsNullOrWhiteSpace(f) Then
                    Throw New ArgumentException("Capture name field cannot be empty (index " & i.ToString(CultureInfo.InvariantCulture) & ").")
                End If
                If f.Contains("__", StringComparison.Ordinal) Then
                    Throw New ArgumentException("Capture name field cannot contain '__': " & f)
                End If
            Next

            Return String.Join("__", fields) & ".png"
        End Function

        Friend Shared Function TryParse(fileName As String, ByRef fields As String()) As Boolean
            fields = Array.Empty(Of String)()
            If String.IsNullOrWhiteSpace(fileName) Then Return False
            Dim name As String = Path.GetFileName(fileName)
            If Not name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) Then Return False
            Dim stem As String = name.Substring(0, name.Length - 4)
            Dim parts As String() = stem.Split(New String() {"__"}, StringSplitOptions.None)
            If parts.Length <> 8 Then Return False
            For Each p As String In parts
                If String.IsNullOrWhiteSpace(p) Then Return False
            Next
            Dim scaleVal As Integer
            If Not Integer.TryParse(parts(6), NumberStyles.None, CultureInfo.InvariantCulture, scaleVal) OrElse scaleVal <= 0 Then
                Return False
            End If
            If Not String.Equals(parts(7), "compact", StringComparison.Ordinal) AndAlso
               Not String.Equals(parts(7), "ordinary", StringComparison.Ordinal) AndAlso
               Not String.Equals(parts(7), "touch", StringComparison.Ordinal) Then
                Return False
            End If
            fields = parts
            Return True
        End Function

        Private Shared Function BuildStateField(scene As ProbeScene) As String
            Dim baseState As String = If(String.IsNullOrEmpty(scene.State), "default", scene.State)
            Dim sb As New StringBuilder(baseState.Replace(":"c, "-"c))
            Dim sz As String = If(scene.Size, "default")
            If String.Equals(sz, "minimum", StringComparison.OrdinalIgnoreCase) Then
                sb.Append("-min")
            ElseIf Not String.Equals(sz, "default", StringComparison.OrdinalIgnoreCase) Then
                sb.Append("-"c).Append(sz)
            End If
            If scene.InterfacePercent <> 100 Then
                sb.Append("-u").Append(scene.InterfacePercent.ToString(CultureInfo.InvariantCulture))
            End If
            If scene.TextPercent <> 100 Then
                sb.Append("-t").Append(scene.TextPercent.ToString(CultureInfo.InvariantCulture))
            End If
            Return sb.ToString()
        End Function

    End Class

End Namespace
