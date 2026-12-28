Imports System.Reflection
Imports System.Windows
Imports System.Windows.Media

Namespace About

    ''' <summary>Extracts a clean display version from an assembly or version string,
    ''' stripping build metadata after '+' (matching existing About surfaces).</summary>
    Public NotInheritable Class KitAboutVersion

        Private Sub New()
        End Sub

        Public Shared Function Normalize(version As String) As String
            If String.IsNullOrWhiteSpace(version) Then Return ""
            Dim trimmed As String = version.Trim()
            Dim plusIdx As Integer = trimmed.IndexOf("+"c)
            If plusIdx >= 0 Then trimmed = trimmed.Substring(0, plusIdx).TrimEnd()
            Return trimmed
        End Function

        Public Shared Function FromAssembly(assembly As Assembly) As String
            If assembly Is Nothing Then Return ""
            Try
                Dim infoAttr As AssemblyInformationalVersionAttribute =
                    assembly.GetCustomAttribute(Of AssemblyInformationalVersionAttribute)()
                If infoAttr IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(infoAttr.InformationalVersion) Then
                    Return Normalize(infoAttr.InformationalVersion)
                End If
                Dim ver As Version = assembly.GetName().Version
                If ver IsNot Nothing Then Return Normalize(ver.ToString())
            Catch
            End Try
            Return ""
        End Function

    End Class

    ''' <summary>A host-supplied link or companion mention on the About view.
    ''' Links without an address or action are skipped; companion mentions stay as plain text.</summary>
    Public NotInheritable Class KitAboutLink

        Public Sub New(label As String, Optional address As String = Nothing, Optional id As String = Nothing)
            Me.Label = If(label, "")
            Me.Address = If(address, "").Trim()
            Me.Id = If(id, "")
        End Sub

        Public Property Id As String
        Public Property Label As String
        Public Property Address As String
        Public Property Description As String
        Public Property HelpAnchor As String
        Public Property OpenAction As Action

        Public ReadOnly Property HasAddress As Boolean
            Get
                Return Not String.IsNullOrWhiteSpace(Address)
            End Get
        End Property

        Public ReadOnly Property HasActionOrAddress As Boolean
            Get
                Return OpenAction IsNot Nothing OrElse HasAddress
            End Get
        End Property

    End Class

    ''' <summary>A host-supplied credit, licence, or third-party attribution row on the About view.</summary>
    Public NotInheritable Class KitAboutCredit

        Public Sub New(name As String, Optional label As String = Nothing,
                       Optional detail As String = Nothing, Optional address As String = Nothing)
            Me.Name = If(name, "")
            Me.Label = label
            Me.Detail = detail
            Me.Address = If(address, "").Trim()
        End Sub

        Public Property Label As String
        Public Property Name As String
        Public Property Detail As String
        Public Property Address As String
        Public Property HelpAnchor As String
        Public Property OpenAction As Action

    End Class

    ''' <summary>Host-overridable labels for the About view. All defaults are neutral English with no branding.</summary>
    Public NotInheritable Class KitAboutLabels

        Public Property About As String = "About"
        Public Property Version As String = "Version"
        Public Property Author As String = "Author"
        Public Property Updates As String = "Updates"
        Public Property Links As String = "Links"
        Public Property Help As String = "Help"
        Public Property Credits As String = "Credits"
        Public Property Companions As String = "Related"

    End Class

    ''' <summary>Data model for <see cref="KitAboutView"/>. All branding, copy, URLs, and link-opening
    ''' policy stay in the host; opening the view contacts nothing.</summary>
    Public NotInheritable Class KitAboutModel

        Public Property ProductName As String
        Public Property Description As String
        Public Property Version As String
        Public Property Assembly As Assembly
        Public Property Identity As KitProductIdentity
        Public Property Logo As ImageSource
        Public Property LogoProvider As Func(Of KitIdentityRendition, ImageSource)
        Public Property AuthorLabel As String
        Public Property AuthorName As String
        Public Property AuthorUrl As String
        Public Property AuthorHelpAnchor As String
        Public Property UpdatesNote As String
        Public Property WebsiteLink As KitAboutLink
        Public Property HelpLinks As IReadOnlyList(Of KitAboutLink)
        Public Property Links As IReadOnlyList(Of KitAboutLink)
        Public Property Credits As IReadOnlyList(Of KitAboutCredit)
        Public Property Companions As IReadOnlyList(Of KitAboutLink)
        Public Property Labels As KitAboutLabels
        Public Property ExtraContentTitle As String
        Public Property ExtraContent As Func(Of FrameworkElement)
        Public Property OpenLink As Action(Of KitAboutLink)
        Public Property OpenUrl As Action(Of Uri)

        Public Function EffectiveLabels() As KitAboutLabels
            Return If(Labels, New KitAboutLabels())
        End Function

        Public Function EffectiveProductName() As String
            If Not String.IsNullOrWhiteSpace(ProductName) Then Return ProductName.Trim()
            If Identity IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(Identity.Product) Then Return Identity.Product.Trim()
            Return ""
        End Function

        Public Function EffectiveVersion() As String
            If Not String.IsNullOrWhiteSpace(Version) Then Return KitAboutVersion.Normalize(Version)
            Return KitAboutVersion.FromAssembly(Assembly)
        End Function

        Public Function EffectiveLogo() As ImageSource
            If Logo IsNot Nothing Then Return Logo
            If LogoProvider IsNot Nothing AndAlso Identity IsNot Nothing Then
                Dim rendition As KitIdentityRendition = Identity.FindAboutRendition()
                If rendition IsNot Nothing Then
                    Return LogoProvider.Invoke(rendition)
                End If
            End If
            Return Nothing
        End Function

        ''' <summary>True when a host callback exists to open <paramref name="link"/> on user click.</summary>
        Public Function CanOpen(link As KitAboutLink) As Boolean
            If link Is Nothing Then Return False
            If link.OpenAction IsNot Nothing Then Return True
            If Not link.HasAddress Then Return False
            If OpenLink IsNot Nothing Then Return True
            Dim parsed As Uri = Nothing
            Return OpenUrl IsNot Nothing AndAlso Uri.TryCreate(link.Address, UriKind.Absolute, parsed)
        End Function

        ''' <summary>Invokes the host opening policy for <paramref name="link"/> (never calls Process.Start).</summary>
        Public Function InvokeOpen(link As KitAboutLink) As Boolean
            If link Is Nothing Then Return False
            If link.OpenAction IsNot Nothing Then
                link.OpenAction.Invoke()
                Return True
            End If
            If Not link.HasAddress Then Return False
            If OpenLink IsNot Nothing Then
                OpenLink.Invoke(link)
                Return True
            End If
            Dim parsed As Uri = Nothing
            If OpenUrl IsNot Nothing AndAlso Uri.TryCreate(link.Address, UriKind.Absolute, parsed) Then
                OpenUrl.Invoke(parsed)
                Return True
            End If
            Return False
        End Function

    End Class

End Namespace
