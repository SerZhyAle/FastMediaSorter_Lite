Option Explicit On
Option Strict On
Option Infer On
Option Compare Binary

Imports System
Imports System.Collections.Generic
Imports System.Collections.ObjectModel
Imports System.Globalization

''' <summary>
''' Numeric CLI version parsed from cliVersion (major, major.minor, or major.minor.patch).
''' </summary>
Public NotInheritable Class FileEngineVersion
    Implements IComparable(Of FileEngineVersion), IEquatable(Of FileEngineVersion)

    Public ReadOnly Property RawText As String
    Public ReadOnly Property Major As Integer
    Public ReadOnly Property Minor As Integer
    Public ReadOnly Property Patch As Integer

    Public Sub New(major As Integer, minor As Integer, Optional patch As Integer = 0, Optional rawText As String = "")
        If major < 0 Then Throw New ArgumentOutOfRangeException(NameOf(major))
        If minor < 0 Then Throw New ArgumentOutOfRangeException(NameOf(minor))
        If patch < 0 Then Throw New ArgumentOutOfRangeException(NameOf(patch))
        Me.Major = major
        Me.Minor = minor
        Me.Patch = patch
        If String.IsNullOrWhiteSpace(rawText) Then
            Me.RawText = major.ToString(CultureInfo.InvariantCulture) & "." &
                         minor.ToString(CultureInfo.InvariantCulture) & "." &
                         patch.ToString(CultureInfo.InvariantCulture)
        Else
            Me.RawText = rawText.Trim()
        End If
    End Sub

    Public Shared Function TryParse(text As String, ByRef version As FileEngineVersion) As Boolean
        version = Nothing
        If String.IsNullOrWhiteSpace(text) Then Return False
        Dim trimmed As String = text.Trim()
        Dim parts As String() = trimmed.Split(New Char() {"."c})
        If parts.Length < 1 OrElse parts.Length > 3 Then Return False

        Dim parsed(2) As Integer
        For i As Integer = 0 To parts.Length - 1
            Dim segment As String = parts(i)
            If segment.Length = 0 Then Return False
            For cIdx As Integer = 0 To segment.Length - 1
                If segment(cIdx) < "0"c OrElse segment(cIdx) > "9"c Then Return False
            Next
            Dim value As Integer
            If Not Integer.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, value) Then
                Return False
            End If
            parsed(i) = value
        Next

        version = New FileEngineVersion(parsed(0), parsed(1), parsed(2), trimmed)
        Return True
    End Function

    Public Function CompareTo(other As FileEngineVersion) As Integer Implements IComparable(Of FileEngineVersion).CompareTo
        If other Is Nothing Then Return 1
        Dim c As Integer = Major.CompareTo(other.Major)
        If c <> 0 Then Return c
        c = Minor.CompareTo(other.Minor)
        If c <> 0 Then Return c
        Return Patch.CompareTo(other.Patch)
    End Function

    Public Overloads Function Equals(other As FileEngineVersion) As Boolean Implements IEquatable(Of FileEngineVersion).Equals
        If other Is Nothing Then Return False
        Return Major = other.Major AndAlso Minor = other.Minor AndAlso Patch = other.Patch
    End Function

    Public Overrides Function Equals(obj As Object) As Boolean
        Return Equals(TryCast(obj, FileEngineVersion))
    End Function

    Public Overrides Function GetHashCode() As Integer
#If NETFRAMEWORK Then
        Return CombineHash3(Major, Minor, Patch)
#Else
        Return HashCode.Combine(Major, Minor, Patch)
#End If
    End Function

    ''' <summary>
    ''' Overflow-safe 32-bit hash combiner for VB.NET checked integer arithmetic (FMSWIN-1298).
    ''' </summary>
    Friend Shared Function CombineHash3(h1 As Integer, h2 As Integer, h3 As Integer) As Integer
        Dim hash As Long = 17L
        hash = ((hash * 31L) + CLng(h1)) And &HFFFFFFFFL
        hash = ((hash * 31L) + CLng(h2)) And &HFFFFFFFFL
        hash = ((hash * 31L) + CLng(h3)) And &HFFFFFFFFL
        If hash > CLng(Integer.MaxValue) Then
            Return CInt(hash - &H100000000L)
        End If
        Return CInt(hash)
    End Function

    Public Overrides Function ToString() As String
        Return RawText
    End Function

    Public Shared Operator =(left As FileEngineVersion, right As FileEngineVersion) As Boolean
        If Object.ReferenceEquals(left, right) Then Return True
        If left Is Nothing OrElse right Is Nothing Then Return False
        Return left.Equals(right)
    End Operator

    Public Shared Operator <>(left As FileEngineVersion, right As FileEngineVersion) As Boolean
        Return Not (left = right)
    End Operator

    Public Shared Operator <(left As FileEngineVersion, right As FileEngineVersion) As Boolean
        If left Is Nothing Then Return right IsNot Nothing
        Return left.CompareTo(right) < 0
    End Operator

    Public Shared Operator <=(left As FileEngineVersion, right As FileEngineVersion) As Boolean
        If left Is Nothing Then Return True
        Return left.CompareTo(right) <= 0
    End Operator

    Public Shared Operator >(left As FileEngineVersion, right As FileEngineVersion) As Boolean
        If left Is Nothing Then Return False
        Return left.CompareTo(right) > 0
    End Operator

    Public Shared Operator >=(left As FileEngineVersion, right As FileEngineVersion) As Boolean
        If left Is Nothing Then Return right Is Nothing
        Return left.CompareTo(right) >= 0
    End Operator

End Class

''' <summary>
''' One engine operation declared under families[].operations[] in filedo commands --json.
''' </summary>
Public NotInheritable Class FileEngineOperationInfo

    Private ReadOnly _optionSet As HashSet(Of String)

    Public ReadOnly Property Name As String
    Public ReadOnly Property Family As String
    Public ReadOnly Property Aliases As IReadOnlyList(Of String)
    Public ReadOnly Property Options As IReadOnlyCollection(Of String)
    Public ReadOnly Property SupportsJson As Boolean

    Friend Sub New(
        name As String,
        family As String,
        aliases As IList(Of String),
        options As IEnumerable(Of String),
        supportsJson As Boolean)
        Me.Name = If(name, "").Trim()
        Me.Family = If(family, "").Trim()
        Me.SupportsJson = supportsJson

        Dim aliasList As New List(Of String)()
        If aliases IsNot Nothing Then
            For Each a As String In aliases
                If Not String.IsNullOrWhiteSpace(a) Then aliasList.Add(a.Trim())
            Next
        End If
        Me.Aliases = aliasList.AsReadOnly()

        _optionSet = New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim optionList As New List(Of String)()
        If options IsNot Nothing Then
            For Each opt As String In options
                If Not String.IsNullOrWhiteSpace(opt) Then
                    Dim trimmed As String = opt.Trim()
                    If _optionSet.Add(trimmed) Then
                        optionList.Add(trimmed)
                    End If
                End If
            Next
        End If
        Me.Options = optionList.AsReadOnly()
    End Sub

    Public Function HasOption(optionName As String) As Boolean
        If String.IsNullOrWhiteSpace(optionName) Then Return False
        Return _optionSet.Contains(optionName.Trim())
    End Function

End Class

''' <summary>
''' Parsed capability manifest produced by filedo commands --json (WINDOWS-FILE-ENGINE v0.1 rule 3).
''' Engine operations come strictly from families[].operations[] and never from commands[] alone.
''' </summary>
Public NotInheritable Class FileEngineManifest

    Private ReadOnly _operationsMap As Dictionary(Of String, FileEngineOperationInfo)
    Private ReadOnly _aliasLookup As Dictionary(Of String, FileEngineOperationInfo)

    Public ReadOnly Property ExePath As String
    Public ReadOnly Property LastWriteTimeUtc As DateTime
    Public ReadOnly Property CliVersionText As String
    Public ReadOnly Property CliVersion As FileEngineVersion
    Public ReadOnly Property SchemaVersion As Integer
    Public ReadOnly Property Product As String
    Public ReadOnly Property Families As IReadOnlyList(Of String)
    Public ReadOnly Property Operations As IReadOnlyDictionary(Of String, FileEngineOperationInfo)
    Public ReadOnly Property WindowCommands As IReadOnlyCollection(Of String)

    Private Sub New(
        exePath As String,
        lastWriteTimeUtc As DateTime,
        cliVersionText As String,
        cliVersion As FileEngineVersion,
        schemaVersion As Integer,
        product As String,
        families As List(Of String),
        operations As Dictionary(Of String, FileEngineOperationInfo),
        aliasLookup As Dictionary(Of String, FileEngineOperationInfo),
        windowCommands As List(Of String))
        Me.ExePath = exePath
        Me.LastWriteTimeUtc = lastWriteTimeUtc.ToUniversalTime()
        Me.CliVersionText = cliVersionText
        Me.CliVersion = cliVersion
        Me.SchemaVersion = schemaVersion
        Me.Product = product
        Me.Families = families.AsReadOnly()
        Me._operationsMap = operations
        Me._aliasLookup = aliasLookup
        Me.Operations = New ReadOnlyDictionary(Of String, FileEngineOperationInfo)(operations)
        Me.WindowCommands = windowCommands.AsReadOnly()
    End Sub

    Public Function HasOperation(operationName As String) As Boolean
        Dim op As FileEngineOperationInfo = Nothing
        Return TryGetOperation(operationName, op)
    End Function

    Public Function TryGetOperation(operationName As String, ByRef operation As FileEngineOperationInfo) As Boolean
        operation = Nothing
        If String.IsNullOrWhiteSpace(operationName) Then Return False
        Dim key As String = operationName.Trim()
        If _operationsMap.TryGetValue(key, operation) Then Return True
        Return _aliasLookup.TryGetValue(key, operation)
    End Function

    Public Function HasOption(operationName As String, optionName As String) As Boolean
        Dim op As FileEngineOperationInfo = Nothing
        If Not TryGetOperation(operationName, op) Then Return False
        Return op.HasOption(optionName)
    End Function

    Public Function SupportsNoHist(operationName As String) As Boolean
        Return HasOption(operationName, "nohist")
    End Function

    Public Function SupportsOperationAndOptions(operationName As String, requiredOptions As IEnumerable(Of String)) As Boolean
        Dim op As FileEngineOperationInfo = Nothing
        If Not TryGetOperation(operationName, op) Then Return False
        If requiredOptions Is Nothing Then Return True
        For Each opt As String In requiredOptions
            If String.IsNullOrWhiteSpace(opt) Then Continue For
            If Not op.HasOption(opt) Then Return False
        Next
        Return True
    End Function

    Public Function FilterSupportedOptions(operationName As String, candidateOptions As IEnumerable(Of String)) As IReadOnlyList(Of String)
        Dim result As New List(Of String)()
        If candidateOptions Is Nothing Then Return result.AsReadOnly()
        Dim op As FileEngineOperationInfo = Nothing
        If Not TryGetOperation(operationName, op) Then Return result.AsReadOnly()
        For Each opt As String In candidateOptions
            If String.IsNullOrWhiteSpace(opt) Then Continue For
            Dim trimmed As String = opt.Trim()
            If op.HasOption(trimmed) Then
                result.Add(trimmed)
            End If
        Next
        Return result.AsReadOnly()
    End Function

    Public Shared Function TryParse(
        json As String,
        exePath As String,
        lastWriteTimeUtc As DateTime,
        ByRef manifest As FileEngineManifest,
        ByRef errorReason As String) As Boolean

        manifest = Nothing
        errorReason = ""

        Dim jsonObject As String = FileEngineJson.ExtractLastJsonObject(json)
        If jsonObject.Length = 0 Then
            errorReason = "invalid-json"
            Return False
        End If

        Dim root As Dictionary(Of String, Object) = Nothing
        If Not FileEngineJson.TryDeserializeDictionary(jsonObject, root) Then
            errorReason = "invalid-json"
            Return False
        End If

        Dim cliVersionText As String = FileEngineJson.GetString(root, "cliVersion").Trim()
        Dim cliVersion As FileEngineVersion = Nothing
        If Not FileEngineVersion.TryParse(cliVersionText, cliVersion) Then
            errorReason = "missing-cli-version"
            Return False
        End If

        Dim schemaVersion As Integer = 0
        If Not FileEngineJson.TryGetInt32(root, "schemaVersion", schemaVersion) Then
            schemaVersion = 0
        End If
        Dim product As String = FileEngineJson.GetString(root, "product")

        Dim families As New List(Of String)()
        Dim operations As New Dictionary(Of String, FileEngineOperationInfo)(StringComparer.OrdinalIgnoreCase)
        Dim aliasLookup As New Dictionary(Of String, FileEngineOperationInfo)(StringComparer.OrdinalIgnoreCase)

        Dim familyItems As Object() = FileEngineJson.GetArray(root, "families")
        For Each rawFamily As Object In familyItems
            Dim familyDict As Dictionary(Of String, Object) = TryCast(rawFamily, Dictionary(Of String, Object))
            If familyDict Is Nothing Then Continue For
            Dim familyName As String = FileEngineJson.GetString(familyDict, "name").Trim()
            If familyName.Length > 0 Then
                families.Add(familyName)
            End If

            Dim opItems As Object() = FileEngineJson.GetArray(familyDict, "operations")
            For Each rawOp As Object In opItems
                Dim opDict As Dictionary(Of String, Object) = TryCast(rawOp, Dictionary(Of String, Object))
                If opDict Is Nothing Then Continue For
                Dim opName As String = FileEngineJson.GetString(opDict, "name").Trim()
                If opName.Length = 0 Then Continue For

                Dim aliases As List(Of String) = FileEngineJson.GetStringList(opDict, "aliases")
                Dim options As List(Of String) = FileEngineJson.GetStringList(opDict, "options")
                Dim supportsJson As Boolean = FileEngineJson.GetBoolean(opDict, "supportsJson", False)
                Dim opInfo As New FileEngineOperationInfo(opName, familyName, aliases, options, supportsJson)
                operations(opName) = opInfo
                For Each a As String In opInfo.Aliases
                    If Not aliasLookup.ContainsKey(a) Then
                        aliasLookup(a) = opInfo
                    End If
                Next
            Next
        Next

        ' Record window/app commands separately; never merge commands[] into engine Operations.
        Dim windowCommands As New List(Of String)()
        Dim cmdSet As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim commandItems As Object() = FileEngineJson.GetArray(root, "commands")
        For Each rawCmd As Object In commandItems
            Dim cmdDict As Dictionary(Of String, Object) = TryCast(rawCmd, Dictionary(Of String, Object))
            If cmdDict Is Nothing Then Continue For
            Dim cmdName As String = FileEngineJson.GetString(cmdDict, "name").Trim()
            If cmdName.Length > 0 AndAlso cmdSet.Add(cmdName) Then
                windowCommands.Add(cmdName)
            End If
        Next

        If operations.Count = 0 Then
            errorReason = "missing-families"
            Return False
        End If

        Dim normalizedExe As String = FileEnginePaths.NormalizePath(exePath)
        If normalizedExe.Length = 0 Then
            normalizedExe = If(exePath, "").Trim()
        End If

        manifest = New FileEngineManifest(
            normalizedExe,
            lastWriteTimeUtc,
            cliVersionText,
            cliVersion,
            schemaVersion,
            product,
            families,
            operations,
            aliasLookup,
            windowCommands)
        Return True
    End Function

End Class
