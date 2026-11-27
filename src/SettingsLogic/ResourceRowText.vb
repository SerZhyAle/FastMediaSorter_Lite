#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq

''' <summary>
''' The text of each cell of the resource list, moved from <c>Resource_List_Panel.UpdateRowPresentation</c>
''' (FMSWIN-0393 specs/21 slice 21-A3, structure 15 item 7). Pure: no control, no registry. The names
''' <c>TypeTextOf</c> and <c>AddressTextOf</c> avoid the VB keywords <c>TypeOf</c> and <c>AddressOf</c>.
''' A password or a PIN is never a cell text, a tooltip or an automation value: the stored-password
''' tick is only <see cref="HasStoredPassword"/>.
''' </summary>
Friend NotInheritable Class ResourceRowText

    Private Sub New()
    End Sub

    ''' <summary>The Type column. A share or a FileDO disk of this computer says what it is and spells no
    ''' product name (the name belongs to the tooltip, <see cref="ManagedNote"/>); an exchange row says whose it
    ''' is, what it is now and - once - that its access was updated.</summary>
    ''' <param name="state">The attached resource's state as the "My devices" list knows it; Nothing = unknown (no text).</param>
    Friend Shared Function TypeTextOf(resource As ResourceDescriptor, state As ExchangeResourceState?) As String
        If WorkerShares.IsManagedDisk(resource) Then
            Return Localization.T("Диск")
        ElseIf WorkerShares.IsManaged(resource) Then
            Return Localization.T("Общая папка")
        ElseIf ResourceOrigin.IsExchange(resource) Then
            ' Ticket 171: a resource attached from "My devices" says whose it is, what it is now and - once - that its access was updated
            Dim typeText As String = ExchangeResourceText.TypeOfDevice(resource.ExchangeDeviceName)
            If resource.Kind = ResourceKind.Drive Then typeText &= " - " & Localization.T("через GD")
            Dim stateText As String = If(state.HasValue, ExchangeResourceText.ListState(state.Value), "")
            If stateText.Length > 0 Then typeText &= " - " & stateText
            If resource.ExchangeNotice.GetValueOrDefault() Then typeText &= " - " & ExchangeResourceText.AccessUpdatedCell()
            Return typeText
        ElseIf ResourceOrigin.IsLink(resource) Then
            Return ExchangeResourceText.TypeOfLink()
        End If
        Return ResourceMessages.KindLabel(resource.Kind)
    End Function

    ''' <summary>The Address column.</summary>
    Friend Shared Function AddressTextOf(resource As ResourceDescriptor) As String
        Return ResourceMessages.DisplayAddress(resource)
    End Function

    ''' <summary>The Access column.</summary>
    Friend Shared Function AccessOf(resource As ResourceDescriptor) As String
        Return If(resource.ReadOnlyHint, Localization.T("только чтение"), Localization.T("чтение и запись"))
    End Function

    ''' <summary>The last-opened column: empty when never.</summary>
    Friend Shared Function UsedOf(resource As ResourceDescriptor) As String
        Return If(resource.LastUsedUtc.HasValue, resource.LastUsedUtc.Value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture), "")
    End Function

    ''' <summary>The row tooltip: the non-empty cell values joined by « - ».</summary>
    Friend Shared Function Tooltip(row As ResourceRow) As String
        If row Is Nothing Then Return ""
        Dim values As String() = {row.Descriptor.DisplayName, row.TypeText, row.AddressText, row.AccessText, UsedOf(row.Descriptor)}
        Return String.Join(" - ", values.Where(Function(part) part.Length > 0))
    End Function

    ''' <summary>The test the editor uses for "a password is stored" (<c>Resource_Edit_Form.Confirm</c>): the
    ''' descriptor names a secret. Only the fact, never the value.</summary>
    Friend Shared Function HasStoredPassword(resource As ResourceDescriptor) As Boolean
        Return resource IsNot Nothing AndAlso Not String.IsNullOrEmpty(resource.SecretHandle)
    End Function

    ''' <summary>Why Edit, Remove and Export are off for a share or disk of this computer: another program owns it.
    ''' The program is named through the product constant, never spelled.</summary>
    Friend Shared Function ManagedNote() As String
        Return Localization.TF("Этой общей папкой управляет {0}.", ProductNames.ShareManager)
    End Function

End Class
#End If
