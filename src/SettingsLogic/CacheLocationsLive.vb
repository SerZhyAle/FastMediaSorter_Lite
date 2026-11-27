#If Not NETFRAMEWORK Then
Option Explicit On
Option Strict On
Option Compare Binary
Option Infer On

' FMSWIN-0393 specs/20 slice 20-A3a: the live folders behind StorageMeasurements. NOT linked into Lite.Tests: it names
' ThumbnailCacheStore (src/ThumbnailCache.vb) and OcrPaths (src/Ocr/TesseractOcrEngine.vb), which that project does not
' link. The modern project picks it up through ..\**\*.vb; src/FastMediaSorter.vbproj gets no entry.

''' <summary>Fills <see cref="CacheLocations"/> from the product's own stores.</summary>
Friend Module CacheLocationsLive

    ''' <summary>The five cache locations as the viewer uses them now.</summary>
    Friend Function Current() As CacheLocations
        Return New CacheLocations With {
            .DecodeDir = DecodeCacheStore.CacheDir(),
            .DecodePattern = DecodeCacheKey.File_Pattern,
            .ThumbnailDir = ThumbnailCacheStore.DefaultDirectory(),
            .ThumbnailPattern = ThumbnailCacheKey.File_Pattern,
            .OcrDir = OcrPaths.OcrCacheDir(),
            .ArchiveRoot = ArchivePaths.CacheRoot(),
            .RemoteRoot = RemoteCachePaths.CacheRoot(),
            .IsLiveProcess = Function(pid As Integer) ArchiveTempStore.IsLiveViewerProcess(pid, unknownIsLive:=True)
        }
    End Function

End Module
#End If
