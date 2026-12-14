Imports Sza.UiKit.Model

Namespace Rows

    Friend NotInheritable Class RowModelFactory

        Private Sub New()
        End Sub

        ''' <summary>The ONE place that maps a descriptor type to its row model. A kind the factory does not know throws.</summary>
        Friend Shared Function Create(setting As SettingBase, scope As RowScope) As RowModel
            If setting Is Nothing Then Throw New ArgumentNullException(NameOf(setting))
            If scope Is Nothing Then Throw New ArgumentNullException(NameOf(scope))

            Dim own As RowModel = setting.CreateRowModel(scope)
            If own IsNot Nothing Then Return own

            Dim boolSet = TryCast(setting, BoolSetting)
            If boolSet IsNot Nothing Then Return New BoolRowModel(boolSet, scope)

            Dim choiceSet = TryCast(setting, ChoiceSetting)
            If choiceSet IsNot Nothing Then
                If choiceSet.Style = ChoiceStyle.Radio Then Return New RadioRowModel(choiceSet, scope)
                Return New ChoiceRowModel(choiceSet, scope)
            End If

            Dim textSet = TryCast(setting, TextSetting)
            If textSet IsNot Nothing Then Return New TextRowModel(textSet, scope)

            Dim sliderSet = TryCast(setting, SliderSetting)
            If sliderSet IsNot Nothing Then Return New SliderRowModel(sliderSet, scope)

            Dim numberSet = TryCast(setting, NumberSetting)
            If numberSet IsNot Nothing Then Return New NumberRowModel(numberSet, scope)

            Dim rangeSet = TryCast(setting, NumberRangeSetting)
            If rangeSet IsNot Nothing Then Return New NumberRangeRowModel(rangeSet, scope)

            Dim decimalSet = TryCast(setting, DecimalSetting)
            If decimalSet IsNot Nothing Then Return New DecimalRowModel(decimalSet, scope)

            Dim optNumberSet = TryCast(setting, OptionalNumberSetting)
            If optNumberSet IsNot Nothing Then Return New OptionalNumberRowModel(optNumberSet, scope)

            Dim timeSet = TryCast(setting, TimeSetting)
            If timeSet IsNot Nothing Then Return New TimeRowModel(timeSet, scope)

            Dim durationSet = TryCast(setting, DurationSetting)
            If durationSet IsNot Nothing Then Return New DurationRowModel(durationSet, scope)

            Dim pathSet = TryCast(setting, PathSetting)
            If pathSet IsNot Nothing Then Return New PathRowModel(pathSet, scope)

            Dim secretSet = TryCast(setting, SecretSetting)
            If secretSet IsNot Nothing Then Return New SecretRowModel(secretSet, scope)

            Dim shortcutSet = TryCast(setting, ShortcutSetting)
            If shortcutSet IsNot Nothing Then Return New ShortcutRowModel(shortcutSet, scope)

            Dim infoSet = TryCast(setting, InfoSetting)
            If infoSet IsNot Nothing Then Return New InfoRowModel(infoSet, scope)

            Dim stateSet = TryCast(setting, StateSetting)
            If stateSet IsNot Nothing Then Return New StateRowModel(stateSet, scope)

            Dim stepSet = TryCast(setting, StepSetting)
            If stepSet IsNot Nothing Then Return New StepRowModel(stepSet, scope)

            Dim actionSet = TryCast(setting, ActionSetting)
            If actionSet IsNot Nothing Then Return New ActionRowModel(actionSet, scope)

            Dim linkSet = TryCast(setting, LinkSetting)
            If linkSet IsNot Nothing Then Return New LinkRowModel(linkSet, scope)

            Dim customSet = TryCast(setting, CustomSetting)
            If customSet IsNot Nothing Then Return New CustomRowModel(customSet, scope)

            Dim listSet = TryCast(setting, ListSetting)
            If listSet IsNot Nothing Then Return New ListRowModel(listSet, scope)

            Dim meterSet = TryCast(setting, LevelMeterSetting)
            If meterSet IsNot Nothing Then Return New LevelMeterRowModel(meterSet, scope)

            Dim choiceTableSet = TryCast(setting, ChoiceTableSetting)
            If choiceTableSet IsNot Nothing Then Return New ChoiceTableRowModel(choiceTableSet, scope)

            Throw New NotSupportedException("No row model for " & setting.GetType().Name)
        End Function

    End Class

End Namespace
