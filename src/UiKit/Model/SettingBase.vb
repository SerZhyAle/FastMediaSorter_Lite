Imports System.Globalization

Namespace Model

    Public Enum ApplyMode
        AtOnce = 0   ' Write runs on every committed edit (G22: reversible options)
        Draft = 1    ' the value waits in the row until its draft set is applied
    End Enum

    ''' <summary>What every row has. Adding an option is adding one object of a derived type.</summary>
    Public MustInherit Class SettingBase
        Protected Sub New(id As String, caption As String)
            Me.Id = id
            Me.Caption = caption
        End Sub

        Public ReadOnly Property Id As String             ' today's row id (KIT_API 2.7); also the automation id and the default help anchor
        Public ReadOnly Property Caption As String
        Public Property Description As String             ' always visible, full text, under the row (G26)
        Public Property Keywords As String()              ' extra search words, already localized
        Public Property Glyph As String
        Public Property HelpAnchor As String              ' Nothing = Id
        Public Property Key As String                     ' the stored value name
        Public Property Part As String
        Public Property Availability As Func(Of Availability)
        Public Property VisibleWhen As Func(Of Boolean)
        Public Property EnabledWhen As Func(Of Boolean)
        Public Property DisabledReason As Func(Of String) ' shown in place of the description while disabled
        Public Property Apply As ApplyMode = ApplyMode.AtOnce
        Public Property DraftSet As String                ' id of a DraftSet of the page when Apply = Draft
        Public Property Command As KitCommand             ' at most ONE command on the editor line

        ''' <summary>The declared allowlist of "Export all settings": True = this row's value goes into the file and may
        ''' be read back from one. Never True by itself: a row that holds a window position, a found program copy, a
        ''' cache, a history or a password is simply not declared. A path row, a secret row, a draft row and a custom row
        ''' never take part, whatever is declared. See <see cref="SettingsExport"/>.</summary>
        Public Property Portable As Boolean

        ''' <summary>How this row takes part in an export and an import; Nothing = it takes no part.</summary>
        Friend Overridable Function TransferAdapter() As TransferAdapter
            Return Nothing
        End Function

        Friend Overridable Function DefaultText() As String
            Return ""
        End Function

        Friend Overridable Function CreateRowModel(scope As Rows.RowScope) As Rows.RowModel
            Return Nothing
        End Function

        ''' <summary>What a page reset would do to this row; Nothing = the row takes no part (no stated default, no
        ''' read or write, or it already holds its default).</summary>
        Friend Overridable Function PlanReset(words As Host.IKitResetStrings) As PageResetEntry
            Return Nothing
        End Function
    End Class

    Public MustInherit Class ValueSetting(Of T)
        Inherits SettingBase

        Protected Sub New(id As String, caption As String)
            MyBase.New(id, caption)
        End Sub

        Public Property Read As Func(Of T)                ' the storage binding: read ..
        Public Property Write As Action(Of T)             ' .. and write
        Public Property Validate As Func(Of T, String)    ' Nothing or "" = valid; otherwise the message shown at the row
        Public Property DefaultValue As Func(Of T)        ' for the inventory and a reset; Nothing = not stated

        Friend Overrides Function DefaultText() As String
            If DefaultValue Is Nothing Then Return ""
            Dim v As T = DefaultValue.Invoke()
            If v Is Nothing Then Return ""
            Return Convert.ToString(v, CultureInfo.InvariantCulture)
        End Function

        Friend Overrides Function PlanReset(words As Host.IKitResetStrings) As PageResetEntry
            If DefaultValue Is Nothing OrElse Read Is Nothing OrElse Write Is Nothing Then Return Nothing
            Dim current As T = Read.Invoke()
            Dim target As T = DefaultValue.Invoke()
            If SameValue(current, target) Then Return Nothing

            Dim writeValue As Action(Of T) = Write
            Dim readValue As Func(Of T) = Read
            Return New PageResetEntry(Id, Caption,
                                      ResetText(current, words), ResetText(target, words),
                                      Sub() writeValue.Invoke(target),
                                      Sub() writeValue.Invoke(current),
                                      Function() SameValue(readValue.Invoke(), target))
        End Function

        Friend Overrides Function TransferAdapter() As TransferAdapter
            If Not Portable OrElse Apply <> ApplyMode.AtOnce OrElse Read Is Nothing OrElse Write Is Nothing Then Return Nothing
            Dim t As Type = GetType(T)
            Dim kind As TransferKind
            If t Is GetType(Boolean) Then
                kind = TransferKind.Flag
            ElseIf t Is GetType(String) Then
                kind = TransferKind.Text
            ElseIf t Is GetType(Integer) OrElse t Is GetType(Integer?) Then
                kind = TransferKind.Whole
            ElseIf t Is GetType(Decimal) Then
                kind = TransferKind.Number
            Else
                Return Nothing
            End If

            Dim readValue As Func(Of T) = Read
            Dim writeValue As Action(Of T) = Write
            Dim defaultValue As Func(Of T) = Me.DefaultValue
            Dim defaultObject As Func(Of Object) = Nothing
            If defaultValue IsNot Nothing Then defaultObject = Function() CObj(defaultValue.Invoke())
            Return New TransferAdapter(
                Me, kind, t Is GetType(Integer?),
                Function() CObj(readValue.Invoke()),
                Sub(v) writeValue.Invoke(DirectCast(v, T)),
                defaultObject,
                Function(a, b) SameValue(DirectCast(a, T), DirectCast(b, T)),
                Function(v)
                    Dim fitted As T = DirectCast(v, T)
                    Dim note As String = Nothing
                    Dim ok As Boolean = False
                    Try
                        ok = TransferFit(fitted, note)
                    Catch
                        ok = False
                    End Try
                    Return New TransferFitResult(ok, CObj(fitted), note)
                End Function,
                Function(v, words) ResetText(DirectCast(v, T), words))
        End Function

        ''' <summary>Whether a value read from a file may be written to this row: False = refused (<paramref name="note"/>
        ''' says why, or Nothing); True = written, possibly changed to the nearest allowed value (the note then says so).
        ''' The base refuses what the row's own Validate refuses.</summary>
        Friend Overridable Function TransferFit(ByRef value As T, ByRef note As String) As Boolean
            If Validate Is Nothing Then Return True
            Dim message As String = Validate.Invoke(value)
            If String.IsNullOrEmpty(message) Then Return True
            note = message
            Return False
        End Function

        ''' <summary>Whether two values are the same setting; an absent text and an empty one are the same.</summary>
        Friend Overridable Function SameValue(a As T, b As T) As Boolean
            Dim sa As String = TryCast(CObj(a), String)
            Dim sb As String = TryCast(CObj(b), String)
            If sa IsNot Nothing OrElse sb IsNot Nothing OrElse (GetType(T) Is GetType(String)) Then
                Return String.Equals(If(sa, ""), If(sb, ""), StringComparison.Ordinal)
            End If
            Return EqualityComparer(Of T).Default.Equals(a, b)
        End Function

        ''' <summary>The value as the confirmation list shows it; a row type with its own display overrides this.</summary>
        Friend Overridable Function ResetText(value As T, words As Host.IKitResetStrings) As String
            If value Is Nothing Then Return words.ValueEmpty
            Dim flag As Object = CObj(value)
            If TypeOf flag Is Boolean Then Return If(CBool(flag), words.ValueOn, words.ValueOff)
            Dim text As String = Convert.ToString(value, CultureInfo.CurrentCulture)
            Return If(String.IsNullOrEmpty(text), words.ValueEmpty, text)
        End Function
    End Class

End Namespace
