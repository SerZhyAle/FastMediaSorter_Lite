Imports System.Runtime.CompilerServices
Imports System.Windows
Imports System.Windows.Controls.Primitives
Imports System.Windows.Input
Imports System.Windows.Media
Imports System.Windows.Media.Media3D
Imports Sza.UiKit.Host
Imports Sza.UiKit.Rows

Namespace Help

    ''' <summary>Opt-in, non-global F1 and help-button binding over a <see cref="KitHelpMap"/> or
    ''' <see cref="IKitHost.HelpExists"/> / <see cref="IKitHost.OpenHelp"/> callbacks.
    ''' Rebinding on the same root or button detaches prior handlers so a page never opens twice.</summary>
    Public NotInheritable Class KitHelpBinding

        Private Shared ReadOnly RootBindings As New ConditionalWeakTable(Of UIElement, BindingRecord)()
        Private Shared ReadOnly ButtonBindings As New ConditionalWeakTable(Of ButtonBase, ButtonRecord)()

        Private NotInheritable Class BindingRecord
            Public ReadOnly Token As New Object()
            Public Root As UIElement
            Public Button As ButtonBase
            Public UpdateButtonEnabled As Boolean
            Public ResolveTargetFn As Func(Of DependencyObject, KitHelpTarget)
            Public OpenTargetFn As Action(Of KitHelpTarget)
            Public IsAskDisabledFn As Func(Of Boolean)
            Public KeyHandler As KeyEventHandler
            Public ClickHandler As RoutedEventHandler
        End Class

        Private NotInheritable Class ButtonRecord
            Public ReadOnly OwnerToken As Object
            Public OwnerRoot As UIElement
            Public ClickHandler As RoutedEventHandler

            Public Sub New(ownerToken As Object, ownerRoot As UIElement, clickHandler As RoutedEventHandler)
                Me.OwnerToken = ownerToken
                Me.OwnerRoot = ownerRoot
                Me.ClickHandler = clickHandler
            End Sub
        End Class

        Private NotInheritable Class BindingScope
            Implements IDisposable

            Private ReadOnly _root As UIElement
            Private ReadOnly _token As Object
            Private _disposed As Boolean

            Public Sub New(root As UIElement, token As Object)
                _root = root
                _token = token
            End Sub

            Public Sub Dispose() Implements IDisposable.Dispose
                If _disposed Then Return
                _disposed = True
                If _root Is Nothing Then Return
                Dim current As BindingRecord = Nothing
                If RootBindings.TryGetValue(_root, current) AndAlso Object.ReferenceEquals(current.Token, _token) Then
                    DetachRecord(current)
                End If
            End Sub
        End Class

        Private Sub New()
        End Sub

        ''' <summary>Resolves help for <paramref name="surfaceId"/> and <paramref name="focused"/> against a <see cref="KitHelpMap"/>.</summary>
        Public Shared Function ResolveTarget(map As KitHelpMap, surfaceId As String,
                                             focused As DependencyObject,
                                             Optional scopeRoot As DependencyObject = Nothing,
                                             Optional helpButton As ButtonBase = Nothing,
                                             Optional anchorProvider As Func(Of DependencyObject, String) = Nothing) As KitHelpTarget
            If map Is Nothing OrElse String.IsNullOrWhiteSpace(surfaceId) Then Return Nothing
            If map.IsAskDisabled(surfaceId) Then Return Nothing

            Dim hitHelpButton As Boolean = False
            Dim candidates As List(Of String) = CollectCandidates(focused, scopeRoot, helpButton, anchorProvider, hitHelpButton)
            If hitHelpButton Then Return map.Resolve(surfaceId, Nothing)
            Return map.ResolveFromControls(surfaceId, candidates)
        End Function

        ''' <summary>Resolves help for <paramref name="surfaceId"/> and <paramref name="focused"/> via host callbacks.</summary>
        Public Shared Function ResolveTarget(host As IKitHost, surfaceId As String,
                                             focused As DependencyObject,
                                             Optional scopeRoot As DependencyObject = Nothing,
                                             Optional helpButton As ButtonBase = Nothing,
                                             Optional anchorProvider As Func(Of DependencyObject, String) = Nothing) As KitHelpTarget
            If host Is Nothing OrElse String.IsNullOrWhiteSpace(surfaceId) Then Return Nothing

            Dim hitHelpButton As Boolean = False
            Dim candidates As List(Of String) = CollectCandidates(focused, scopeRoot, helpButton, anchorProvider, hitHelpButton)
            If Not hitHelpButton Then
                For Each candidate As String In candidates
                    If Not KitHelpMap.IsValidAnchor(candidate) Then Continue For
                    If host.HelpExists(candidate, Nothing) Then
                        Return New KitHelpTarget(surfaceId, candidate, Nothing)
                    End If
                    If host.HelpExists(surfaceId, candidate) Then
                        Return New KitHelpTarget(surfaceId, surfaceId, candidate)
                    End If
                Next
            End If

            If host.HelpExists(surfaceId, Nothing) Then
                Return New KitHelpTarget(surfaceId, surfaceId, Nothing)
            End If
            Return Nothing
        End Function

        ''' <summary>Attaches F1 and an optional help button to <paramref name="root"/> using a <see cref="KitHelpMap"/>.</summary>
        Public Shared Function Attach(root As UIElement, map As KitHelpMap, surfaceId As String,
                                      openCallback As Action(Of KitHelpTarget),
                                      Optional helpButton As ButtonBase = Nothing,
                                      Optional updateButtonEnabled As Boolean = True,
                                      Optional anchorProvider As Func(Of DependencyObject, String) = Nothing) As IDisposable
            Return Attach(root, map, Function() surfaceId, openCallback, helpButton, updateButtonEnabled, anchorProvider)
        End Function

        ''' <summary>Attaches F1 and an optional help button to <paramref name="root"/> using a dynamic surface-id provider
        ''' and a <see cref="KitHelpMap"/>. Rebinding detaches prior handlers cleanly.</summary>
        Public Shared Function Attach(root As UIElement, map As KitHelpMap, surfaceIdProvider As Func(Of String),
                                      openCallback As Action(Of KitHelpTarget),
                                      Optional helpButton As ButtonBase = Nothing,
                                      Optional updateButtonEnabled As Boolean = True,
                                      Optional anchorProvider As Func(Of DependencyObject, String) = Nothing) As IDisposable
            If root Is Nothing Then Throw New ArgumentNullException(NameOf(root))
            If surfaceIdProvider Is Nothing Then Throw New ArgumentNullException(NameOf(surfaceIdProvider))

            Dim resolveFn As Func(Of DependencyObject, KitHelpTarget) =
                Function(focused) ResolveTarget(map, surfaceIdProvider.Invoke(), focused, root, helpButton, anchorProvider)
            Dim openFn As Action(Of KitHelpTarget) =
                Sub(target)
                    If target IsNot Nothing AndAlso openCallback IsNot Nothing Then
                        openCallback.Invoke(target)
                    End If
                End Sub
            Dim askDisabledFn As Func(Of Boolean) =
                Function() map IsNot Nothing AndAlso map.IsAskDisabled(surfaceIdProvider.Invoke())

            Return Install(root, helpButton, updateButtonEnabled, resolveFn, openFn, askDisabledFn)
        End Function

        ''' <summary>Attaches F1 and an optional help button to <paramref name="root"/> using <see cref="IKitHost"/> callbacks.</summary>
        Public Shared Function Attach(root As UIElement, host As IKitHost, surfaceId As String,
                                      Optional helpButton As ButtonBase = Nothing,
                                      Optional updateButtonEnabled As Boolean = True,
                                      Optional anchorProvider As Func(Of DependencyObject, String) = Nothing) As IDisposable
            Return Attach(root, host, Function() surfaceId, helpButton, updateButtonEnabled, anchorProvider)
        End Function

        ''' <summary>Attaches F1 and an optional help button to <paramref name="root"/> using a dynamic surface-id provider
        ''' and <see cref="IKitHost"/> callbacks. Rebinding detaches prior handlers cleanly.</summary>
        Public Shared Function Attach(root As UIElement, host As IKitHost, surfaceIdProvider As Func(Of String),
                                      Optional helpButton As ButtonBase = Nothing,
                                      Optional updateButtonEnabled As Boolean = True,
                                      Optional anchorProvider As Func(Of DependencyObject, String) = Nothing) As IDisposable
            If root Is Nothing Then Throw New ArgumentNullException(NameOf(root))
            If surfaceIdProvider Is Nothing Then Throw New ArgumentNullException(NameOf(surfaceIdProvider))

            Dim resolveFn As Func(Of DependencyObject, KitHelpTarget) =
                Function(focused) ResolveTarget(host, surfaceIdProvider.Invoke(), focused, root, helpButton, anchorProvider)
            Dim openFn As Action(Of KitHelpTarget) =
                Sub(target)
                    If target IsNot Nothing AndAlso host IsNot Nothing Then
                        host.OpenHelp(target.HelpId, target.Anchor)
                    End If
                End Sub

            Return Install(root, helpButton, updateButtonEnabled, resolveFn, openFn, Function() False)
        End Function

        ''' <summary>Updates the bound help button's enabled state after the surface id changes.</summary>
        Public Shared Sub Refresh(root As UIElement)
            If root Is Nothing Then Return
            Dim record As BindingRecord = Nothing
            If Not RootBindings.TryGetValue(root, record) Then Return
            UpdateButtonState(record)
        End Sub

        ''' <summary>Detaches any binding attached to <paramref name="target"/> (a root element or a bound button).</summary>
        Public Shared Sub Detach(target As DependencyObject)
            If target Is Nothing Then Return
            Dim root As UIElement = TryCast(target, UIElement)
            If root IsNot Nothing Then
                Dim record As BindingRecord = Nothing
                If RootBindings.TryGetValue(root, record) Then
                    DetachRecord(record)
                End If
            End If
            Dim button As ButtonBase = TryCast(target, ButtonBase)
            If button IsNot Nothing Then
                Dim btnRec As ButtonRecord = Nothing
                If ButtonBindings.TryGetValue(button, btnRec) Then
                    RemoveHandler button.Click, btnRec.ClickHandler
                    ButtonBindings.Remove(button)
                    If btnRec.OwnerRoot IsNot Nothing Then
                        Dim ownerRec As BindingRecord = Nothing
                        If RootBindings.TryGetValue(btnRec.OwnerRoot, ownerRec) AndAlso
                           Object.ReferenceEquals(ownerRec.Token, btnRec.OwnerToken) AndAlso
                           Object.ReferenceEquals(ownerRec.Button, button) Then
                            ownerRec.Button = Nothing
                            ownerRec.ClickHandler = Nothing
                        End If
                    End If
                End If
            End If
        End Sub

        ''' <summary>True when a help binding is currently attached to <paramref name="target"/>.</summary>
        Public Shared Function IsAttached(target As DependencyObject) As Boolean
            If target Is Nothing Then Return False
            Dim root As UIElement = TryCast(target, UIElement)
            If root IsNot Nothing Then
                Dim rec As BindingRecord = Nothing
                If RootBindings.TryGetValue(root, rec) Then Return True
            End If
            Dim btn As ButtonBase = TryCast(target, ButtonBase)
            If btn IsNot Nothing Then
                Dim brec As ButtonRecord = Nothing
                If ButtonBindings.TryGetValue(btn, brec) Then Return True
            End If
            Return False
        End Function

        Private Shared Function Install(root As UIElement, helpButton As ButtonBase, updateButtonEnabled As Boolean,
                                        resolveFn As Func(Of DependencyObject, KitHelpTarget),
                                        openFn As Action(Of KitHelpTarget),
                                        isAskDisabledFn As Func(Of Boolean)) As IDisposable
            Detach(root)
            If helpButton IsNot Nothing Then Detach(helpButton)

            Dim record As New BindingRecord With {
                .Root = root,
                .Button = helpButton,
                .UpdateButtonEnabled = updateButtonEnabled,
                .ResolveTargetFn = resolveFn,
                .OpenTargetFn = openFn,
                .IsAskDisabledFn = isAskDisabledFn
            }

            record.KeyHandler =
                Sub(sender, e)
                    If e.Handled Then Return
                    If e.Key <> Key.F1 OrElse Keyboard.Modifiers <> ModifierKeys.None Then Return
                    If record.IsAskDisabledFn.Invoke() Then Return

                    Dim focused As DependencyObject = ResolveFocusedElement(root, e.OriginalSource)
                    Dim target As KitHelpTarget = record.ResolveTargetFn.Invoke(focused)
                    If target Is Nothing Then Return

                    e.Handled = True
                    record.OpenTargetFn.Invoke(target)
                End Sub

            AddHandler root.PreviewKeyDown, record.KeyHandler
            RootBindings.Add(root, record)

            If helpButton IsNot Nothing Then
                record.ClickHandler =
                    Sub(sender, e)
                        If record.IsAskDisabledFn.Invoke() Then Return
                        Dim target As KitHelpTarget = record.ResolveTargetFn.Invoke(Nothing)
                        If target Is Nothing Then Return
                        e.Handled = True
                        record.OpenTargetFn.Invoke(target)
                    End Sub
                AddHandler helpButton.Click, record.ClickHandler
                ButtonBindings.Add(helpButton, New ButtonRecord(record.Token, root, record.ClickHandler))
            End If

            UpdateButtonState(record)
            Return New BindingScope(root, record.Token)
        End Function

        Private Shared Sub UpdateButtonState(record As BindingRecord)
            If record Is Nothing OrElse record.Button Is Nothing OrElse Not record.UpdateButtonEnabled Then Return
            If record.IsAskDisabledFn.Invoke() Then
                record.Button.IsEnabled = False
                Return
            End If
            record.Button.IsEnabled = (record.ResolveTargetFn.Invoke(Nothing) IsNot Nothing)
        End Sub

        Private Shared Sub DetachRecord(record As BindingRecord)
            If record Is Nothing Then Return
            If record.Root IsNot Nothing AndAlso record.KeyHandler IsNot Nothing Then
                RemoveHandler record.Root.PreviewKeyDown, record.KeyHandler
                RootBindings.Remove(record.Root)
            End If
            If record.Button IsNot Nothing AndAlso record.ClickHandler IsNot Nothing Then
                RemoveHandler record.Button.Click, record.ClickHandler
                Dim btnRec As ButtonRecord = Nothing
                If ButtonBindings.TryGetValue(record.Button, btnRec) AndAlso Object.ReferenceEquals(btnRec.OwnerToken, record.Token) Then
                    ButtonBindings.Remove(record.Button)
                End If
            End If
            record.KeyHandler = Nothing
            record.ClickHandler = Nothing
            record.Button = Nothing
            record.Root = Nothing
        End Sub

        Private Shared Function ResolveFocusedElement(root As UIElement, originalSource As Object) As DependencyObject
            Dim focused As DependencyObject = TryCast(Keyboard.FocusedElement, DependencyObject)
            If focused IsNot Nothing AndAlso Not Object.ReferenceEquals(focused, root) AndAlso IsWithinScope(focused, root) Then
                Return focused
            End If
            Return TryCast(originalSource, DependencyObject)
        End Function

        Private Shared Function CollectCandidates(focused As DependencyObject, scopeRoot As DependencyObject,
                                                  helpButton As ButtonBase,
                                                  anchorProvider As Func(Of DependencyObject, String),
                                                  ByRef hitHelpButton As Boolean) As List(Of String)
            hitHelpButton = False
            Dim candidates As New List(Of String)()
            If focused Is Nothing Then Return candidates

            Dim cur As DependencyObject = focused
            While cur IsNot Nothing
                If helpButton IsNot Nothing AndAlso Object.ReferenceEquals(cur, helpButton) Then
                    hitHelpButton = True
                    Return New List(Of String)()
                End If

                Dim fe As FrameworkElement = TryCast(cur, FrameworkElement)
                If fe IsNot Nothing AndAlso IsHelpButtonName(fe.Name) Then
                    hitHelpButton = True
                    Return New List(Of String)()
                End If

                If anchorProvider IsNot Nothing Then
                    Dim supplied As String = anchorProvider.Invoke(cur)
                    If Not String.IsNullOrEmpty(supplied) Then candidates.Add(supplied)
                End If

                Dim localAnchor As Object = cur.ReadLocalValue(RowHelp.AnchorProperty)
                If localAnchor IsNot DependencyProperty.UnsetValue Then
                    Dim anchorText As String = TryCast(localAnchor, String)
                    If Not String.IsNullOrEmpty(anchorText) Then candidates.Add(anchorText)
                End If

                If fe IsNot Nothing AndAlso Not String.IsNullOrEmpty(fe.Name) Then
                    candidates.Add(fe.Name)
                End If

                If scopeRoot IsNot Nothing AndAlso Object.ReferenceEquals(cur, scopeRoot) Then Exit While
                cur = ParentOf(cur)
            End While

            Dim inheritedAnchor As String = RowHelp.GetAnchor(focused)
            If Not String.IsNullOrEmpty(inheritedAnchor) AndAlso Not candidates.Contains(inheritedAnchor) Then
                candidates.Add(inheritedAnchor)
            End If

            Return candidates
        End Function

        Private Shared Function IsHelpButtonName(name As String) As Boolean
            Return String.Equals(name, KitHelpMap.DefaultHelpButtonName, StringComparison.Ordinal) OrElse
                   String.Equals(name, "PART_Help", StringComparison.Ordinal)
        End Function

        Private Shared Function IsWithinScope(element As DependencyObject, scopeRoot As DependencyObject) As Boolean
            Dim cur As DependencyObject = element
            While cur IsNot Nothing
                If Object.ReferenceEquals(cur, scopeRoot) Then Return True
                cur = ParentOf(cur)
            End While
            Return False
        End Function

        Private Shared Function ParentOf(child As DependencyObject) As DependencyObject
            If TypeOf child Is Visual OrElse TypeOf child Is Visual3D Then
                Dim vp As DependencyObject = VisualTreeHelper.GetParent(child)
                If vp IsNot Nothing Then Return vp
            End If
            Return LogicalTreeHelper.GetParent(child)
        End Function

    End Class

End Namespace
