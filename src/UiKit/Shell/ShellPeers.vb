Imports System.Windows
Imports System.Windows.Automation
Imports System.Windows.Automation.Peers
Imports System.Windows.Automation.Provider

Namespace Shell

    Friend NotInheritable Class NavRailPeer
        Inherits ListBoxAutomationPeer

        Friend Sub New(owner As NavRail)
            MyBase.New(owner)
        End Sub

        Protected Overrides Function GetAutomationIdCore() As String
            Return "nav"
        End Function

        Protected Overrides Function GetNameCore() As String
            Dim explicitName As String = AutomationProperties.GetName(Owner)
            If Not String.IsNullOrEmpty(explicitName) Then Return explicitName
            Return MyBase.GetNameCore()
        End Function

        Protected Overrides Function GetAutomationControlTypeCore() As AutomationControlType
            Return AutomationControlType.List
        End Function

        Protected Overrides Function CreateItemAutomationPeer(item As Object) As ItemAutomationPeer
            Dim row As NavRailRow = TryCast(item, NavRailRow)
            If row IsNot Nothing Then
                Return New NavRailItemPeer(row, Me)
            End If
            Return MyBase.CreateItemAutomationPeer(item)
        End Function

    End Class

    Friend NotInheritable Class NavRailItemPeer
        Inherits ListBoxItemAutomationPeer
        Implements IInvokeProvider
        Implements ISelectionItemProvider
        Implements IExpandCollapseProvider

        Private ReadOnly _row As NavRailRow
        Private ReadOnly _parent As NavRailPeer

        Friend Sub New(row As NavRailRow, parent As NavRailPeer)
            MyBase.New(row, parent)
            _row = row
            _parent = parent
        End Sub

        Protected Overrides Function GetAutomationIdCore() As String
            Return If(_row IsNot Nothing, _row.Id, "")
        End Function

        Protected Overrides Function GetNameCore() As String
            If _row Is Nothing Then Return ""
            If _row.Kind = RailRowKind.Jump Then
                Dim rail As NavRail = TryCast(_parent.Owner, NavRail)
                Dim opensText As String = Nothing
                If rail IsNot Nothing Then
                    Dim win As KitWindow = TryCast(Window.GetWindow(rail), KitWindow)
                    If win IsNot Nothing AndAlso win.Host IsNot Nothing AndAlso win.Host.Strings IsNot Nothing Then
                        opensText = win.Host.Strings.OpensWindow
                    End If
                End If
                If String.IsNullOrEmpty(opensText) AndAlso KitApp.Host IsNot Nothing AndAlso KitApp.Host.Strings IsNot Nothing Then
                    opensText = KitApp.Host.Strings.OpensWindow
                End If
                If Not String.IsNullOrEmpty(opensText) Then
                    Return _row.Caption & ", " & opensText
                End If
            End If
            Return _row.Caption
        End Function

        Protected Overrides Function GetAutomationControlTypeCore() As AutomationControlType
            If _row IsNot Nothing AndAlso _row.Kind = RailRowKind.Heading Then
                Return If(_row.IsCollapsible, AutomationControlType.ListItem, AutomationControlType.Text)
            End If
            Return AutomationControlType.ListItem
        End Function

        Protected Overrides Function GetItemStatusCore() As String
            If _row Is Nothing Then Return ""
            If _row.Kind = RailRowKind.Page OrElse _row.Kind = RailRowKind.ChildPage Then
                Dim parts As New List(Of String)(2)
                If Not String.IsNullOrEmpty(_row.Badge) Then parts.Add(_row.Badge)
                If Not String.IsNullOrEmpty(_row.Reason) Then parts.Add(_row.Reason)
                Return String.Join(" ", parts)
            End If
            Return ""
        End Function

        Protected Overrides Function GetHelpTextCore() As String
            If _row Is Nothing Then Return ""
            If _row.Kind = RailRowKind.Hit Then
                If Not String.IsNullOrEmpty(_row.Reason) Then Return _row.Reason
                If Not String.IsNullOrEmpty(_row.DetailGroup) Then
                    Return _row.DetailPage & " " & _row.DetailGroup
                End If
                Return If(_row.DetailPage, "")
            End If
            Return MyBase.GetHelpTextCore()
        End Function

        Public Overrides Function GetPattern(patternInterface As PatternInterface) As Object
            If _row Is Nothing Then Return MyBase.GetPattern(patternInterface)
            Select Case _row.Kind
                Case RailRowKind.Heading
                    If _row.IsCollapsible AndAlso patternInterface = PatternInterface.ExpandCollapse Then
                        Return Me
                    End If
                    If patternInterface = PatternInterface.SelectionItem OrElse
                       patternInterface = PatternInterface.Invoke OrElse
                       patternInterface = PatternInterface.ExpandCollapse Then
                        Return Nothing
                    End If
                Case RailRowKind.Jump, RailRowKind.Hit
                    If patternInterface = PatternInterface.Invoke Then Return Me
                    If patternInterface = PatternInterface.SelectionItem Then Return Nothing
                Case RailRowKind.Page, RailRowKind.ChildPage
                    If patternInterface = PatternInterface.SelectionItem Then Return Me
                    If patternInterface = PatternInterface.Invoke Then Return Nothing
            End Select
            Return MyBase.GetPattern(patternInterface)
        End Function

        Public Sub Invoke() Implements IInvokeProvider.Invoke
            Dim rail As NavRail = TryCast(_parent.Owner, NavRail)
            If rail IsNot Nothing AndAlso _row IsNot Nothing Then
                rail.Activate(_row)
            End If
        End Sub

        Public ReadOnly Property IsSelected As Boolean Implements ISelectionItemProvider.IsSelected
            Get
                Return _row IsNot Nothing AndAlso _row.IsOpen
            End Get
        End Property

        Public ReadOnly Property SelectionContainer As IRawElementProviderSimple Implements ISelectionItemProvider.SelectionContainer
            Get
                Return ProviderFromPeer(_parent)
            End Get
        End Property

        Public Sub SelectItem() Implements ISelectionItemProvider.Select
            Dim rail As NavRail = TryCast(_parent.Owner, NavRail)
            If rail IsNot Nothing AndAlso _row IsNot Nothing Then
                rail.Activate(_row)
            End If
        End Sub

        Public Sub AddToSelection() Implements ISelectionItemProvider.AddToSelection
            SelectItem()
        End Sub

        Public Sub RemoveFromSelection() Implements ISelectionItemProvider.RemoveFromSelection
        End Sub

        Public ReadOnly Property ExpandCollapseState As ExpandCollapseState Implements IExpandCollapseProvider.ExpandCollapseState
            Get
                If _row IsNot Nothing AndAlso _row.Kind = RailRowKind.Heading AndAlso _row.IsCollapsible Then
                    Return If(_row.IsExpanded, ExpandCollapseState.Expanded, ExpandCollapseState.Collapsed)
                End If
                Return ExpandCollapseState.LeafNode
            End Get
        End Property

        Public Sub Expand() Implements IExpandCollapseProvider.Expand
            Dim rail As NavRail = TryCast(_parent.Owner, NavRail)
            If rail IsNot Nothing AndAlso _row IsNot Nothing AndAlso _row.Kind = RailRowKind.Heading AndAlso _row.IsCollapsible Then
                rail.RequestSectionExpanded(_row, True)
            End If
        End Sub

        Public Sub Collapse() Implements IExpandCollapseProvider.Collapse
            Dim rail As NavRail = TryCast(_parent.Owner, NavRail)
            If rail IsNot Nothing AndAlso _row IsNot Nothing AndAlso _row.Kind = RailRowKind.Heading AndAlso _row.IsCollapsible Then
                rail.RequestSectionExpanded(_row, False)
            End If
        End Sub

    End Class

    Friend NotInheritable Class StatusBandPeer
        Inherits FrameworkElementAutomationPeer

        Friend Property LiveRegionCount As Integer

        Friend Sub New(owner As StatusBand)
            MyBase.New(owner)
        End Sub

        Friend Sub NotifyLiveRegionChanged()
            LiveRegionCount += 1
            RaiseAutomationEvent(AutomationEvents.LiveRegionChanged)
        End Sub

        Protected Overrides Function GetAutomationIdCore() As String
            Return "status"
        End Function

        Protected Overrides Function GetNameCore() As String
            Dim band As StatusBand = TryCast(Owner, StatusBand)
            Return If(band IsNot Nothing AndAlso band.Text IsNot Nothing, band.Text, "")
        End Function

        Protected Overrides Function GetLiveSettingCore() As AutomationLiveSetting
            Return AutomationLiveSetting.Polite
        End Function

    End Class

End Namespace
