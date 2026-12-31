#If Not NETFRAMEWORK Then
Option Strict On
Option Explicit On

Imports Sza.StreamsKit

Namespace Streams

    ''' <summary>
    ''' The closed value sets of the stream catalog's <c>language</c> and <c>country</c> columns (STREAM-BANK rule 14, item O)
    ''' and the fold that brings a raw playlist value into them, delegated to <see cref="CatalogFacetFolding"/>.
    ''' </summary>
    Friend NotInheritable Class StreamFacetFold

        Private Sub New()
        End Sub

        ''' <summary>What an unrecognised but non-blank language cell becomes (rule 14).</summary>
        Friend Const FallbackLanguage As String = "english"

        ''' <summary>True when <paramref name="name"/> is a canonical entry of the closed language vocabulary.</summary>
        Friend Shared Function IsLanguageName(name As String) As Boolean
            Return CatalogFacetFolding.IsLanguageName(name)
        End Function

        ''' <summary>True when <paramref name="code"/> is one of the officially assigned ISO 3166-1 alpha-2 codes.</summary>
        Friend Shared Function IsAssignedCountry(code As String) As Boolean
            Return CatalogFacetFolding.IsAssignedCountry(code)
        End Function

        ''' <summary>
        ''' Folds a raw <c>language</c> value to the closed set: canonical names, comma-joined, in order of first appearance.
        ''' Blank stays blank; a non-blank value that names no language is <see cref="FallbackLanguage"/>.
        ''' </summary>
        Friend Shared Function FoldLanguage(raw As String) As String
            Return If(CatalogFacetFolding.FoldLanguage(raw), String.Empty)
        End Function

        ''' <summary>
        ''' Folds a raw <c>country</c> value to one assigned ISO 3166-1 alpha-2 code (upper case) or to blank.
        ''' </summary>
        Friend Shared Function FoldCountry(raw As String) As String
            Return If(CatalogFacetFolding.FoldCountry(raw), String.Empty)
        End Function

    End Class

End Namespace
#End If
