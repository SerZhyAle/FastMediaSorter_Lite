Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Text.Json
Imports Fms.UiKit.Host

Namespace Probe

    ''' <summary>The axes a script asked for; an empty array means the default of KIT_API 7.4.</summary>
    Friend NotInheritable Class ProbeRequest
        Public Property Pages As String() = Array.Empty(Of String)()
        Public Property Dialogs As String() = Array.Empty(Of String)()
        Public Property Languages As String() = Array.Empty(Of String)()
        Public Property Scales As Integer() = Array.Empty(Of Integer)()
        Public Property Sets As String() = Array.Empty(Of String)()
        Public Property States As String() = Array.Empty(Of String)()
        Public Property Themes As String() = Array.Empty(Of String)()
        Public Property Profile As String = "compact"
        Public Property Extended As Boolean
        Public Property FaultFile As String
        Public Property SummaryFile As String

        Private Shared ReadOnly JsonOptions As New JsonSerializerOptions With {
            .PropertyNameCaseInsensitive = True,
            .PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        }

        ''' <summary>Reads the file named by FMS_UI_PROBE_REQUEST; the variable absent -> a default request.</summary>
        Friend Shared Function Load() As ProbeRequest
            Dim path As String = Environment.GetEnvironmentVariable("FMS_UI_PROBE_REQUEST")
            If String.IsNullOrWhiteSpace(path) Then
                Return New ProbeRequest()
            End If
            Return LoadFrom(path)
        End Function

        Friend Shared Function LoadFrom(path As String) As ProbeRequest
            If String.IsNullOrWhiteSpace(path) OrElse Not File.Exists(path) Then
                Return New ProbeRequest()
            End If
            Dim json As String = File.ReadAllText(path)
            Dim parsed As ProbeRequest = JsonSerializer.Deserialize(Of ProbeRequest)(json, JsonOptions)
            If parsed Is Nothing Then Return New ProbeRequest()
            If parsed.Pages Is Nothing Then parsed.Pages = Array.Empty(Of String)()
            If parsed.Dialogs Is Nothing Then parsed.Dialogs = Array.Empty(Of String)()
            If parsed.Languages Is Nothing Then parsed.Languages = Array.Empty(Of String)()
            If parsed.Scales Is Nothing Then parsed.Scales = Array.Empty(Of Integer)()
            If parsed.Sets Is Nothing Then parsed.Sets = Array.Empty(Of String)()
            If parsed.States Is Nothing Then parsed.States = Array.Empty(Of String)()
            If parsed.Themes Is Nothing Then parsed.Themes = Array.Empty(Of String)()
            If String.IsNullOrWhiteSpace(parsed.Profile) Then parsed.Profile = "compact"
            Return parsed
        End Function

        Friend Sub SaveTo(path As String)
            Dim dir As String = IO.Path.GetDirectoryName(path)
            If Not String.IsNullOrEmpty(dir) Then Directory.CreateDirectory(dir)
            Dim json As String = JsonSerializer.Serialize(Me, JsonOptions)
            File.WriteAllText(path, json, New System.Text.UTF8Encoding(False))
        End Sub
    End Class

    Friend NotInheritable Class ProbeMatrix
        Friend Shared ReadOnly StandardScales As Integer() = {100, 150, 175, 200}
        Friend Shared ReadOnly NarrowLanguages As String() = {"ru", "de", "ar"}
        Friend Shared ReadOnly NarrowScales As Integer() = {100, 175}
        Friend Shared ReadOnly ExtendedScales As Integer() = {100, 150, 175, 225}
        Friend Shared ReadOnly ExtendedInterfacePercents As Integer() = {100, 150}
        Friend Shared ReadOnly ExtendedTextPercents As Integer() = {100, 125}

        Private Sub New()
        End Sub

        ''' <summary>Every scene of one page or dialog for a request.</summary>
        Friend Shared Function Scenes(request As ProbeRequest, languages As IReadOnlyList(Of String),
                                      setsWithWindow As IReadOnlyList(Of String),
                                      states As IReadOnlyList(Of String),
                                      Optional isDialog As Boolean = False) As List(Of ProbeScene)
            Dim req As ProbeRequest = If(request, New ProbeRequest())
            Dim result As New List(Of ProbeScene)()
            If setsWithWindow Is Nothing OrElse setsWithWindow.Count = 0 Then Return result

            Dim effSets As New List(Of String)()
            If req.Sets IsNot Nothing AndAlso req.Sets.Length > 0 Then
                Dim wanted As New HashSet(Of String)(req.Sets, StringComparer.OrdinalIgnoreCase)
                For Each s As String In setsWithWindow
                    If wanted.Contains(s) Then effSets.Add(s)
                Next
            Else
                effSets.AddRange(setsWithWindow)
            End If
            If effSets.Count = 0 Then Return result

            Dim firstSet As String = effSets(0)
            Dim stdLangs As IReadOnlyList(Of String) = If(req.Languages IsNot Nothing AndAlso req.Languages.Length > 0,
                                                          DirectCast(req.Languages, IReadOnlyList(Of String)),
                                                          languages)
            Dim narrowLangs As IReadOnlyList(Of String) = If(req.Languages IsNot Nothing AndAlso req.Languages.Length > 0,
                                                             DirectCast(req.Languages, IReadOnlyList(Of String)),
                                                             DirectCast(NarrowLanguages, IReadOnlyList(Of String)))
            Dim stdScales As IReadOnlyList(Of Integer) = If(req.Scales IsNot Nothing AndAlso req.Scales.Length > 0,
                                                            DirectCast(req.Scales, IReadOnlyList(Of Integer)),
                                                            DirectCast(StandardScales, IReadOnlyList(Of Integer)))
            Dim nScales As IReadOnlyList(Of Integer) = If(req.Scales IsNot Nothing AndAlso req.Scales.Length > 0,
                                                          DirectCast(req.Scales, IReadOnlyList(Of Integer)),
                                                          DirectCast(NarrowScales, IReadOnlyList(Of Integer)))
            Dim sizes As String() = If(isDialog, New String() {"default"}, New String() {"default", "minimum"})

            Dim hasThemeOverride As Boolean = req.Themes IsNot Nothing AndAlso req.Themes.Length > 0
            Dim stdThemes As IReadOnlyList(Of String) = If(hasThemeOverride,
                                                           DirectCast(req.Themes, IReadOnlyList(Of String)),
                                                           DirectCast(New String() {"light"}, IReadOnlyList(Of String)))

            Dim hasStateOverride As Boolean = req.States IsNot Nothing AndAlso req.States.Length > 0
            Dim stdStates As IReadOnlyList(Of String) = If(hasStateOverride,
                                                           DirectCast(req.States, IReadOnlyList(Of String)),
                                                           DirectCast(New String() {"default"}, IReadOnlyList(Of String)))

            Dim profileMode As String = If(req.Profile, "compact").Trim().ToLowerInvariant()
            Dim stdProfiles As KitProfile()
            Select Case profileMode
                Case "ordinary"
                    stdProfiles = {KitProfile.Ordinary}
                Case "both"
                    stdProfiles = {KitProfile.Compact, KitProfile.Ordinary}
                Case Else
                    stdProfiles = {KitProfile.Compact}
            End Select

            ' 1. Standard block (104 for page, 52 for dialog with default axes)
            For Each prof As KitProfile In stdProfiles
                For Each theme As String In stdThemes
                    For Each st As String In stdStates
                        For Each lang As String In stdLangs
                            For Each sc As Integer In stdScales
                                For Each sz As String In sizes
                                    result.Add(New ProbeScene With {
                                        .Language = lang,
                                        .ScalePercent = sc,
                                        .Size = sz,
                                        .SetId = firstSet,
                                        .State = st,
                                        .Profile = prof,
                                        .Theme = theme
                                    })
                                Next
                            Next
                        Next
                    Next
                Next
            Next

            ' 2. Other sets block (6 per further set)
            If effSets.Count > 1 Then
                For i As Integer = 1 To effSets.Count - 1
                    Dim otherSet As String = effSets(i)
                    For Each theme As String In stdThemes
                        For Each st As String In stdStates
                            For Each lang As String In narrowLangs
                                For Each sc As Integer In nScales
                                    result.Add(New ProbeScene With {
                                        .Language = lang,
                                        .ScalePercent = sc,
                                        .Size = "default",
                                        .SetId = otherSet,
                                        .State = st,
                                        .Profile = stdProfiles(0),
                                        .Theme = theme
                                    })
                                Next
                            Next
                        Next
                    Next
                Next
            End If

            ' 3. States block (6 per declared state; skipped if request overrode States)
            If Not hasStateOverride AndAlso states IsNot Nothing AndAlso states.Count > 0 Then
                For Each st As String In states
                    If String.IsNullOrEmpty(st) OrElse String.Equals(st, "default", StringComparison.Ordinal) Then Continue For
                    For Each theme As String In stdThemes
                        For Each lang As String In narrowLangs
                            For Each sc As Integer In nScales
                                result.Add(New ProbeScene With {
                                    .Language = lang,
                                    .ScalePercent = sc,
                                    .Size = "default",
                                    .SetId = firstSet,
                                    .State = st,
                                    .Profile = stdProfiles(0),
                                    .Theme = theme
                                })
                            Next
                        Next
                    Next
                Next
            End If

            ' 4. Ordinary profile block (6 scenes; skipped when profile is "ordinary" or "both")
            If String.Equals(profileMode, "compact", StringComparison.Ordinal) Then
                For Each theme As String In stdThemes
                    For Each st As String In stdStates
                        For Each lang As String In narrowLangs
                            For Each sc As Integer In nScales
                                result.Add(New ProbeScene With {
                                    .Language = lang,
                                    .ScalePercent = sc,
                                    .Size = "default",
                                    .SetId = firstSet,
                                    .State = st,
                                    .Profile = KitProfile.Ordinary,
                                    .Theme = theme
                                })
                            Next
                        Next
                    Next
                Next
            End If

            ' 5. Contrast block (2 scenes; dropped when request overrode Themes)
            If Not hasThemeOverride Then
                Dim contrastLangs As IReadOnlyList(Of String) = If(req.Languages IsNot Nothing AndAlso req.Languages.Length > 0,
                                                                   DirectCast(req.Languages, IReadOnlyList(Of String)),
                                                                   DirectCast(New String() {"ru"}, IReadOnlyList(Of String)))
                For Each st As String In stdStates
                    For Each lang As String In contrastLangs
                        For Each sc As Integer In nScales
                            result.Add(New ProbeScene With {
                                .Language = lang,
                                .ScalePercent = sc,
                                .Size = "default",
                                .SetId = firstSet,
                                .State = st,
                                .Profile = stdProfiles(0),
                                .Theme = "contrast"
                            })
                        Next
                    Next
                Next
            End If

            ' 6. Extended block (48 scenes; only when req.Extended = True)
            If req.Extended Then
                Dim extScales As IReadOnlyList(Of Integer) = If(req.Scales IsNot Nothing AndAlso req.Scales.Length > 0,
                                                                DirectCast(req.Scales, IReadOnlyList(Of Integer)),
                                                                DirectCast(ExtendedScales, IReadOnlyList(Of Integer)))
                For Each theme As String In stdThemes
                    For Each st As String In stdStates
                        For Each lang As String In narrowLangs
                            For Each sc As Integer In extScales
                                For Each u As Integer In ExtendedInterfacePercents
                                    For Each t As Integer In ExtendedTextPercents
                                        result.Add(New ProbeScene With {
                                            .Language = lang,
                                            .ScalePercent = sc,
                                            .InterfacePercent = u,
                                            .TextPercent = t,
                                            .Size = "default",
                                            .SetId = firstSet,
                                            .State = st,
                                            .Profile = stdProfiles(0),
                                            .Theme = theme
                                        })
                                    Next
                                Next
                            Next
                        Next
                    Next
                Next
            End If

            Return result
        End Function

    End Class

End Namespace
