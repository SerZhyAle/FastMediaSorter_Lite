Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.IO
Imports System.Reflection
Imports System.Text.RegularExpressions
Imports Fms.UiKit.Model
Imports Xunit

Public Class SourceScans

    Private Shared ReadOnly CyrillicRx As New Regex("[\u0400-\u04FF]", RegexOptions.Compiled)
    Private Shared ReadOnly ProgramNameRx As New Regex(
        "\b(?:System\.Windows\.Forms|fmsl\.|FastMediaSorterCompanion\.|Main_Form|Table_Form|Localization\.|ProductNames\.|ThemePalette)\b",
        RegexOptions.Compiled)
    Private Shared ReadOnly HexColourRx As New Regex("#(?:[0-9A-Fa-f]{3}|[0-9A-Fa-f]{4}|[0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})\b", RegexOptions.Compiled)
    Private Shared ReadOnly BrushAttrRx As New Regex(
        "\b(?:Background|Foreground|BorderBrush|Fill|Stroke|Brush|Color)\s*=\s*""([^""]+)""",
        RegexOptions.Compiled)
    Private Shared ReadOnly TextAttrRx As New Regex(
        "\b(?:Text|Content|Header|ToolTip)\s*=\s*""([^""]+)""",
        RegexOptions.Compiled)
    Private Shared ReadOnly MetricAttrRx As New Regex(
        "\b(?:Width|Height|MinWidth|MinHeight|MaxWidth|MaxHeight|Margin|Padding|BorderThickness|CornerRadius|FontSize)\s*=\s*""([^""]+)""",
        RegexOptions.Compiled)
    Private Shared ReadOnly NonZeroNumberRx As New Regex("(?<![A-Za-z0-9_.\-*])[1-9]\d*(?:\.\d+)?(?![A-Za-z0-9_*])|0\.[0-9]*[1-9]", RegexOptions.Compiled)
    Private Shared ReadOnly TagTextRx As New Regex(">([^<]+)<", RegexOptions.Compiled)
    Private Shared ReadOnly BindingPathRx As New Regex(
        "\{Binding\s+(?:Path=)?([A-Za-z_][A-Za-z0-9_]*)",
        RegexOptions.Compiled)
    Private Shared ReadOnly ControlsNsRx As New Regex("\bSystem\.Windows\.(?:Controls|Forms)\.", RegexOptions.Compiled)
    Private Shared ReadOnly SharedModelRx As New Regex(
        "^\s*(?:Public|Friend|Private|Protected)?\s*Shared\s+(?:ReadOnly\s+)?(?!Function\b|Sub\b|Property\b|Event\b|Operator\b|Narrowing\b|Widening\b)[A-Za-z_][A-Za-z0-9_]*\s+As\s+(?:New\s+)?(?:Fms\.UiKit\.Model\.)?(?:WindowSpec|NavTree|NavSection|PageNode|JumpNode|SettingsPage|ListPage|CustomPage|SettingGroup|BoolSetting|ChoiceSetting|RadioSetting|TextSetting|NumberSetting|NumberRangeSetting|DecimalSetting|OptionalNumberSetting|TimeSetting|DurationSetting|PathSetting|SecretSetting|PickSetting|ShortcutSetting|SliderSetting|InfoSetting|StateSetting|StepSetting|ActionSetting|LinkSetting|ListSetting|LevelMeterSetting|CustomSetting|KitCommand|DialogSpec|QuestionDialog|EditorDialog|ListSpec)\b",
        RegexOptions.Compiled Or RegexOptions.IgnoreCase)
    Private Shared ReadOnly IoCallRx As New Regex(
        "\b(?:File\.|Directory\.|FileStream\b|My\.Computer\.FileSystem\b|Registry\.|RegistryKey\b|Process\.|HttpClient\b|WebRequest\b|TcpClient\b|Socket\b|Dns\.)",
        RegexOptions.Compiled)
    Private Shared ReadOnly DialogCallRx As New Regex(
        "\b(?:KitDialogs\.|KitAsk\.|ShowAsync\s*\()|\.ShowDialog\s*\(",
        RegexOptions.Compiled)
    Private Shared ReadOnly ForbiddenHostRx As New Regex(
        "\b(?:MessageBox\.Show|ElementHost|WindowsFormsHost)\b",
        RegexOptions.Compiled)
    Private Shared ReadOnly DialogCtorRx As New Regex(
        "\bNew\s+[A-Za-z0-9_]*Dialog\s*\(\s*""([^""]+)""",
        RegexOptions.Compiled)

    Private Shared ReadOnly AllowedIoLambdas As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "Refresh", "Load", "Run", "Save", "Apply", "Check", "Finish", "Leave",
        "Write", "SetChecked", "Clear", "Reset", "Commit", "Compute", "Pick",
        "Go", "Children", "Siblings", "Image", "LazyText"
    }

    Private Shared ReadOnly NoDialogLambdas As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
        "Validate", "Check", "Save", "Apply", "Commit", "Pick", "Run"
    }

    Private Shared _cachedFormNames As HashSet(Of String)
    Private Shared _cachedAllowedBindingRoots As HashSet(Of String)

    <Fact> <Trait("Kind", "UiScan")>
    Public Sub S1_KitCodeIsNeutral()
        Dim faults As New List(Of String)()
        For Each rel As String In ScanFiles.Under("src/UiKit", ".vb")
            If rel.StartsWith("src/UiKit/Spike/", StringComparison.OrdinalIgnoreCase) Then Continue For
            faults.AddRange(ScanS1(rel, ScanFiles.Lines(rel)))
        Next
        Report(faults)
    End Sub

    <Fact> <Trait("Kind", "UiScan")>
    Public Sub S2_KitXamlHasNoLiteral()
        Dim faults As New List(Of String)()
        For Each rel As String In ScanFiles.Under("src/UiKit", ".xaml")
            If rel.StartsWith("src/UiKit/Spike/", StringComparison.OrdinalIgnoreCase) Then Continue For
            faults.AddRange(ScanS2(rel, ScanFiles.Lines(rel)))
        Next
        Report(faults)
    End Sub

    <Fact> <Trait("Kind", "UiScan")>
    Public Sub S3_DeclarationsAreData()
        Dim faults As New List(Of String)()
        For Each rel As String In DeclarationFiles()
            faults.AddRange(ScanS3(rel, ScanFiles.Lines(rel)))
        Next
        Report(faults)
    End Sub

    <Fact> <Trait("Kind", "UiScan")>
    Public Sub S4_Net48NeverSeesTheKit()
        Dim faults As New List(Of String)()
        faults.AddRange(ScanS4("src/FastMediaSorter.vbproj", ScanFiles.Lines("src/FastMediaSorter.vbproj")))
        For Each rel As String In ScanFiles.Under("src/UiKitHost", ".vb")
            faults.AddRange(ScanS4(rel, ScanFiles.Lines(rel)))
        Next
        For Each rel As String In ScanFiles.Under("src/Ui", ".vb")
            faults.AddRange(ScanS4(rel, ScanFiles.Lines(rel)))
        Next
        Report(faults)
    End Sub

    <Fact> <Trait("Kind", "UiScan")>
    Public Sub S5_NoInputOutputInLambdas()
        Dim faults As New List(Of String)()
        For Each rel As String In DeclarationFiles()
            faults.AddRange(ScanS5(rel, ScanFiles.Lines(rel)))
        Next
        Report(faults)
    End Sub

    <Fact> <Trait("Kind", "UiScan")>
    Public Sub S6_NoDialogFromValidation()
        Dim faults As New List(Of String)()
        For Each rel As String In ScanFiles.Under("src/UiKit", ".vb")
            If rel.StartsWith("src/UiKit/Spike/", StringComparison.OrdinalIgnoreCase) Then Continue For
            faults.AddRange(ScanS6(rel, ScanFiles.Lines(rel)))
        Next
        For Each rel As String In ScanFiles.Under("src/UiKit", ".xaml")
            If rel.StartsWith("src/UiKit/Spike/", StringComparison.OrdinalIgnoreCase) Then Continue For
            faults.AddRange(ScanS6(rel, ScanFiles.Lines(rel)))
        Next
        For Each rel As String In DeclarationFiles()
            faults.AddRange(ScanS6(rel, ScanFiles.Lines(rel)))
        Next
        For Each rel As String In ScanFiles.Under("src/UiKitHost", ".vb")
            faults.AddRange(ScanS6(rel, ScanFiles.Lines(rel)))
        Next
        Report(faults)
    End Sub

    <Fact> <Trait("Kind", "UiScan")>
    Public Sub EveryScannerFiresOnItsSeed()
        Dim r1 = ScanS1("seed/S1.vb", {"Option Strict On", "Dim s = ""Видео"""})
        Assert.Single(r1)
        Assert.Contains(":2:", r1(0))

        Dim r2 = ScanS2("seed/S2.xaml", {"<ResourceDictionary>", "<Border Background=""#FF0000"" />", "</ResourceDictionary>"})
        Assert.Single(r2)
        Assert.Contains(":2:", r2(0))

        Dim r3 = ScanS3("seed/S3.vb", {"#If Not NETFRAMEWORK Then", "Dim x = My.Forms.Main_Form", "#End If"})
        Assert.Single(r3)
        Assert.Contains(":2:", r3(0))

        Dim r4 = ScanS4("seed/S4.vb", {"Imports System", "Public Class Bad", "End Class", "#End If"})
        Assert.Single(r4)
        Assert.Contains(":1:", r4(0))

        Dim r5 = ScanS5("seed/S5.vb", {"Dim s = New BoolSetting(""a"", ""b"") With {", "    .Read = Function() File.Exists(""x"")", "}"})
        Assert.Single(r5)
        Assert.Contains(":2:", r5(0))

        Dim r6 = ScanS6("seed/S6.vb", {"Dim s = New TextSetting(""a"", ""b"") With {", "    .Validate = Function(v) KitDialogs.ShowAsync(Nothing).ToString()", "}"})
        Assert.Single(r6)
        Assert.Contains(":2:", r6(0))
    End Sub

    ''' <summary>The ids of every New ..Dialog("id", ..) in a declaration file (for M23).</summary>
    Friend Shared Function DialogIds(program As String) As IReadOnlyList(Of String)
        Dim folder As String = If(String.Equals(program, "manager", StringComparison.OrdinalIgnoreCase),
                                  "src/FastMediaSorterCompanion/Ui",
                                  "src/Ui")
        Dim seen As New HashSet(Of String)(StringComparer.Ordinal)
        Dim ids As New List(Of String)()
        For Each rel As String In ScanFiles.Under(folder, ".vb")
            For Each raw As String In ScanFiles.Lines(rel)
                Dim commentIdx As Integer = FindCommentStart(raw)
                Dim active As String = If(commentIdx >= 0, raw.Substring(0, commentIdx), raw)
                For Each m As Match In DialogCtorRx.Matches(active)
                    Dim id As String = m.Groups(1).Value
                    If seen.Add(id) Then ids.Add(id)
                Next
            Next
        Next
        Return ids
    End Function

    Friend Shared Function ScanS1(relativePath As String, lines As String()) As List(Of String)
        Dim faults As New List(Of String)()
        For i As Integer = 0 To lines.Length - 1
            Dim ln As String = lines(i)
            If CyrillicRx.IsMatch(ln) Then
                faults.Add(ScanFiles.Line("S1", relativePath, i + 1, "Cyrillic character"))
                Continue For
            End If
            Dim code As String = ScanFiles.Code(ln)
            Dim m = ProgramNameRx.Match(code)
            If m.Success Then
                faults.Add(ScanFiles.Line("S1", relativePath, i + 1, $"forbidden reference '{m.Value}'"))
            End If
        Next
        Return faults
    End Function

    Friend Shared Function ScanS2(relativePath As String, lines As String()) As List(Of String)
        Dim faults As New List(Of String)()
        Dim inComment As Boolean = False
        Dim inColumnOrRowDef As Boolean = False
        Dim allowedRoots As HashSet(Of String) = GetAllowedBindingRoots()

        For i As Integer = 0 To lines.Length - 1
            Dim ln As String = lines(i)
            Dim lineNo As Integer = i + 1

            ' Strip XML comments
            Dim work As String = ln
            If inComment Then
                Dim endIdx As Integer = work.IndexOf("-->", StringComparison.Ordinal)
                If endIdx < 0 Then Continue For
                work = work.Substring(endIdx + 3)
                inComment = False
            End If
            While True
                Dim startIdx As Integer = work.IndexOf("<!--", StringComparison.Ordinal)
                If startIdx < 0 Then Exit While
                Dim endIdx As Integer = work.IndexOf("-->", startIdx + 4, StringComparison.Ordinal)
                If endIdx < 0 Then
                    work = work.Substring(0, startIdx)
                    inComment = True
                    Exit While
                End If
                work = work.Substring(0, startIdx) & work.Substring(endIdx + 3)
            End While

            If String.IsNullOrWhiteSpace(work) Then Continue For

            If work.IndexOf("<ColumnDefinition", StringComparison.Ordinal) >= 0 OrElse
               work.IndexOf("<RowDefinition", StringComparison.Ordinal) >= 0 Then
                inColumnOrRowDef = True
            End If

            If work.IndexOf("x:Class", StringComparison.OrdinalIgnoreCase) >= 0 Then
                faults.Add(ScanFiles.Line("S2", relativePath, lineNo, "x:Class is forbidden in kit XAML"))
            End If
            If work.IndexOf("StaticResource Theme.", StringComparison.Ordinal) >= 0 OrElse
               work.IndexOf("StaticResource Metric.", StringComparison.Ordinal) >= 0 Then
                faults.Add(ScanFiles.Line("S2", relativePath, lineNo, "Theme/Metric key must use DynamicResource, not StaticResource"))
            End If
            If work.IndexOf("ScrollViewer.CanContentScroll=""False""", StringComparison.OrdinalIgnoreCase) >= 0 Then
                faults.Add(ScanFiles.Line("S2", relativePath, lineNo, "ScrollViewer.CanContentScroll=""False"" is forbidden"))
            End If
            If (work.IndexOf("<ScaleTransform", StringComparison.Ordinal) >= 0 OrElse
                work.IndexOf("<LayoutTransform", StringComparison.Ordinal) >= 0) AndAlso
               work.IndexOf("KitGlyph", StringComparison.Ordinal) < 0 AndAlso
               work.IndexOf("<Image", StringComparison.Ordinal) < 0 Then
                faults.Add(ScanFiles.Line("S2", relativePath, lineNo, "ScaleTransform or LayoutTransform outside glyph/image template"))
            End If

            If HexColourRx.IsMatch(work) Then
                faults.Add(ScanFiles.Line("S2", relativePath, lineNo, "hex colour literal"))
            Else
                For Each bm As Match In BrushAttrRx.Matches(work)
                    Dim v As String = bm.Groups(1).Value.Trim()
                    If v.StartsWith("{", StringComparison.Ordinal) Then Continue For
                    If String.Equals(v, "Transparent", StringComparison.OrdinalIgnoreCase) Then Continue For
                    If String.Equals(v, "{x:Null}", StringComparison.OrdinalIgnoreCase) Then Continue For
                    faults.Add(ScanFiles.Line("S2", relativePath, lineNo, $"colour literal '{v}'"))
                Next
            End If

            For Each tm As Match In TextAttrRx.Matches(work)
                Dim v As String = tm.Groups(1).Value.Trim()
                If String.IsNullOrEmpty(v) OrElse v.StartsWith("{", StringComparison.Ordinal) Then Continue For
                faults.Add(ScanFiles.Line("S2", relativePath, lineNo, $"literal text attribute '{v}'"))
            Next

            For Each gm As Match In TagTextRx.Matches(work)
                Dim txt As String = gm.Groups(1).Value.Trim()
                If Not String.IsNullOrEmpty(txt) Then
                    faults.Add(ScanFiles.Line("S2", relativePath, lineNo, $"literal text content '{txt}'"))
                End If
            Next

            If Not inColumnOrRowDef AndAlso
               work.IndexOf("probe:ProbeHint.", StringComparison.Ordinal) < 0 AndAlso
               work.IndexOf("<Path", StringComparison.Ordinal) < 0 Then
                For Each mm As Match In MetricAttrRx.Matches(work)
                    Dim v As String = mm.Groups(1).Value.Trim()
                    If v.StartsWith("{", StringComparison.Ordinal) Then Continue For
                    If String.Equals(v, "Auto", StringComparison.OrdinalIgnoreCase) OrElse
                       v.EndsWith("*", StringComparison.Ordinal) Then Continue For
                    If NonZeroNumberRx.IsMatch(v) Then
                        faults.Add(ScanFiles.Line("S2", relativePath, lineNo, $"hardcoded numeric metric '{mm.Value}'"))
                    End If
                Next
            End If

            For Each bnd As Match In BindingPathRx.Matches(work)
                Dim seg As String = bnd.Groups(1).Value
                If IsStandardBindingKeyword(seg) Then Continue For
                If Not allowedRoots.Contains(seg) Then
                    faults.Add(ScanFiles.Line("S2", relativePath, lineNo, $"binding path root '{seg}' is not a known kit member"))
                End If
            Next

            If work.IndexOf("/>", StringComparison.Ordinal) >= 0 OrElse
               work.IndexOf("</ColumnDefinition>", StringComparison.Ordinal) >= 0 OrElse
               work.IndexOf("</RowDefinition>", StringComparison.Ordinal) >= 0 Then
                inColumnOrRowDef = False
            End If
        Next
        Return faults
    End Function

    Friend Shared Function ScanS3(relativePath As String, lines As String()) As List(Of String)
        Dim faults As New List(Of String)()
        Dim formNames As HashSet(Of String) = GetFormTypeNames()
        Dim createRanges = FindCreateLambdaLineRanges(lines)

        For i As Integer = 0 To lines.Length - 1
            Dim ln As String = lines(i)
            Dim lineNo As Integer = i + 1
            Dim code As String = ScanFiles.Code(ln)

            If Regex.IsMatch(code, "\bMy\.Forms\b") Then
                faults.Add(ScanFiles.Line("S3", relativePath, lineNo, "My.Forms is forbidden in declarations"))
            Else
                For Each fn As String In formNames
                    If Regex.IsMatch(code, "\b" & Regex.Escape(fn) & "\b") Then
                        faults.Add(ScanFiles.Line("S3", relativePath, lineNo, $"WinForms Form type '{fn}' is forbidden in declarations"))
                        Exit For
                    End If
                Next
            End If

            If ControlsNsRx.IsMatch(code) AndAlso Not IsLineInRanges(lineNo, createRanges) Then
                faults.Add(ScanFiles.Line("S3", relativePath, lineNo, "UI control namespace outside a Create lambda"))
            End If

            If SharedModelRx.IsMatch(code) Then
                faults.Add(ScanFiles.Line("S3", relativePath, lineNo, "Shared field holding a UI kit descriptor type"))
            End If

            ' Cyrillic literal must only be passed to Localization.T( or Localization.TF(
            Dim active As String = If(FindCommentStart(ln) >= 0, ln.Substring(0, FindCommentStart(ln)), ln)
            If CyrillicRx.IsMatch(active) Then
                For Each lit As String In ScanFiles.Literals(active)
                    If Not CyrillicRx.IsMatch(lit) Then Continue For
                    Dim quoted As String = """" & lit.Replace("""", """""") & """"
                    Dim idx As Integer = active.IndexOf(quoted, StringComparison.Ordinal)
                    Dim before As String = If(idx > 0, active.Substring(0, idx).TrimEnd(), "")
                    If Not (before.EndsWith("Localization.T(", StringComparison.Ordinal) OrElse
                            before.EndsWith("Localization.TF(", StringComparison.Ordinal) OrElse
                            before.EndsWith("T(", StringComparison.Ordinal) OrElse
                            before.EndsWith("TF(", StringComparison.Ordinal)) Then
                        faults.Add(ScanFiles.Line("S3", relativePath, lineNo, "Cyrillic literal outside Localization.T/TF"))
                        Exit For
                    End If
                Next
            End If
        Next
        Return faults
    End Function

    Friend Shared Function ScanS4(relativePath As String, lines As String()) As List(Of String)
        Dim faults As New List(Of String)()
        If relativePath.EndsWith(".vbproj", StringComparison.OrdinalIgnoreCase) Then
            For i As Integer = 0 To lines.Length - 1
                Dim ln As String = lines(i)
                If ln.IndexOf("UiKit", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                   ln.IndexOf("Ui\Viewer", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                   ln.IndexOf("Ui/Viewer", StringComparison.OrdinalIgnoreCase) >= 0 Then
                    faults.Add(ScanFiles.Line("S4", relativePath, i + 1, "net48 project references kit or viewer UI path"))
                End If
            Next
            Return faults
        End If

        Dim firstIdx As Integer = -1
        Dim lastIdx As Integer = -1
        For i As Integer = 0 To lines.Length - 1
            Dim trimmed As String = lines(i).Trim()
            If trimmed.Length = 0 OrElse trimmed.StartsWith("'", StringComparison.Ordinal) Then Continue For
            If firstIdx < 0 Then firstIdx = i
            lastIdx = i
        Next

        If firstIdx < 0 Then
            faults.Add(ScanFiles.Line("S4", relativePath, 1, "file is empty; missing #If Not NETFRAMEWORK Then"))
            Return faults
        End If
        If Not String.Equals(lines(firstIdx).Trim(), "#If Not NETFRAMEWORK Then", StringComparison.Ordinal) Then
            faults.Add(ScanFiles.Line("S4", relativePath, firstIdx + 1, "first non-comment line must be '#If Not NETFRAMEWORK Then'"))
        End If
        If Not String.Equals(lines(lastIdx).Trim(), "#End If", StringComparison.Ordinal) Then
            faults.Add(ScanFiles.Line("S4", relativePath, lastIdx + 1, "last non-comment line must be '#End If'"))
        End If
        Return faults
    End Function

    Friend Shared Function ScanS5(relativePath As String, lines As String()) As List(Of String)
        Dim faults As New List(Of String)()
        For Each hit As ScanHit In ScanFiles.LambdaBodies(lines, Nothing, relativePath)
            If AllowedIoLambdas.Contains(hit.Member) Then Continue For
            Dim m = IoCallRx.Match(hit.Text)
            If m.Success Then
                faults.Add(ScanFiles.Line("S5", relativePath, hit.LineNumber,
                    $"I/O call '{m.Value}' inside non-I/O lambda '.{hit.Member}'"))
            End If
        Next
        Return faults
    End Function

    Friend Shared Function ScanS6(relativePath As String, lines As String()) As List(Of String)
        Dim faults As New List(Of String)()
        If relativePath.EndsWith(".vb", StringComparison.OrdinalIgnoreCase) Then
            For Each hit As ScanHit In ScanFiles.LambdaBodies(lines, NoDialogLambdas, relativePath)
                Dim m = DialogCallRx.Match(hit.Text)
                If m.Success Then
                    faults.Add(ScanFiles.Line("S6", relativePath, hit.LineNumber,
                        $"dialog call '{m.Value}' inside '.{hit.Member}' lambda"))
                End If
            Next
            For i As Integer = 0 To lines.Length - 1
                Dim code As String = ScanFiles.Code(lines(i))
                Dim m = ForbiddenHostRx.Match(code)
                If m.Success Then
                    If String.Equals(m.Value, "ElementHost", StringComparison.Ordinal) AndAlso
                       code.IndexOf("ElementHost.EnableModelessKeyboardInterop(", StringComparison.Ordinal) >= 0 Then
                        Continue For
                    End If
                    faults.Add(ScanFiles.Line("S6", relativePath, i + 1, $"forbidden WinForms/dialog call '{m.Value}'"))
                End If
            Next
        Else
            For i As Integer = 0 To lines.Length - 1
                Dim m = ForbiddenHostRx.Match(lines(i))
                If m.Success Then
                    faults.Add(ScanFiles.Line("S6", relativePath, i + 1, $"forbidden host element '{m.Value}'"))
                End If
            Next
        End If
        Return faults
    End Function

    Private Shared Function DeclarationFiles() As List(Of String)
        Dim result As New List(Of String)()
        result.AddRange(ScanFiles.Under("src/Ui", ".vb"))
        result.AddRange(ScanFiles.Under("src/FastMediaSorterCompanion/Ui", ".vb"))
        Return result
    End Function

    Private Shared Function FindCommentStart(line As String) As Integer
        Dim inStr As Boolean = False
        For i As Integer = 0 To line.Length - 1
            If line(i) = """"c Then
                inStr = Not inStr
            ElseIf Not inStr AndAlso line(i) = "'"c Then
                Return i
            End If
        Next
        Return -1
    End Function

    Private Shared Function FindCreateLambdaLineRanges(lines As String()) As List(Of Tuple(Of Integer, Integer))
        Dim ranges As New List(Of Tuple(Of Integer, Integer))()
        For Each hit As ScanHit In ScanFiles.LambdaBodies(lines, {"Create"})
            Dim lineCount As Integer = Math.Max(1, hit.Text.Split(ControlChars.Lf).Length)
            ranges.Add(Tuple.Create(hit.LineNumber, hit.LineNumber + lineCount))
        Next
        Return ranges
    End Function

    Private Shared Function IsLineInRanges(lineNo As Integer, ranges As List(Of Tuple(Of Integer, Integer))) As Boolean
        For Each r In ranges
            If lineNo >= r.Item1 AndAlso lineNo <= r.Item2 Then Return True
        Next
        Return False
    End Function

    Private Shared Function GetFormTypeNames() As HashSet(Of String)
        If _cachedFormNames IsNot Nothing Then Return _cachedFormNames
        Dim names As New HashSet(Of String)(StringComparer.Ordinal)
        Dim classRx As New Regex("^\s*(?:Public|Friend|Private)?\s*(?:Partial\s+)?(?:NotInheritable\s+)?Class\s+([A-Za-z_][A-Za-z0-9_]*)", RegexOptions.IgnoreCase)
        Dim inheritsFormRx As New Regex("^\s*Inherits\s+.*Form\b", RegexOptions.IgnoreCase)
        For Each rel As String In ScanFiles.Under("src", ".vb")
            Dim lines = ScanFiles.Lines(rel)
            For i As Integer = 0 To lines.Length - 2
                Dim m = classRx.Match(lines(i))
                If m.Success AndAlso inheritsFormRx.IsMatch(lines(i + 1)) Then
                    names.Add(m.Groups(1).Value)
                End If
            Next
        Next
        _cachedFormNames = names
        Return names
    End Function

    Private Shared Function GetAllowedBindingRoots() As HashSet(Of String)
        If _cachedAllowedBindingRoots IsNot Nothing Then Return _cachedAllowedBindingRoots
        Dim roots As New HashSet(Of String)(StringComparer.Ordinal)
        Dim asm As Assembly = GetType(WindowSpec).Assembly
        For Each t As Type In asm.GetTypes()
            Dim ns As String = If(t.Namespace, "")
            If ns.StartsWith("Fms.UiKit.", StringComparison.Ordinal) Then
                For Each p As PropertyInfo In t.GetProperties(BindingFlags.Public Or BindingFlags.NonPublic Or BindingFlags.Instance Or BindingFlags.Static)
                    roots.Add(p.Name)
                Next
            End If
        Next
        ' WPF properties bound via RelativeSource to controls, including ancestor MenuItems.
        For Each wpfProp As String In {
            "ActualWidth", "ActualHeight", "Width", "Height", "Text", "Content", "Header", "ToolTip",
            "IsEnabled", "IsChecked", "IsSelected", NameOf(System.Windows.Controls.MenuItem.IsHighlighted),
            "IsFocused", "IsKeyboardFocused", "IsMouseOver",
            "Visibility", "Background", "Foreground", "BorderBrush", "BorderThickness", "Padding", "Margin",
            "FontSize", "FontWeight", "FontFamily", "HorizontalContentAlignment", "VerticalContentAlignment",
            "Orientation", "PlacementTarget", "TemplatedParent", "DataContext", "Tag", "Command", "CommandParameter",
            "Value", "Minimum", "Maximum", "ItemsSource", "SelectedItem", "SelectedValue", "Items", "Count"
        }
            roots.Add(wpfProp)
        Next
        _cachedAllowedBindingRoots = roots
        Return roots
    End Function

    Private Shared Function IsStandardBindingKeyword(seg As String) As Boolean
        Select Case seg
            Case "RelativeSource", "ElementName", "Source", "Mode", "Converter", "ConverterParameter",
                 "UpdateSourceTrigger", "StringFormat", "FallbackValue", "TargetNullValue", "NotifyOnValidationError",
                 "ValidatesOnDataErrors", "ValidatesOnExceptions", "BindsDirectlyToSource", "IsAsync", "Delay",
                 "OneWay", "TwoWay", "OneTime", "OneWayToSource", "Default", "Self", "TemplatedParent", "FindAncestor"
                Return True
            Case Else
                Return False
        End Select
    End Function

    Private Shared Sub Report(faults As IReadOnlyList(Of String))
        If faults.Count = 0 Then Return
        Dim shown = faults.Take(40).ToList()
        Dim msg As String = String.Join(Environment.NewLine, shown)
        If faults.Count > 40 Then
            msg &= Environment.NewLine & $".. and {faults.Count - 40} more ({faults.Count} total)"
        End If
        Assert.Fail(msg)
    End Sub

End Class
