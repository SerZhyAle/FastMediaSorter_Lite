#If Not NETFRAMEWORK Or EXCHANGEKIT_CORE Then
Option Strict On

Imports System.IO

' FMSWIN-0899. Every product-bound choice of the exchange client comes from the host program through this seam:
' where the account values and the device secrets are stored, what the device record announces, where diagnostics
' are logged, which Drive sign-in client is used, the Drive user agent and whether the host may register.
' FmsWinExchangeHost holds today's values of Fast Media Sorter & Sharing for Windows, so nothing changes for its users.
' Dormant rule: the seam only names places; reading through it creates no key, value or folder.

''' <summary>What a host program supplies to the exchange client.</summary>
Friend Interface IExchangeHost
    ''' <summary>HKCU sub-key of the account values, entries, device id, command switch and declarations.</summary>
    ReadOnly Property RegistryKeyPath As String
    ''' <summary>The folder of the device token, device keys and Drive token. Nothing is created by asking.</summary>
    ReadOnly Property SecretsDirectory As String
    ''' <summary>The device record's product value.</summary>
    ReadOnly Property Product As String
    ''' <summary>The roles the device record announces.</summary>
    ReadOnly Property Roles As IReadOnlyList(Of String)
    ''' <summary>False for a host that only enrolls: the register path refuses before anything is sent or stored.</summary>
    ReadOnly Property CanRegister As Boolean
    ''' <summary>The Drive channel's user agent.</summary>
    ReadOnly Property DriveUserAgent As String
    ''' <summary>One diagnostic log line (never a secret).</summary>
    Sub Log(line As String)
    ''' <summary>The Drive sign-in client pair of this host.</summary>
    Function ResolveDriveClient() As ExchangeDriveClientConfig
    ''' <summary>FMSWIN-0900: the language code the program shows (never the Windows culture); empty means English.</summary>
    ReadOnly Property UiLanguage As String
    ''' <summary>FMSWIN-0900: the installer selected the exchange server component for the folder; Nothing = this program's own.</summary>
    Function ExchangeServerSelected(installDirectory As String) As Boolean
End Interface

''' <summary>The process-wide host, set once at startup; the default is this product.</summary>
Friend NotInheritable Class ExchangeHost
    Private Shared _current As IExchangeHost = New FmsWinExchangeHost()

    Private Sub New()
    End Sub

    Public Shared Property Current As IExchangeHost
        Get
            Return _current
        End Get
        Set(value As IExchangeHost)
            If value Is Nothing Then Throw New ArgumentNullException(NameOf(value))
            _current = value
        End Set
    End Property
End Class

''' <summary>Fast Media Sorter & Sharing for Windows: today's literals, unchanged. FMSWIN-0900: the members that need product
''' code (log, UI language, installer selection) are overridden on the product side (FmsWinProductExchangeHost), which
''' each program installs at startup; the kit default logs nothing, speaks English and sees no server component.</summary>
Friend Class FmsWinExchangeHost
    Implements IExchangeHost

    Public ReadOnly Property RegistryKeyPath As String Implements IExchangeHost.RegistryKeyPath
        Get
            Return "Software\VB and VBA Program Settings\SZA\FastMediaSorter"
        End Get
    End Property

    Public ReadOnly Property SecretsDirectory As String Implements IExchangeHost.SecretsDirectory
        Get
            Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SZA", "FastMediaSorter", "exchange")
        End Get
    End Property

    Public ReadOnly Property Product As String Implements IExchangeHost.Product
        Get
            Return ExchangeWire.ProductWindows
        End Get
    End Property

    Public ReadOnly Property Roles As IReadOnlyList(Of String) Implements IExchangeHost.Roles
        Get
            Return New List(Of String) From {ExchangeWire.RoleResourceConsumer}
        End Get
    End Property

    Public ReadOnly Property CanRegister As Boolean Implements IExchangeHost.CanRegister
        Get
            Return True
        End Get
    End Property

    Public ReadOnly Property DriveUserAgent As String Implements IExchangeHost.DriveUserAgent
        Get
            Return "FastMediaSorter-Windows-DriveChannel"
        End Get
    End Property

    Public Overridable Sub Log(line As String) Implements IExchangeHost.Log
    End Sub

    Public Overridable ReadOnly Property UiLanguage As String Implements IExchangeHost.UiLanguage
        Get
            Return String.Empty
        End Get
    End Property

    Public Overridable Function ExchangeServerSelected(installDirectory As String) As Boolean Implements IExchangeHost.ExchangeServerSelected
        Return False
    End Function

    Public Function ResolveDriveClient() As ExchangeDriveClientConfig Implements IExchangeHost.ResolveDriveClient
        Return ExchangeDriveClientConfig.Resolve(AddressOf Environment.GetEnvironmentVariable, AddressOf ExchangeDriveClientConfig.ReadBuildMetadata)
    End Function
End Class
#End If
