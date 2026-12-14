Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Globalization
Imports Sza.UiKit.Host

Namespace Probe

    ''' <summary>One point of the layout matrix.</summary>
    Public NotInheritable Class ProbeScene
        Public Property Language As String = "ru"
        Public Property ScalePercent As Integer = 100
        Public Property InterfacePercent As Integer = 100
        Public Property TextPercent As Integer = 100
        Public Property Profile As KitProfile = KitProfile.Compact
        Public Property Theme As String = "light"
        Public Property SetId As String
        Public Property Size As String = "default"
        Public Property State As String = "default"

        Friend ReadOnly Property Factor As Double
            Get
                Return (InterfacePercent / 100.0) * (TextPercent / 100.0)
            End Get
        End Property

        Friend ReadOnly Property Dpi As Double
            Get
                Return ScalePercent / 100.0
            End Get
        End Property

        Friend Function Clone() As ProbeScene
            Return DirectCast(MemberwiseClone(), ProbeScene)
        End Function

        Friend Function LineFields() As String
            Dim profileName = If(Profile = KitProfile.Touch, "touch", If(Profile = KitProfile.Ordinary, "ordinary", "compact"))
            Return String.Join(" ", Language, ScalePercent.ToString(CultureInfo.InvariantCulture), SetId, profileName, State)
        End Function
    End Class

End Namespace
