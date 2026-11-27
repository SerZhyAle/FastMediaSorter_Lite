Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

''' <summary>What opening an address came to: whether it opened, and what to print for the reader to open it by hand.</summary>
Friend NotInheritable Class AddressOpenResult
    Friend ReadOnly Opened As Boolean
    ''' <summary>The address to show when <see cref="Opened"/> is False; "" when it opened.</summary>
    Friend ReadOnly ManualAddress As String

    Friend Sub New(opened As Boolean, manualAddress As String)
        Me.Opened = opened
        Me.ManualAddress = manualAddress
    End Sub
End Class

''' <summary>The two ways a help page opens an address (ticket FMSWIN-0401, part 12-A5; LK1): a product link through
''' <see cref="AboutResources"/> (local file first, web page otherwise) and a plain address in the browser. Only a click
''' calls these, never the building of a page. A failure is logged or reported by the result; no dialog is shown here.</summary>
Friend Module AddressOpener
    ''' <summary>The test seam: when set, both openers call it with the address instead of the real opener and take its
    ''' result as <c>Opened</c>. Nothing in the program sets it.</summary>
    Friend Starter As Func(Of String, Boolean)

    ''' <summary>LK1 opener (a): the product link <paramref name="linkKey"/> in the current language.</summary>
    Friend Function OpenProductLink(linkKey As String, helpSurface As String) As AddressOpenResult
        Dim language As String = Localization.CurrentCode
        Dim address As String = ProductLinks.Url(linkKey, language, helpSurface)
        Try
            If Starter IsNot Nothing Then
                If Starter(address) Then Return New AddressOpenResult(True, "")
                Return New AddressOpenResult(False, ManualFor(address, language))
            End If
            AboutResources.Open(address, language)
            Return New AddressOpenResult(True, "")
        Catch ex As Exception
            AppFileLogger.LogException("Manager About: opening a link", ex)
            Return New AddressOpenResult(False, ManualFor(address, language))
        End Try
    End Function

    ''' <summary>LK1 opener (b): a plain address in the default browser; False puts the address itself in
    ''' <see cref="AddressOpenResult.ManualAddress"/>.</summary>
    Friend Function OpenAddress(url As String) As AddressOpenResult
        Dim opened As Boolean = If(Starter IsNot Nothing, Starter(url), NetworkInfo.OpenInBrowser(url))
        Return New AddressOpenResult(opened, If(opened, "", url))
    End Function

    ''' <summary>The trust page of the elevated actions.</summary>
    Friend Function OpenTrustPage() As AddressOpenResult
        Return OpenAddress(ShareText.TrustPageUrl())
    End Function

    Private Function ManualFor(address As String, language As String) As String
        Return If(address.StartsWith("mailto:", StringComparison.Ordinal), MailSender.AuthorAddress,
                  AboutResources.ManualAddress(address, language))
    End Function
End Module
