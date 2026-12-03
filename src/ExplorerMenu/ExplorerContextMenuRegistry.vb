#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports Microsoft.Win32

''' <summary>
''' Minimal registry abstraction under HKCU\Software\Classes so registry planning and cleanup are
''' unit-tested without writing to the live user hive (FMSWIN-0518).
''' </summary>
Public Interface IExplorerRegistryStore
    Function ReadString(subKeyPath As String, valueName As String) As String
    Sub WriteString(subKeyPath As String, valueName As String, value As String)
    Sub DeleteSubKeyTree(subKeyPath As String)
    Function GetSubKeyNames(subKeyPath As String) As String()
End Interface

''' <summary>
''' Per-user HKCU\Software\Classes store requiring no administrator rights.
''' </summary>
Public NotInheritable Class HkcuClassesRegistryStore
    Implements IExplorerRegistryStore

    Private Const ClassesRootPath As String = "Software\Classes"

    Public Function ReadString(subKeyPath As String, valueName As String) As String Implements IExplorerRegistryStore.ReadString
        If String.IsNullOrWhiteSpace(subKeyPath) Then Return String.Empty
        Using classesKey As RegistryKey = Registry.CurrentUser.OpenSubKey(ClassesRootPath, False)
            If classesKey Is Nothing Then Return String.Empty
            Using targetKey As RegistryKey = classesKey.OpenSubKey(subKeyPath, False)
                If targetKey Is Nothing Then Return String.Empty
                Return TryCast(targetKey.GetValue(valueName), String)
            End Using
        End Using
    End Function

    Public Sub WriteString(subKeyPath As String, valueName As String, value As String) Implements IExplorerRegistryStore.WriteString
        If String.IsNullOrWhiteSpace(subKeyPath) Then Return
        Using classesKey As RegistryKey = Registry.CurrentUser.CreateSubKey(ClassesRootPath)
            If classesKey Is Nothing Then Throw New InvalidOperationException("Unable to open HKCU\Software\Classes.")
            Using targetKey As RegistryKey = classesKey.CreateSubKey(subKeyPath)
                If targetKey Is Nothing Then Throw New InvalidOperationException("Unable to create subkey: " & subKeyPath)
                targetKey.SetValue(valueName, If(value, String.Empty), RegistryValueKind.String)
            End Using
        End Using
    End Sub

    Public Sub DeleteSubKeyTree(subKeyPath As String) Implements IExplorerRegistryStore.DeleteSubKeyTree
        If String.IsNullOrWhiteSpace(subKeyPath) Then Return
        Using classesKey As RegistryKey = Registry.CurrentUser.OpenSubKey(ClassesRootPath, True)
            If classesKey Is Nothing Then Return
            classesKey.DeleteSubKeyTree(subKeyPath, False)
        End Using
    End Sub

    Public Function GetSubKeyNames(subKeyPath As String) As String() Implements IExplorerRegistryStore.GetSubKeyNames
        If String.IsNullOrWhiteSpace(subKeyPath) Then Return Array.Empty(Of String)()
        Using classesKey As RegistryKey = Registry.CurrentUser.OpenSubKey(ClassesRootPath, False)
            If classesKey Is Nothing Then Return Array.Empty(Of String)()
            Using targetKey As RegistryKey = classesKey.OpenSubKey(subKeyPath, False)
                If targetKey Is Nothing Then Return Array.Empty(Of String)()
                Return targetKey.GetSubKeyNames()
            End Using
        End Using
    End Function

End Class

''' <summary>
''' Applies or cleanly removes Windows Explorer cascading submenu entries under HKCU\Software\Classes.
''' Only deletes our own FastMediaSorter.ExplorerMenu keys, leaving all third-party shell keys untouched.
''' </summary>
Public Module ExplorerContextMenuRegistry

    Public Function Apply(store As IExplorerRegistryStore,
                          plan As ExplorerMenuPlan,
                          Optional notifyShell As Action = Nothing) As Boolean
        If store Is Nothing Then Throw New ArgumentNullException(NameOf(store))
        Try
            CleanupExistingEntries(store)

            If plan IsNot Nothing AndAlso plan.HasEntries Then
                Dim rootKey As String = plan.RootKeyName
                store.WriteString(rootKey, ExplorerContextMenuCatalog.RegisteredExtensionsValueName,
                                  String.Join(";", plan.RegisteredExtensions))

                For Each profile As ExplorerMenuProfile In plan.Profiles
                    Dim verbsBase As String = rootKey & "\Profiles\" & profile.ProfileId & "\shell"
                    For Each verb As ExplorerMenuVerbEntry In profile.Verbs
                        Dim verbKey As String = verbsBase & "\" & verb.KeyName
                        store.WriteString(verbKey, String.Empty, verb.Caption)
                        store.WriteString(verbKey, "MUIVerb", verb.Caption)
                        If Not String.IsNullOrWhiteSpace(verb.Icon) Then
                            store.WriteString(verbKey, "Icon", verb.Icon)
                        End If
                        store.WriteString(verbKey, "MultiSelectModel", verb.MultiSelectModel)
                        store.WriteString(verbKey & "\command", String.Empty, verb.Command)
                    Next
                Next

                For Each binding As ExplorerMenuTargetBinding In plan.Targets
                    Dim bindingKey As String = binding.TargetClassPath & "\shell\" & rootKey
                    store.WriteString(bindingKey, String.Empty, String.Empty)
                    store.WriteString(bindingKey, "MUIVerb", binding.SubMenuCaption)
                    If Not String.IsNullOrWhiteSpace(binding.Icon) Then
                        store.WriteString(bindingKey, "Icon", binding.Icon)
                    End If
                    store.WriteString(bindingKey, "ExtendedSubCommandsKey", rootKey & "\Profiles\" & binding.ProfileId)
                Next
            End If

            notifyShell?.Invoke()
            Return True
        Catch ex As Exception
            AppFileLogger.LogException("Explorer context menu registry update", ex)
            Return False
        End Try
    End Function

    Public Function Remove(store As IExplorerRegistryStore, Optional notifyShell As Action = Nothing) As Boolean
        Return Apply(store, ExplorerMenuPlan.Empty, notifyShell)
    End Function

    Private Sub CleanupExistingEntries(store As IExplorerRegistryStore)
        Dim rootKey As String = ExplorerContextMenuCatalog.RootKeyName
        store.DeleteSubKeyTree("Directory\shell\" & rootKey)
        store.DeleteSubKeyTree("Directory\Background\shell\" & rootKey)

        Dim extensions As New HashSet(Of String)(ExplorerContextMenuCatalog.AllManagedExtensions(), StringComparer.OrdinalIgnoreCase)
        Dim storedList As String = store.ReadString(rootKey, ExplorerContextMenuCatalog.RegisteredExtensionsValueName)
        If Not String.IsNullOrWhiteSpace(storedList) Then
            For Each item As String In storedList.Split(";"c)
                Dim ext As String = item.Trim()
                If ext.StartsWith(".", StringComparison.Ordinal) AndAlso ext.Length > 1 Then
                    extensions.Add(ext)
                End If
            Next
        End If

        For Each assocChild As String In store.GetSubKeyNames("SystemFileAssociations")
            If Not String.IsNullOrWhiteSpace(assocChild) AndAlso assocChild.StartsWith(".", StringComparison.Ordinal) Then
                Dim shellNames As String() = store.GetSubKeyNames("SystemFileAssociations\" & assocChild & "\shell")
                If shellNames.Any(Function(n) String.Equals(n, rootKey, StringComparison.OrdinalIgnoreCase)) Then
                    extensions.Add(assocChild)
                End If
            End If
        Next

        For Each ext As String In extensions
            store.DeleteSubKeyTree("SystemFileAssociations\" & ext & "\shell\" & rootKey)
        Next

        store.DeleteSubKeyTree(rootKey)
    End Sub

End Module
#End If
