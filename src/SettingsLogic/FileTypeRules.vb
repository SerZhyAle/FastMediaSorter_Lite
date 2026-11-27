#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Linq

''' <summary>One extension of the file-types list: the dotted lowercase extension and the kind (the group caption
''' it arrived under).</summary>
Friend NotInheritable Class ExtensionRow

    Friend Sub New(extension As String, kind As String)
        _extension = If(extension, String.Empty)
        _kind = If(kind, String.Empty)
    End Sub

    Private ReadOnly _extension As String
    Private ReadOnly _kind As String

    Friend ReadOnly Property Extension As String
        Get
            Return _extension
        End Get
    End Property

    Friend ReadOnly Property Kind As String
        Get
            Return _kind
        End Get
    End Property

End Class

''' <summary>
''' The extensions the viewer can show, as the file-types dialog and page list them, and what a set of ticks
''' means for the stored filter. Built from the groups <c>Main_Form.SupportedExtensionGroups()</c> returns, handed
''' in as data (this class never reads the viewer). The verdict and the ticks on open are
''' <c>FileTypeSelection</c>'s; the stored empty list is "every supported format" (FMSWIN-0393 specs/21 slice 21-A1).
''' </summary>
Friend NotInheritable Class ExtensionListModel

    Private ReadOnly _rows As List(Of ExtensionRow)
    Private ReadOnly _kinds As List(Of String)

    Friend Sub New(groups As IEnumerable(Of KeyValuePair(Of String, String())))
        _rows = New List(Of ExtensionRow)()
        _kinds = New List(Of String)()
        If groups Is Nothing Then Return
        For Each group As KeyValuePair(Of String, String()) In groups
            If group.Value Is Nothing OrElse group.Value.Length = 0 Then Continue For
            If Not _kinds.Contains(group.Key) Then _kinds.Add(group.Key)
            For Each extension As String In group.Value
                If String.IsNullOrEmpty(extension) Then Continue For
                _rows.Add(New ExtensionRow(extension, group.Key))
            Next
        Next
    End Sub

    ''' <summary>Every extension, group by group, in the order the groups arrived.</summary>
    Friend Function Rows() As IReadOnlyList(Of ExtensionRow)
        Return _rows.AsReadOnly()
    End Function

    ''' <summary>The kinds in the order the groups arrived, each once.</summary>
    Friend Function KindIds() As IReadOnlyList(Of String)
        Return _kinds.AsReadOnly()
    End Function

    ''' <summary>The extensions ticked when the list opens on <paramref name="storedFilter"/>: the empty stored list is
    ''' every extension, a stored subset is that subset.</summary>
    Friend Function TickedOnOpen(storedFilter As IEnumerable(Of String)) As HashSet(Of String)
        Return FileTypeSelection.TickedOnOpen(storedFilter, _rows.Select(Function(row) row.Extension))
    End Function

    ''' <summary>True when every extension of <paramref name="kind"/> is in <paramref name="ticked"/> - the state of a
    ''' group's own box (the old dialog's "all leaves checked", true for a kind without extensions).</summary>
    Friend Function AllTicked(kind As String, ticked As IEnumerable(Of String)) As Boolean
        Dim set1 As New HashSet(Of String)(If(ticked, New List(Of String)()), StringComparer.Ordinal)
        For Each row As ExtensionRow In _rows
            If String.Equals(row.Kind, kind, StringComparison.Ordinal) AndAlso Not set1.Contains(row.Extension) Then Return False
        Next
        Return True
    End Function

    ''' <summary>What the ticks may store: nothing ticked cannot be accepted, all ticked stores the empty list.</summary>
    Friend Function Verdict(ticked As IEnumerable(Of String)) As FileTypeSelection.Verdict
        Return FileTypeSelection.Evaluate(_rows.Count, ticked)
    End Function

    ''' <summary>The stored filter text for the ticks: "" when every extension is ticked, else the <c>;</c>-joined
    ''' list. A refused verdict (nothing ticked) also gives "", so the caller asks <see cref="Verdict"/> first.</summary>
    Friend Function StoredValue(ticked As IEnumerable(Of String)) As String
        Return String.Join(";", Verdict(ticked).Selection)
    End Function

End Class

''' <summary>The text rules of the file-types settings.</summary>
Friend NotInheritable Class FileTypeRules

    Private Sub New()
    End Sub

    ''' <summary>True for an empty text or a list of dotted extensions (forwards to <c>SettingsSearchRules</c>, which the
    ''' x86 build compiles too and so stays where it is).</summary>
    Friend Shared Function IsExtensionList(text As String) As Boolean
        Return SettingsSearchRules.IsExtensionList(text)
    End Function

End Class
#End If
