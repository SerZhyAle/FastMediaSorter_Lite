Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

Imports System.Collections.Generic
Imports System.IO

''' <summary>Why a candidate offered root or target path was refused (REMOTE-CONTROL 0.29 rule 33, P10a, P11).</summary>
Friend Enum PersonalOfferedPathRefusal
    None = 0
    InvalidPath = 1
    Traversal = 2
    SecretStore = 3
    NotFound = 4
End Enum

''' <summary>
''' Strict path confinement and secret-store protection for personal-mode offered drives and folders
''' (REMOTE-CONTROL 0.29 rule 33, P10a, P11).
''' Rejects ".." traversal, resolves symlinks and junctions at every path segment to their canonical
''' target, enforces segment-boundary matching, and refuses the programs' own secret stores even when
''' a whole drive such as C:\ is offered.
''' </summary>
Friend NotInheritable Class PersonalOfferedPathGuard

    Private Const MaxLinkHops As Integer = 32

    Private Sub New()
    End Sub

    ''' <summary>Canonical paths of the programs' own secret stores that must never be offered or
    ''' reached in personal mode (Share Manager, Viewer, Server edition, and DPAPI key stores).</summary>
    Friend Shared Function ProtectedSecretStoreRoots(Optional localAppData As String = Nothing,
                                                     Optional programData As String = Nothing,
                                                     Optional roamingAppData As String = Nothing) As IReadOnlyList(Of String)
        Dim localDir As String = If(String.IsNullOrWhiteSpace(localAppData),
                                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                    localAppData)
        Dim commonDir As String = If(String.IsNullOrWhiteSpace(programData),
                                     Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                                     programData)
        Dim roamingDir As String = If(String.IsNullOrWhiteSpace(roamingAppData),
                                      Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                                      roamingAppData)

        Dim list As New List(Of String)(5)
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        AddNormalized(list, seen, CombineIfPresent(localDir, "FastMediaSorterCompanion"))
        AddNormalized(list, seen, CombineIfPresent(localDir, "SZA", "FastMediaSorter"))
        AddNormalized(list, seen, CombineIfPresent(commonDir, "FastMediaSorterCompanion"))
        AddNormalized(list, seen, CombineIfPresent(roamingDir, "Microsoft", "Protect"))
        AddNormalized(list, seen, CombineIfPresent(localDir, "Microsoft", "Protect"))
        Return list.AsReadOnly()
    End Function

    Private Shared Function CombineIfPresent(baseDir As String, ParamArray parts As String()) As String
        If String.IsNullOrWhiteSpace(baseDir) Then Return ""
        Dim current As String = baseDir
        For Each part As String In parts
            current = Path.Combine(current, part)
        Next
        Return current
    End Function

    Private Shared Sub AddNormalized(list As List(Of String), seen As HashSet(Of String), raw As String)
        Dim norm As String = NormalizePath(raw)
        If norm.Length > 0 AndAlso seen.Add(norm) Then list.Add(norm)
    End Sub

    ''' <summary>Normalizes a Windows path: trims whitespace and quotes, rejects null bytes,
    ''' strips extended-length \\?\ prefixes, converts / to \, resolves relative segments when rooted,
    ''' keeps a trailing backslash only on drive roots (e.g. C:\). Returns "" when invalid or empty.</summary>
    Friend Shared Function NormalizePath(rawPath As String) As String
        If String.IsNullOrWhiteSpace(rawPath) Then Return ""
        Dim cleaned As String = rawPath.Trim().Trim(""""c)
        If cleaned.Length = 0 OrElse cleaned.IndexOf(ChrW(0)) >= 0 Then Return ""
        cleaned = StripExtendedPrefix(cleaned)
        cleaned = cleaned.Replace("/"c, "\"c)
        If cleaned.Length = 0 Then Return ""
        ' Bare drive letter with colon ("C:") means the drive root, not the process's per-drive cwd.
        If cleaned.Length = 2 AndAlso IsDriveLetter(cleaned(0)) AndAlso cleaned(1) = ":"c Then
            cleaned &= "\"
        End If
        If Not Path.IsPathRooted(cleaned) Then Return ""
        Dim full As String
        Try
            full = Path.GetFullPath(cleaned)
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException OrElse TypeOf ex Is PathTooLongException
            Return ""
        End Try
        full = StripExtendedPrefix(full).Replace("/"c, "\"c)
        If full.Length = 0 OrElse full.IndexOf(ChrW(0)) >= 0 Then Return ""
        If IsDriveRoot(full) Then
            Return Char.ToUpperInvariant(full(0)) & ":\"
        End If
        Return full.TrimEnd("\"c)
    End Function

    ''' <summary>True when a raw path string contains a ".." parent traversal segment.</summary>
    Friend Shared Function HasTraversalSegment(rawPath As String) As Boolean
        If String.IsNullOrEmpty(rawPath) Then Return False
        Dim parts As String() = rawPath.Split({"\"c, "/"c}, StringSplitOptions.RemoveEmptyEntries)
        For Each segment As String In parts
            If String.Equals(segment, "..", StringComparison.Ordinal) Then Return True
        Next
        Return False
    End Function

    ''' <summary>True when a relative subpath contains a ".." segment or attempts to root-escape
    ''' (drive letter, leading slash, UNC prefix, or null byte).</summary>
    Friend Shared Function ContainsParentTraversalSegment(relativePath As String) As Boolean
        If String.IsNullOrEmpty(relativePath) Then Return False
        If relativePath.IndexOf(ChrW(0)) >= 0 Then Return True
        If Path.IsPathRooted(relativePath) Then Return True
        If relativePath.StartsWith("\", StringComparison.Ordinal) OrElse relativePath.StartsWith("/", StringComparison.Ordinal) Then Return True
        If relativePath.Length >= 2 AndAlso IsDriveLetter(relativePath(0)) AndAlso relativePath(1) = ":"c Then Return True
        Return HasTraversalSegment(relativePath)
    End Function

    ''' <summary>Resolves <paramref name="rawPath"/> to its canonical target path by walking every
    ''' path segment from root to leaf and following symlinks/junctions. Returns False for empty,
    ''' invalid, unrooted paths, or symlink cycles exceeding <see cref="MaxLinkHops"/>.</summary>
    Friend Shared Function TryResolveCanonicalPath(rawPath As String, ByRef canonicalPath As String,
                                                   Optional resolveLink As Func(Of String, String) = Nothing) As Boolean
        canonicalPath = ""
        Dim start As String = NormalizePath(rawPath)
        If start.Length = 0 Then Return False

        Dim resolver As Func(Of String, String) = If(resolveLink, AddressOf ResolveFileSystemLink)
        Dim current As String = start
        Dim visited As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

        For hop As Integer = 0 To MaxLinkHops
            Dim normalized As String = NormalizePath(current)
            If normalized.Length = 0 Then Return False
            If Not visited.Add(normalized) Then Return False ' symlink/junction cycle

            Dim root As String = ""
            Try
                root = Path.GetPathRoot(normalized)
            Catch
                Return False
            End Try
            If String.IsNullOrEmpty(root) Then Return False

            Dim rest As String = normalized.Substring(root.Length)
            If rest.Length = 0 Then
                canonicalPath = normalized
                Return True
            End If

            Dim segments As String() = rest.Split({"\"c}, StringSplitOptions.RemoveEmptyEntries)
            Dim prefix As String = root
            Dim redirected As Boolean = False

            For i As Integer = 0 To segments.Length - 1
                prefix = Path.Combine(prefix, segments(i))
                Dim target As String = SafeResolveLink(resolver, prefix)
                If Not String.IsNullOrEmpty(target) Then
                    Dim resolvedTarget As String = target
                    If Not Path.IsPathRooted(resolvedTarget) Then
                        Dim parentDir As String = Path.GetDirectoryName(prefix)
                        If String.IsNullOrEmpty(parentDir) Then Return False
                        resolvedTarget = Path.Combine(parentDir, resolvedTarget)
                    End If
                    Dim rebuilt As String = resolvedTarget
                    For j As Integer = i + 1 To segments.Length - 1
                        rebuilt = Path.Combine(rebuilt, segments(j))
                    Next
                    current = rebuilt
                    redirected = True
                    Exit For
                End If
            Next

            If Not redirected Then
                canonicalPath = normalized
                Return True
            End If
        Next

        ' Too many redirect hops (loop).
        Return False
    End Function

    ''' <summary>Case-insensitive segment-boundary descendant check (C:\Photos2 never matches C:\Photos).</summary>
    Friend Shared Function IsSameOrDescendant(candidate As String, ancestor As String) As Boolean
        Dim normCandidate As String = NormalizePath(candidate)
        Dim normAncestor As String = NormalizePath(ancestor)
        If normCandidate.Length = 0 OrElse normAncestor.Length = 0 Then Return False
        If String.Equals(normCandidate, normAncestor, StringComparison.OrdinalIgnoreCase) Then Return True
        If normAncestor.EndsWith("\", StringComparison.Ordinal) Then
            Return normCandidate.StartsWith(normAncestor, StringComparison.OrdinalIgnoreCase)
        End If
        Return normCandidate.StartsWith(normAncestor & "\", StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>True when <paramref name="rawPath"/> or its canonical symlink/junction target lies at
    ''' or inside any protected secret store root.</summary>
    Friend Shared Function IsSecretStorePath(rawPath As String,
                                             Optional secretRoots As IEnumerable(Of String) = Nothing,
                                             Optional resolveLink As Func(Of String, String) = Nothing) As Boolean
        Dim roots As IEnumerable(Of String) = If(secretRoots, ProtectedSecretStoreRoots())
        Dim rawNorm As String = NormalizePath(rawPath)
        If rawNorm.Length > 0 Then
            For Each root As String In roots
                If IsSameOrDescendant(rawNorm, root) Then Return True
            Next
        End If
        Dim canonical As String = ""
        If Not TryResolveCanonicalPath(rawPath, canonical, resolveLink) Then Return False
        For Each root As String In roots
            If IsSameOrDescendant(canonical, root) Then Return True
        Next
        Return False
    End Function

    ''' <summary>Validates a candidate offered drive or folder root. Refuses empty/invalid/unrooted
    ''' paths, ".." traversal segments, symlink loops, and any path or link target inside a secret store.
    ''' Drive roots (e.g. C:\) are permitted; secret-store subpaths stay blocked by IsPathAllowed and
    ''' additive worker blockedPaths.</summary>
    Friend Shared Function ValidateOfferedRoot(rawPath As String,
                                               ByRef canonicalPath As String,
                                               ByRef refusalKind As PersonalOfferedPathRefusal,
                                               Optional secretRoots As IEnumerable(Of String) = Nothing,
                                               Optional resolveLink As Func(Of String, String) = Nothing) As Boolean
        canonicalPath = ""
        refusalKind = PersonalOfferedPathRefusal.None
        If String.IsNullOrWhiteSpace(rawPath) Then
            refusalKind = PersonalOfferedPathRefusal.InvalidPath
            Return False
        End If
        Dim cleaned As String = rawPath.Trim().Trim(""""c)
        If cleaned.Length = 0 OrElse cleaned.IndexOf(ChrW(0)) >= 0 Then
            refusalKind = PersonalOfferedPathRefusal.InvalidPath
            Return False
        End If
        If HasTraversalSegment(cleaned) Then
            refusalKind = PersonalOfferedPathRefusal.Traversal
            Return False
        End If
        Dim resolved As String = ""
        If Not TryResolveCanonicalPath(cleaned, resolved, resolveLink) Then
            refusalKind = PersonalOfferedPathRefusal.InvalidPath
            Return False
        End If
        If IsSecretStorePath(cleaned, secretRoots, resolveLink) OrElse IsSecretStorePath(resolved, secretRoots, Nothing) Then
            refusalKind = PersonalOfferedPathRefusal.SecretStore
            Return False
        End If
        canonicalPath = resolved
        Return True
    End Function

    ''' <summary>True iff <paramref name="candidatePath"/> resolves strictly inside one of
    ''' <paramref name="offeredRoots"/>, has no ".." traversal, and does not resolve into any secret store.</summary>
    Friend Shared Function IsPathAllowed(offeredRoots As IEnumerable(Of String),
                                         candidatePath As String,
                                         Optional secretRoots As IEnumerable(Of String) = Nothing,
                                         Optional resolveLink As Func(Of String, String) = Nothing) As Boolean
        If offeredRoots Is Nothing OrElse String.IsNullOrWhiteSpace(candidatePath) Then Return False
        Dim cleaned As String = candidatePath.Trim().Trim(""""c)
        If cleaned.Length = 0 OrElse cleaned.IndexOf(ChrW(0)) >= 0 Then Return False
        If HasTraversalSegment(cleaned) Then Return False

        Dim canonicalCandidate As String = ""
        If Not TryResolveCanonicalPath(cleaned, canonicalCandidate, resolveLink) Then Return False

        Dim effectiveSecrets As IEnumerable(Of String) = If(secretRoots, ProtectedSecretStoreRoots())
        If IsSecretStorePath(cleaned, effectiveSecrets, resolveLink) Then Return False
        If IsSecretStorePath(canonicalCandidate, effectiveSecrets, Nothing) Then Return False

        For Each offered As String In offeredRoots
            Dim canonicalRoot As String = ""
            Dim refusal As PersonalOfferedPathRefusal = PersonalOfferedPathRefusal.None
            If Not ValidateOfferedRoot(offered, canonicalRoot, refusal, effectiveSecrets, resolveLink) Then Continue For
            If IsSameOrDescendant(canonicalCandidate, canonicalRoot) Then Return True
        Next
        Return False
    End Function

    ''' <summary>Confinement check for a client-supplied relative path under one offered root.</summary>
    Friend Shared Function IsRelativePathAllowed(offeredRoots As IEnumerable(Of String),
                                                 rootPath As String,
                                                 relativeSubPath As String,
                                                 Optional secretRoots As IEnumerable(Of String) = Nothing,
                                                 Optional resolveLink As Func(Of String, String) = Nothing) As Boolean
        If offeredRoots Is Nothing OrElse String.IsNullOrWhiteSpace(rootPath) Then Return False
        If ContainsParentTraversalSegment(relativeSubPath) Then Return False
        Dim normalizedRoot As String = NormalizePath(rootPath)
        If normalizedRoot.Length = 0 Then Return False
        Dim combined As String = If(String.IsNullOrEmpty(relativeSubPath),
                                    normalizedRoot,
                                    Path.Combine(normalizedRoot, relativeSubPath.Replace("/"c, "\"c)))
        Return IsPathAllowed(offeredRoots, combined, secretRoots, resolveLink)
    End Function

    ''' <summary>True when <paramref name="path"/> is a drive root like "C:\".</summary>
    Friend Shared Function IsDriveRoot(path As String) As Boolean
        If String.IsNullOrEmpty(path) Then Return False
        Dim norm As String = path.Replace("/"c, "\"c)
        Return norm.Length = 3 AndAlso IsDriveLetter(norm(0)) AndAlso norm(1) = ":"c AndAlso norm(2) = "\"c
    End Function

    Private Shared Function IsDriveLetter(ch As Char) As Boolean
        Return (ch >= "A"c AndAlso ch <= "Z"c) OrElse (ch >= "a"c AndAlso ch <= "z"c)
    End Function

    Private Shared Function StripExtendedPrefix(path As String) As String
        If path.StartsWith("\\?\UNC\", StringComparison.OrdinalIgnoreCase) Then
            Return "\\" & path.Substring(8)
        End If
        If path.StartsWith("\\?\", StringComparison.Ordinal) Then
            Return path.Substring(4)
        End If
        Return path
    End Function

    Private Shared Function SafeResolveLink(resolver As Func(Of String, String), path As String) As String
        Try
            Return If(resolver(path), "")
        Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse
                                   TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
            Return ""
        End Try
    End Function

    Private Shared Function ResolveFileSystemLink(segmentPath As String) As String
        If Directory.Exists(segmentPath) Then
            Dim dirInfo As New DirectoryInfo(segmentPath)
            Dim target As FileSystemInfo = dirInfo.ResolveLinkTarget(returnFinalTarget:=True)
            If target IsNot Nothing Then Return target.FullName
        ElseIf File.Exists(segmentPath) Then
            Dim fileInfo As New FileInfo(segmentPath)
            Dim target As FileSystemInfo = fileInfo.ResolveLinkTarget(returnFinalTarget:=True)
            If target IsNot Nothing Then Return target.FullName
        End If
        Return ""
    End Function

End Class
