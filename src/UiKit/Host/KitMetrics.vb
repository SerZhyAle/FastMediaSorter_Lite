Namespace Host

    ''' <summary>Every size the templates use, in units, ALREADY multiplied by M (interface scale x Windows text
    ''' size). The display scale is applied by WPF. Mutable only while the host fills it.</summary>
    Public NotInheritable Class KitMetrics
        Public Property Factor As Double
        Public Property Profile As KitProfile
        Public Property Text As Double
        Public Property TextSmall As Double
        Public Property ControlHeight As Double
        Public Property RowHeight As Double
        Public Property EditorRowHeight As Double
        Public Property GroupHeaderHeight As Double
        Public Property CheckSize As Double
        Public Property Glyph As Double
        Public Property HeaderGlyph As Double
        Public Property Gap As Double
        Public Property GroupGap As Double
        Public Property ButtonPadX As Double
        Public Property AnswerMinWidth As Double
        Public Property Radius As Double
        Public Property Border As Double
        Public Property RailIndent As Double
        Public Property TargetMin As Double
        Public Property RailInset As Double
        Public Property RailMinWidth As Double
        Public Property RailDefaultWidth As Double
        Public Property RailMaxWidth As Double
        Public Property HeadHeight As Double
        Public Property Gutter As Double
        Public Property Hair2 As Double
        Public Property TitleText As Double
        Public Property TitleLine As Double
        Public Property ProgressWidth As Double
        Public Property ProgressHeight As Double
        Public Property HeadingGap As Double
        Public Property PurposeWrap As Double
        Public Property RowMaxWidth As Double
        Public Property EditorMaxWidth As Double
        Public Property PathMaxWidth As Double
        Public Property NumberWidth As Double
        Public Property SpinWidth As Double
        Public Property KeyBoxMinWidth As Double
        Public Property KeyCapHeight As Double
        Public Property KeyCapMinWidth As Double
        Public Property RowIndent As Double
        Public Property MultiLineMinHeight As Double
        Public Property GroupGutter As Double
        Public Property FlowColumnEditors As Double
        Public Property FlowColumnChecks As Double
        Public Property FlowGap As Double
        Public Property ShortEditorMax As Double
        Public Property ListHeaderHeight As Double
        Public Property MenuRowHeight As Double
        Public Property MenuMinWidth As Double
        Public Property CommandBarHeight As Double
        Public Property ToolbarGap As Double
        Public Property ToolbarPadX As Double
        Public Property PrimaryGap As Double
        Public Property DestructiveGap As Double
        Public Property SeparatorHeight As Double
        Public Property SeparatorPad As Double
        Public Property FilterWidth As Double
        Public Property StateColumnWidth As Double
        Public Property DetailsBesideWidth As Double
        Public Property DetailsBesideMinPage As Double
        Public Property PlaceholderHeight As Double
        Public Property TipMaxWidth As Double
        Public Property TipPadX As Double
        Public Property TipPadY As Double
        Public Property DialogNarrow As Double
        Public Property DialogMedium As Double
        Public Property DialogWide As Double
        Public Property DialogPad As Double
        Public Property AnswerRowHeight As Double
        Public Property AnswerGap As Double
        Public Property ChipHeight As Double
        Public Property BannerLine As Double

        Public Shared Function ForProfile(profile As KitProfile, factor As Double) As KitMetrics
            Dim f As Double = If(factor > 0.0, factor, 1.0)
            Dim m As New KitMetrics With {
                .Factor = f,
                .Profile = profile,
                .Text = 12.0 * f,
                .TextSmall = 12.0 * f,
                .ControlHeight = If(profile = KitProfile.Ordinary, 32.0, 24.0) * f,
                .RowHeight = If(profile = KitProfile.Ordinary, 32.0, 20.0) * f,
                .EditorRowHeight = If(profile = KitProfile.Ordinary, 32.0, 28.0) * f,
                .GroupHeaderHeight = If(profile = KitProfile.Ordinary, 32.0, 24.0) * f,
                .CheckSize = If(profile = KitProfile.Ordinary, 16.0, 14.0) * f,
                .Glyph = 16.0 * f,
                .HeaderGlyph = 20.0 * f,
                .Gap = 8.0 * f,
                .GroupGap = 4.0 * f,
                .ButtonPadX = 8.0 * f,
                .AnswerMinWidth = 72.0 * f,
                .Radius = If(profile = KitProfile.Ordinary, 4.0, 2.0) * f,
                .Border = 1.0,
                .RailIndent = 12.0 * f,
                .TargetMin = 20.0 * f,
                .RailInset = 4.0 * f,
                .RailMinWidth = 176.0 * f,
                .RailDefaultWidth = 216.0 * f,
                .RailMaxWidth = 320.0 * f,
                .HeadHeight = If(profile = KitProfile.Ordinary, 40.0, 32.0) * f,
                .Gutter = 12.0 * f,
                .Hair2 = 2.0 * f,
                .TitleText = 15.0 * f,
                .TitleLine = 20.0 * f,
                .ProgressWidth = 120.0 * f,
                .ProgressHeight = 8.0 * f,
                .HeadingGap = 6.0 * f,
                .PurposeWrap = 200.0 * f,
                .RowMaxWidth = 832.0 * f,
                .EditorMaxWidth = 240.0 * f,
                .PathMaxWidth = 420.0 * f,
                .NumberWidth = 72.0 * f,
                .SpinWidth = 16.0 * f,
                .KeyBoxMinWidth = 160.0 * f,
                .KeyCapHeight = If(profile = KitProfile.Ordinary, 24.0, 18.0) * f,
                .KeyCapMinWidth = If(profile = KitProfile.Ordinary, 24.0, 18.0) * f,
                .RowIndent = 22.0 * f,
                .MultiLineMinHeight = 56.0 * f,
                .GroupGutter = 12.0 * f,
                .FlowColumnEditors = 520.0 * f,
                .FlowColumnChecks = 300.0 * f,
                .FlowGap = 24.0 * f,
                .ShortEditorMax = 160.0 * f,
                .ListHeaderHeight = 24.0 * f,
                .MenuRowHeight = 24.0 * f,
                .MenuMinWidth = 176.0 * f,
                .CommandBarHeight = 28.0 * f,
                .ToolbarGap = 2.0 * f,
                .ToolbarPadX = 6.0 * f,
                .PrimaryGap = 8.0 * f,
                .DestructiveGap = 16.0 * f,
                .SeparatorHeight = 16.0 * f,
                .SeparatorPad = 6.0 * f,
                .FilterWidth = 176.0 * f,
                .StateColumnWidth = 24.0 * f,
                .DetailsBesideWidth = 320.0 * f,
                .DetailsBesideMinPage = 900.0 * f,
                .PlaceholderHeight = 28.0 * f,
                .TipMaxWidth = 480.0 * f,
                .TipPadX = 6.0 * f,
                .TipPadY = 2.0 * f,
                .DialogNarrow = 400.0 * f,
                .DialogMedium = 480.0 * f,
                .DialogWide = 640.0 * f,
                .DialogPad = 12.0 * f,
                .AnswerRowHeight = 40.0 * f,
                .AnswerGap = 8.0 * f,
                .ChipHeight = 32.0 * f,
                .BannerLine = 2.0 * f
            }
            Return m
        End Function
    End Class

End Namespace
