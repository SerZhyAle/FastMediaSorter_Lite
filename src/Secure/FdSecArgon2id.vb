#If Not NETFRAMEWORK Then
Option Strict On

Imports System.Numerics
Imports System.Runtime.CompilerServices
Imports System.Runtime.InteropServices
Imports System.Runtime.Intrinsics
Imports System.Runtime.Intrinsics.X86
Imports System.Threading.Tasks

''' <summary>
''' Selects the BlaMka compression implementation used by <see cref="FdSecArgon2id"/>.
''' Production callers use <see cref="Auto"/>; tests pass explicit values to verify
''' byte-for-byte parity across every supported path.
''' </summary>
Friend Enum Argon2idBackend
    Auto = 0
    Avx2 = 1
    Sse2 = 2
    Scalar = 3
End Enum

''' <summary>
''' Parallel, SIMD-accelerated RFC 9106 Argon2id (version 0x13) for the .NET 10 mainline
''' viewer.
'''
''' Why a local implementation instead of BouncyCastle's Argon2BytesGenerator:
''' BouncyCastle 2.7.0 is single-threaded and scalar, spending ~155-300 ms on the v1 FDSEC
''' profile (m=65536 KiB, t=3, p=4). Parallelizing the four lanes across processor cores
''' and accelerating BlaMka with AVX2/SSE2 keeps the exact 64 MiB working set and adds no
''' new managed or native dependency.
'''
''' Zero cryptography library imports live in this file: initial hash H_0 and variable
''' length hash H' delegate to <see cref="FdSecPrimitives.Blake2b"/>.
''' </summary>
Friend Module FdSecArgon2id

    Private Const BlockUInt64Length As Integer = 128
    Private Const BlockByteLength As Integer = 1024
    Private Const SyncPoints As Integer = 4
    Private Const Argon2TypeId As UInteger = 2UI
    Private Const Argon2Version13 As UInteger = &H13UI
    Private Const PreHashDigestLength As Integer = 64
    Private Const PreHashSeedLength As Integer = 72

    Private ReadOnly RotR24Mask256 As Vector256(Of Byte) = Vector256.Create(
        CByte(3), CByte(4), CByte(5), CByte(6), CByte(7), CByte(0), CByte(1), CByte(2),
        CByte(11), CByte(12), CByte(13), CByte(14), CByte(15), CByte(8), CByte(9), CByte(10),
        CByte(3), CByte(4), CByte(5), CByte(6), CByte(7), CByte(0), CByte(1), CByte(2),
        CByte(11), CByte(12), CByte(13), CByte(14), CByte(15), CByte(8), CByte(9), CByte(10))

    Private ReadOnly RotR16Mask256 As Vector256(Of Byte) = Vector256.Create(
        CByte(2), CByte(3), CByte(4), CByte(5), CByte(6), CByte(7), CByte(0), CByte(1),
        CByte(10), CByte(11), CByte(12), CByte(13), CByte(14), CByte(15), CByte(8), CByte(9),
        CByte(2), CByte(3), CByte(4), CByte(5), CByte(6), CByte(7), CByte(0), CByte(1),
        CByte(10), CByte(11), CByte(12), CByte(13), CByte(14), CByte(15), CByte(8), CByte(9))

    Friend Function ResolveBackend(requested As Argon2idBackend) As Argon2idBackend
        Select Case requested
            Case Argon2idBackend.Auto
                If Avx2.IsSupported Then Return Argon2idBackend.Avx2
                If Sse2.IsSupported Then Return Argon2idBackend.Sse2
                Return Argon2idBackend.Scalar
            Case Argon2idBackend.Avx2
                If Not Avx2.IsSupported Then Throw New PlatformNotSupportedException("AVX2 is not supported on this CPU")
                Return Argon2idBackend.Avx2
            Case Argon2idBackend.Sse2
                If Not Sse2.IsSupported Then Throw New PlatformNotSupportedException("SSE2 is not supported on this CPU")
                Return Argon2idBackend.Sse2
            Case Argon2idBackend.Scalar
                Return Argon2idBackend.Scalar
            Case Else
                Throw New ArgumentOutOfRangeException(NameOf(requested))
        End Select
    End Function

    Friend Function Derive(password As Byte(), salt As Byte(),
                           iterations As Integer, memoryKib As Integer, lanes As Integer,
                           outputLength As Integer,
                           Optional secret As Byte() = Nothing,
                           Optional associatedData As Byte() = Nothing,
                           Optional backend As Argon2idBackend = Argon2idBackend.Auto) As Byte()
        If iterations < 1 Then Throw New ArgumentOutOfRangeException(NameOf(iterations), "iterations must be >= 1")
        If lanes < 1 Then Throw New ArgumentOutOfRangeException(NameOf(lanes), "lanes must be >= 1")
        If memoryKib < 8 * lanes Then Throw New ArgumentOutOfRangeException(NameOf(memoryKib), "memoryKib must be >= 8 * lanes")
        If outputLength < 4 Then Throw New ArgumentOutOfRangeException(NameOf(outputLength), "outputLength must be >= 4")

        Dim pwd As Byte() = If(password, Array.Empty(Of Byte)())
        Dim slt As Byte() = If(salt, Array.Empty(Of Byte)())
        Dim sec As Byte() = If(secret, Array.Empty(Of Byte)())
        Dim ad As Byte() = If(associatedData, Array.Empty(Of Byte)())
        Dim activeBackend As Argon2idBackend = ResolveBackend(backend)

        ' RFC 9106 §3.2 geometry. H_0 receives memoryKib (m), while address blocks use memoryBlocks (m').
        Dim segmentLength As Integer = memoryKib \ (SyncPoints * lanes)
        Dim laneLength As Integer = segmentLength * SyncPoints
        Dim memoryBlocks As Integer = laneLength * lanes

        Dim h0 As Byte() = ComputeInitialHash(pwd, slt, sec, ad, iterations, memoryKib, lanes, outputLength)
        Dim memory(memoryBlocks * BlockUInt64Length - 1) As ULong
        Dim seed(PreHashSeedLength - 1) As Byte
        Dim finalBlock(BlockUInt64Length - 1) As ULong
        Dim finalBytes(BlockByteLength - 1) As Byte
        Try
            Array.Copy(h0, 0, seed, 0, PreHashDigestLength)
            For lane As Integer = 0 To lanes - 1
                FdSecPrimitives.WriteUInt32Le(seed, PreHashDigestLength + 4, CUInt(lane))
                For blockIdx As Integer = 0 To 1
                    FdSecPrimitives.WriteUInt32Le(seed, PreHashDigestLength, CUInt(blockIdx))
                    Dim blockBytes As Byte() = Blake2bLong(seed, BlockByteLength)
                    Try
                        Dim baseOffset As Integer = (lane * laneLength + blockIdx) * BlockUInt64Length
                        For i As Integer = 0 To BlockUInt64Length - 1
                            memory(baseOffset + i) = FdSecPrimitives.ReadUInt64Le(blockBytes, i * 8)
                        Next
                    Finally
                        FdSecPrimitives.Wipe(blockBytes)
                    End Try
                Next
            Next
            FdSecPrimitives.Wipe(h0)
            FdSecPrimitives.Wipe(seed)

            Dim useParallel As Boolean = (lanes > 1 AndAlso Environment.ProcessorCount > 1)
            Dim options As ParallelOptions = Nothing
            If useParallel Then
                options = New ParallelOptions() With {.MaxDegreeOfParallelism = Math.Min(lanes, Environment.ProcessorCount)}
            End If

            For pass As Integer = 0 To iterations - 1
                For slice As Integer = 0 To SyncPoints - 1
                    If useParallel Then
                        Dim currentPass As Integer = pass
                        Dim currentSlice As Integer = slice
                        Parallel.For(0, lanes, options, Sub(lane As Integer)
                                                             FillSegment(memory, memoryBlocks, laneLength, segmentLength,
                                                                         lanes, iterations, currentPass, lane, currentSlice, activeBackend)
                                                         End Sub)
                    Else
                        For lane As Integer = 0 To lanes - 1
                            FillSegment(memory, memoryBlocks, laneLength, segmentLength,
                                        lanes, iterations, pass, lane, slice, activeBackend)
                        Next
                    End If
                Next
            Next

            For lane As Integer = 0 To lanes - 1
                Dim lastOffset As Integer = (lane * laneLength + laneLength - 1) * BlockUInt64Length
                For i As Integer = 0 To BlockUInt64Length - 1
                    finalBlock(i) = finalBlock(i) Xor memory(lastOffset + i)
                Next
            Next

            For i As Integer = 0 To BlockUInt64Length - 1
                Dim value As ULong = finalBlock(i)
                Dim byteOffset As Integer = i * 8
                For b As Integer = 0 To 7
                    finalBytes(byteOffset + b) = CByte((value >> (b * 8)) And &HFFUL)
                Next
            Next

            Return Blake2bLong(finalBytes, outputLength)
        Finally
            Array.Clear(memory, 0, memory.Length)
            Array.Clear(finalBlock, 0, finalBlock.Length)
            FdSecPrimitives.Wipe(finalBytes)
            FdSecPrimitives.Wipe(h0)
            FdSecPrimitives.Wipe(seed)
        End Try
    End Function

    Private Function ComputeInitialHash(password As Byte(), salt As Byte(), secret As Byte(), associatedData As Byte(),
                                        iterations As Integer, memoryKib As Integer, lanes As Integer,
                                        outputLength As Integer) As Byte()
        Return FdSecPrimitives.Blake2b(
            512,
            UInt32Le(CUInt(lanes)),
            UInt32Le(CUInt(outputLength)),
            UInt32Le(CUInt(memoryKib)),
            UInt32Le(CUInt(iterations)),
            UInt32Le(Argon2Version13),
            UInt32Le(Argon2TypeId),
            UInt32Le(CUInt(password.Length)), password,
            UInt32Le(CUInt(salt.Length)), salt,
            UInt32Le(CUInt(secret.Length)), secret,
            UInt32Le(CUInt(associatedData.Length)), associatedData)
    End Function

    Private Function UInt32Le(value As UInteger) As Byte()
        Dim buffer(3) As Byte
        FdSecPrimitives.WriteUInt32Le(buffer, 0, value)
        Return buffer
    End Function

    ''' <summary>RFC 9106 §3.3 variable-length BLAKE2b hash H'.</summary>
    Private Function Blake2bLong(input As Byte(), outputLength As Integer) As Byte()
        Dim lenBytes As Byte() = UInt32Le(CUInt(outputLength))
        If outputLength <= 64 Then
            Return FdSecPrimitives.Blake2b(outputLength * 8, lenBytes, input)
        End If

        Dim r As Integer = ((outputLength + 31) \ 32) - 2
        Dim result(outputLength - 1) As Byte
        Dim v As Byte() = Nothing
        Dim vLast As Byte() = Nothing
        Try
            v = FdSecPrimitives.Blake2b(512, lenBytes, input)
            Array.Copy(v, 0, result, 0, 32)
            For i As Integer = 2 To r
                Dim nextV As Byte() = FdSecPrimitives.Blake2b(512, v)
                FdSecPrimitives.Wipe(v)
                v = nextV
                Array.Copy(v, 0, result, (i - 1) * 32, 32)
            Next
            Dim lastLen As Integer = outputLength - 32 * r
            vLast = FdSecPrimitives.Blake2b(lastLen * 8, v)
            Array.Copy(vLast, 0, result, 32 * r, lastLen)
            Return result
        Finally
            FdSecPrimitives.Wipe(v)
            FdSecPrimitives.Wipe(vLast)
        End Try
    End Function

    Private Sub FillSegment(memory As ULong(), memoryBlocks As Integer, laneLength As Integer, segmentLength As Integer,
                            lanes As Integer, iterations As Integer, pass As Integer, lane As Integer, slice As Integer,
                            backend As Argon2idBackend)
        Dim dataIndependent As Boolean = (pass = 0 AndAlso slice < (SyncPoints \ 2))
        Dim startingIndex As Integer = If(pass = 0 AndAlso slice = 0, 2, 0)

        Dim tmpR(BlockUInt64Length - 1) As ULong
        Dim workZ(BlockUInt64Length - 1) As ULong
        Dim zeroBlock As ULong() = Nothing
        Dim inputBlock As ULong() = Nothing
        Dim addrMid As ULong() = Nothing
        Dim addressBlock As ULong() = Nothing

        Try
            If dataIndependent Then
                ReDim zeroBlock(BlockUInt64Length - 1)
                ReDim inputBlock(BlockUInt64Length - 1)
                ReDim addrMid(BlockUInt64Length - 1)
                ReDim addressBlock(BlockUInt64Length - 1)

                inputBlock(0) = CULng(pass)
                inputBlock(1) = CULng(lane)
                inputBlock(2) = CULng(slice)
                inputBlock(3) = CULng(memoryBlocks)
                inputBlock(4) = CULng(iterations)
                inputBlock(5) = CULng(Argon2TypeId)
                inputBlock(6) = 0UL

                If pass = 0 AndAlso slice = 0 Then
                    NextAddresses(zeroBlock, inputBlock, addrMid, addressBlock, tmpR, workZ, backend)
                End If
            End If

            Dim currOffset As Integer = lane * laneLength + slice * segmentLength + startingIndex
            Dim prevOffset As Integer = If(currOffset Mod laneLength = 0, currOffset + laneLength - 1, currOffset - 1)
            Dim xorWithOld As Boolean = (pass > 0)

            For index As Integer = startingIndex To segmentLength - 1
                Dim pseudoRand As ULong
                If dataIndependent Then
                    Dim addrIdx As Integer = index And 127
                    If addrIdx = 0 Then
                        NextAddresses(zeroBlock, inputBlock, addrMid, addressBlock, tmpR, workZ, backend)
                    End If
                    pseudoRand = addressBlock(addrIdx)
                Else
                    pseudoRand = memory(prevOffset * BlockUInt64Length)
                End If

                Dim j1 As ULong = pseudoRand And &HFFFFFFFFUL
                Dim j2 As ULong = pseudoRand >> 32
                Dim refLane As Integer = If(pass = 0 AndAlso slice = 0, lane, CInt(j2 Mod CULng(lanes)))
                Dim refIndex As Integer = IndexAlpha(pass, slice, index, laneLength, segmentLength, refLane = lane, j1)
                Dim refOffset As Integer = refLane * laneLength + refIndex

                FillBlock(memory, prevOffset * BlockUInt64Length,
                          memory, refOffset * BlockUInt64Length,
                          memory, currOffset * BlockUInt64Length,
                          tmpR, workZ, xorWithOld, backend)

                prevOffset = currOffset
                currOffset += 1
            Next
        Finally
            Array.Clear(tmpR, 0, tmpR.Length)
            Array.Clear(workZ, 0, workZ.Length)
            If zeroBlock IsNot Nothing Then Array.Clear(zeroBlock, 0, zeroBlock.Length)
            If inputBlock IsNot Nothing Then Array.Clear(inputBlock, 0, inputBlock.Length)
            If addrMid IsNot Nothing Then Array.Clear(addrMid, 0, addrMid.Length)
            If addressBlock IsNot Nothing Then Array.Clear(addressBlock, 0, addressBlock.Length)
        End Try
    End Sub

    Private Sub NextAddresses(zeroBlock As ULong(), inputBlock As ULong(), addrMid As ULong(), addressBlock As ULong(),
                              tmpR As ULong(), workZ As ULong(), backend As Argon2idBackend)
        inputBlock(6) = Add64(inputBlock(6), 1UL)
        FillBlock(zeroBlock, 0, inputBlock, 0, addrMid, 0, tmpR, workZ, False, backend)
        FillBlock(zeroBlock, 0, addrMid, 0, addressBlock, 0, tmpR, workZ, False, backend)
    End Sub

    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Private Function IndexAlpha(pass As Integer, slice As Integer, index As Integer,
                                laneLength As Integer, segmentLength As Integer,
                                sameLane As Boolean, j1 As ULong) As Integer
        Dim referenceAreaSize As ULong
        If pass = 0 Then
            If slice = 0 Then
                referenceAreaSize = CULng(index - 1)
            ElseIf sameLane Then
                referenceAreaSize = CULng(slice * segmentLength + index - 1)
            Else
                referenceAreaSize = CULng(slice * segmentLength + If(index = 0, -1, 0))
            End If
        ElseIf sameLane Then
            referenceAreaSize = CULng(laneLength - segmentLength + index - 1)
        Else
            referenceAreaSize = CULng(laneLength - segmentLength + If(index = 0, -1, 0))
        End If

        Dim relativePosition As ULong = (j1 * j1) >> 32
        relativePosition = referenceAreaSize - 1UL - ((referenceAreaSize * relativePosition) >> 32)

        Dim startPosition As Integer = 0
        If pass <> 0 AndAlso slice <> SyncPoints - 1 Then
            startPosition = (slice + 1) * segmentLength
        End If

        Return CInt((CULng(startPosition) + relativePosition) Mod CULng(laneLength))
    End Function

    Private Sub FillBlock(prev As ULong(), prevBase As Integer,
                          ref As ULong(), refBase As Integer,
                          dst As ULong(), dstBase As Integer,
                          tmpR As ULong(), workZ As ULong(),
                          xorWithOld As Boolean, backend As Argon2idBackend)
        Select Case backend
            Case Argon2idBackend.Avx2
                FillBlockAvx2(prev, prevBase, ref, refBase, dst, dstBase, tmpR, workZ, xorWithOld)
            Case Argon2idBackend.Sse2
                FillBlockSse2(prev, prevBase, ref, refBase, dst, dstBase, tmpR, workZ, xorWithOld)
            Case Else
                FillBlockScalar(prev, prevBase, ref, refBase, dst, dstBase, tmpR, workZ, xorWithOld)
        End Select
    End Sub

    ' ---------------------------------------------------------------- AVX2 ----

    Private Sub FillBlockAvx2(prev As ULong(), prevBase As Integer,
                              ref As ULong(), refBase As Integer,
                              dst As ULong(), dstBase As Integer,
                              tmpR As ULong(), workZ As ULong(),
                              xorWithOld As Boolean)
        For i As Integer = 0 To 124 Step 4
            Dim r As Vector256(Of ULong) = Avx2.Xor(
                Vector256.LoadUnsafe(prev(prevBase + i)),
                Vector256.LoadUnsafe(ref(refBase + i)))
            Vector256.StoreUnsafe(r, tmpR(i))
            Vector256.StoreUnsafe(r, workZ(i))
        Next

        For row As Integer = 0 To 112 Step 16
            Dim r0 As Vector256(Of ULong) = Vector256.LoadUnsafe(workZ(row))
            Dim r1 As Vector256(Of ULong) = Vector256.LoadUnsafe(workZ(row + 4))
            Dim r2 As Vector256(Of ULong) = Vector256.LoadUnsafe(workZ(row + 8))
            Dim r3 As Vector256(Of ULong) = Vector256.LoadUnsafe(workZ(row + 12))
            RoundAvx2(r0, r1, r2, r3)
            Vector256.StoreUnsafe(r0, workZ(row))
            Vector256.StoreUnsafe(r1, workZ(row + 4))
            Vector256.StoreUnsafe(r2, workZ(row + 8))
            Vector256.StoreUnsafe(r3, workZ(row + 12))
        Next

        For col As Integer = 0 To 14 Step 2
            Dim r0 As Vector256(Of ULong) = Vector256.Create(
                Vector128.LoadUnsafe(workZ(col)),
                Vector128.LoadUnsafe(workZ(16 + col)))
            Dim r1 As Vector256(Of ULong) = Vector256.Create(
                Vector128.LoadUnsafe(workZ(32 + col)),
                Vector128.LoadUnsafe(workZ(48 + col)))
            Dim r2 As Vector256(Of ULong) = Vector256.Create(
                Vector128.LoadUnsafe(workZ(64 + col)),
                Vector128.LoadUnsafe(workZ(80 + col)))
            Dim r3 As Vector256(Of ULong) = Vector256.Create(
                Vector128.LoadUnsafe(workZ(96 + col)),
                Vector128.LoadUnsafe(workZ(112 + col)))
            RoundAvx2(r0, r1, r2, r3)
            Vector128.StoreUnsafe(r0.GetLower(), workZ(col))
            Vector128.StoreUnsafe(r0.GetUpper(), workZ(16 + col))
            Vector128.StoreUnsafe(r1.GetLower(), workZ(32 + col))
            Vector128.StoreUnsafe(r1.GetUpper(), workZ(48 + col))
            Vector128.StoreUnsafe(r2.GetLower(), workZ(64 + col))
            Vector128.StoreUnsafe(r2.GetUpper(), workZ(80 + col))
            Vector128.StoreUnsafe(r3.GetLower(), workZ(96 + col))
            Vector128.StoreUnsafe(r3.GetUpper(), workZ(112 + col))
        Next

        If xorWithOld Then
            For i As Integer = 0 To 124 Step 4
                Dim nextVal As Vector256(Of ULong) = Avx2.Xor(
                    Vector256.LoadUnsafe(dst(dstBase + i)),
                    Avx2.Xor(Vector256.LoadUnsafe(workZ(i)), Vector256.LoadUnsafe(tmpR(i))))
                Vector256.StoreUnsafe(nextVal, dst(dstBase + i))
            Next
        Else
            For i As Integer = 0 To 124 Step 4
                Dim nextVal As Vector256(Of ULong) = Avx2.Xor(
                    Vector256.LoadUnsafe(workZ(i)),
                    Vector256.LoadUnsafe(tmpR(i)))
                Vector256.StoreUnsafe(nextVal, dst(dstBase + i))
            Next
        End If
    End Sub

    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Private Sub RoundAvx2(ByRef r0 As Vector256(Of ULong), ByRef r1 As Vector256(Of ULong),
                          ByRef r2 As Vector256(Of ULong), ByRef r3 As Vector256(Of ULong))
        HalfRoundAvx2(r0, r1, r2, r3)
        r1 = Avx2.Permute4x64(r1, CByte(&H39))
        r2 = Avx2.Permute4x64(r2, CByte(&H4E))
        r3 = Avx2.Permute4x64(r3, CByte(&H93))
        HalfRoundAvx2(r0, r1, r2, r3)
        r1 = Avx2.Permute4x64(r1, CByte(&H93))
        r2 = Avx2.Permute4x64(r2, CByte(&H4E))
        r3 = Avx2.Permute4x64(r3, CByte(&H39))
    End Sub

    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Private Sub HalfRoundAvx2(ByRef r0 As Vector256(Of ULong), ByRef r1 As Vector256(Of ULong),
                              ByRef r2 As Vector256(Of ULong), ByRef r3 As Vector256(Of ULong))
        r0 = BlaMka256(r0, r1)
        r3 = Avx2.Shuffle(Avx2.Xor(r3, r0).AsUInt32(), CByte(&HB1)).AsUInt64()
        r2 = BlaMka256(r2, r3)
        r1 = Avx2.Shuffle(Avx2.Xor(r1, r2).AsByte(), RotR24Mask256).AsUInt64()
        r0 = BlaMka256(r0, r1)
        r3 = Avx2.Shuffle(Avx2.Xor(r3, r0).AsByte(), RotR16Mask256).AsUInt64()
        r2 = BlaMka256(r2, r3)
        Dim x As Vector256(Of ULong) = Avx2.Xor(r1, r2)
        r1 = Avx2.Xor(Avx2.Add(x, x), Avx2.ShiftRightLogical(x, CByte(63)))
    End Sub

    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Private Function BlaMka256(a As Vector256(Of ULong), b As Vector256(Of ULong)) As Vector256(Of ULong)
        Dim prod As Vector256(Of ULong) = Avx2.Multiply(a.AsUInt32(), b.AsUInt32())
        Return Avx2.Add(Avx2.Add(a, b), Avx2.Add(prod, prod))
    End Function

    ' ---------------------------------------------------------------- SSE2 ----

    Private Sub FillBlockSse2(prev As ULong(), prevBase As Integer,
                              ref As ULong(), refBase As Integer,
                              dst As ULong(), dstBase As Integer,
                              tmpR As ULong(), workZ As ULong(),
                              xorWithOld As Boolean)
        For i As Integer = 0 To 126 Step 2
            Dim r As Vector128(Of ULong) = Sse2.Xor(
                Vector128.LoadUnsafe(prev(prevBase + i)),
                Vector128.LoadUnsafe(ref(refBase + i)))
            Vector128.StoreUnsafe(r, tmpR(i))
            Vector128.StoreUnsafe(r, workZ(i))
        Next

        For row As Integer = 0 To 112 Step 16
            Dim r0L As Vector128(Of ULong) = Vector128.LoadUnsafe(workZ(row))
            Dim r0H As Vector128(Of ULong) = Vector128.LoadUnsafe(workZ(row + 2))
            Dim r1L As Vector128(Of ULong) = Vector128.LoadUnsafe(workZ(row + 4))
            Dim r1H As Vector128(Of ULong) = Vector128.LoadUnsafe(workZ(row + 6))
            Dim r2L As Vector128(Of ULong) = Vector128.LoadUnsafe(workZ(row + 8))
            Dim r2H As Vector128(Of ULong) = Vector128.LoadUnsafe(workZ(row + 10))
            Dim r3L As Vector128(Of ULong) = Vector128.LoadUnsafe(workZ(row + 12))
            Dim r3H As Vector128(Of ULong) = Vector128.LoadUnsafe(workZ(row + 14))
            RoundSse2(r0L, r0H, r1L, r1H, r2L, r2H, r3L, r3H)
            Vector128.StoreUnsafe(r0L, workZ(row))
            Vector128.StoreUnsafe(r0H, workZ(row + 2))
            Vector128.StoreUnsafe(r1L, workZ(row + 4))
            Vector128.StoreUnsafe(r1H, workZ(row + 6))
            Vector128.StoreUnsafe(r2L, workZ(row + 8))
            Vector128.StoreUnsafe(r2H, workZ(row + 10))
            Vector128.StoreUnsafe(r3L, workZ(row + 12))
            Vector128.StoreUnsafe(r3H, workZ(row + 14))
        Next

        For col As Integer = 0 To 14 Step 2
            Dim r0L As Vector128(Of ULong) = Vector128.LoadUnsafe(workZ(col))
            Dim r0H As Vector128(Of ULong) = Vector128.LoadUnsafe(workZ(16 + col))
            Dim r1L As Vector128(Of ULong) = Vector128.LoadUnsafe(workZ(32 + col))
            Dim r1H As Vector128(Of ULong) = Vector128.LoadUnsafe(workZ(48 + col))
            Dim r2L As Vector128(Of ULong) = Vector128.LoadUnsafe(workZ(64 + col))
            Dim r2H As Vector128(Of ULong) = Vector128.LoadUnsafe(workZ(80 + col))
            Dim r3L As Vector128(Of ULong) = Vector128.LoadUnsafe(workZ(96 + col))
            Dim r3H As Vector128(Of ULong) = Vector128.LoadUnsafe(workZ(112 + col))
            RoundSse2(r0L, r0H, r1L, r1H, r2L, r2H, r3L, r3H)
            Vector128.StoreUnsafe(r0L, workZ(col))
            Vector128.StoreUnsafe(r0H, workZ(16 + col))
            Vector128.StoreUnsafe(r1L, workZ(32 + col))
            Vector128.StoreUnsafe(r1H, workZ(48 + col))
            Vector128.StoreUnsafe(r2L, workZ(64 + col))
            Vector128.StoreUnsafe(r2H, workZ(80 + col))
            Vector128.StoreUnsafe(r3L, workZ(96 + col))
            Vector128.StoreUnsafe(r3H, workZ(112 + col))
        Next

        If xorWithOld Then
            For i As Integer = 0 To 126 Step 2
                Dim nextVal As Vector128(Of ULong) = Sse2.Xor(
                    Vector128.LoadUnsafe(dst(dstBase + i)),
                    Sse2.Xor(Vector128.LoadUnsafe(workZ(i)), Vector128.LoadUnsafe(tmpR(i))))
                Vector128.StoreUnsafe(nextVal, dst(dstBase + i))
            Next
        Else
            For i As Integer = 0 To 126 Step 2
                Dim nextVal As Vector128(Of ULong) = Sse2.Xor(
                    Vector128.LoadUnsafe(workZ(i)),
                    Vector128.LoadUnsafe(tmpR(i)))
                Vector128.StoreUnsafe(nextVal, dst(dstBase + i))
            Next
        End If
    End Sub

    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Private Sub RoundSse2(ByRef r0L As Vector128(Of ULong), ByRef r0H As Vector128(Of ULong),
                          ByRef r1L As Vector128(Of ULong), ByRef r1H As Vector128(Of ULong),
                          ByRef r2L As Vector128(Of ULong), ByRef r2H As Vector128(Of ULong),
                          ByRef r3L As Vector128(Of ULong), ByRef r3H As Vector128(Of ULong))
        HalfRoundSse2(r0L, r1L, r2L, r3L)
        HalfRoundSse2(r0H, r1H, r2H, r3H)

        Dim t1L As Vector128(Of ULong) = Sse2.Shuffle(r1L.AsDouble(), r1H.AsDouble(), CByte(1)).AsUInt64()
        Dim t1H As Vector128(Of ULong) = Sse2.Shuffle(r1H.AsDouble(), r1L.AsDouble(), CByte(1)).AsUInt64()
        r1L = t1L : r1H = t1H

        Dim t2 As Vector128(Of ULong) = r2L
        r2L = r2H : r2H = t2

        Dim t3L As Vector128(Of ULong) = Sse2.Shuffle(r3H.AsDouble(), r3L.AsDouble(), CByte(1)).AsUInt64()
        Dim t3H As Vector128(Of ULong) = Sse2.Shuffle(r3L.AsDouble(), r3H.AsDouble(), CByte(1)).AsUInt64()
        r3L = t3L : r3H = t3H

        HalfRoundSse2(r0L, r1L, r2L, r3L)
        HalfRoundSse2(r0H, r1H, r2H, r3H)

        t1L = Sse2.Shuffle(r1H.AsDouble(), r1L.AsDouble(), CByte(1)).AsUInt64()
        t1H = Sse2.Shuffle(r1L.AsDouble(), r1H.AsDouble(), CByte(1)).AsUInt64()
        r1L = t1L : r1H = t1H

        t2 = r2L
        r2L = r2H : r2H = t2

        t3L = Sse2.Shuffle(r3L.AsDouble(), r3H.AsDouble(), CByte(1)).AsUInt64()
        t3H = Sse2.Shuffle(r3H.AsDouble(), r3L.AsDouble(), CByte(1)).AsUInt64()
        r3L = t3L : r3H = t3H
    End Sub

    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Private Sub HalfRoundSse2(ByRef r0 As Vector128(Of ULong), ByRef r1 As Vector128(Of ULong),
                              ByRef r2 As Vector128(Of ULong), ByRef r3 As Vector128(Of ULong))
        r0 = BlaMka128(r0, r1)
        r3 = RotR128(Sse2.Xor(r3, r0), CByte(32))
        r2 = BlaMka128(r2, r3)
        r1 = RotR128(Sse2.Xor(r1, r2), CByte(24))
        r0 = BlaMka128(r0, r1)
        r3 = RotR128(Sse2.Xor(r3, r0), CByte(16))
        r2 = BlaMka128(r2, r3)
        r1 = RotR128(Sse2.Xor(r1, r2), CByte(63))
    End Sub

    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Private Function BlaMka128(a As Vector128(Of ULong), b As Vector128(Of ULong)) As Vector128(Of ULong)
        Dim prod As Vector128(Of ULong) = Sse2.Multiply(a.AsUInt32(), b.AsUInt32())
        Return Sse2.Add(Sse2.Add(a, b), Sse2.Add(prod, prod))
    End Function

    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Private Function RotR128(v As Vector128(Of ULong), bits As Byte) As Vector128(Of ULong)
        Return Sse2.Or(Sse2.ShiftRightLogical(v, bits), Sse2.ShiftLeftLogical(v, CByte(64 - CInt(bits))))
    End Function

    ' -------------------------------------------------------------- Scalar ----

    Private Sub FillBlockScalar(prev As ULong(), prevBase As Integer,
                                ref As ULong(), refBase As Integer,
                                dst As ULong(), dstBase As Integer,
                                tmpR As ULong(), workZ As ULong(),
                                xorWithOld As Boolean)
        For i As Integer = 0 To BlockUInt64Length - 1
            Dim v As ULong = prev(prevBase + i) Xor ref(refBase + i)
            tmpR(i) = v
            workZ(i) = v
        Next

        For row As Integer = 0 To 112 Step 16
            RoundScalar(workZ,
                        row, row + 1, row + 2, row + 3,
                        row + 4, row + 5, row + 6, row + 7,
                        row + 8, row + 9, row + 10, row + 11,
                        row + 12, row + 13, row + 14, row + 15)
        Next

        For col As Integer = 0 To 14 Step 2
            RoundScalar(workZ,
                        col, col + 1, col + 16, col + 17,
                        col + 32, col + 33, col + 48, col + 49,
                        col + 64, col + 65, col + 80, col + 81,
                        col + 96, col + 97, col + 112, col + 113)
        Next

        If xorWithOld Then
            For i As Integer = 0 To BlockUInt64Length - 1
                dst(dstBase + i) = dst(dstBase + i) Xor workZ(i) Xor tmpR(i)
            Next
        Else
            For i As Integer = 0 To BlockUInt64Length - 1
                dst(dstBase + i) = workZ(i) Xor tmpR(i)
            Next
        End If
    End Sub

    Private Sub RoundScalar(s As ULong(),
                            v0 As Integer, v1 As Integer, v2 As Integer, v3 As Integer,
                            v4 As Integer, v5 As Integer, v6 As Integer, v7 As Integer,
                            v8 As Integer, v9 As Integer, v10 As Integer, v11 As Integer,
                            v12 As Integer, v13 As Integer, v14 As Integer, v15 As Integer)
        GbScalar(s(v0), s(v4), s(v8), s(v12))
        GbScalar(s(v1), s(v5), s(v9), s(v13))
        GbScalar(s(v2), s(v6), s(v10), s(v14))
        GbScalar(s(v3), s(v7), s(v11), s(v15))
        GbScalar(s(v0), s(v5), s(v10), s(v15))
        GbScalar(s(v1), s(v6), s(v11), s(v12))
        GbScalar(s(v2), s(v7), s(v8), s(v13))
        GbScalar(s(v3), s(v4), s(v9), s(v14))
    End Sub

    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Private Sub GbScalar(ByRef a As ULong, ByRef b As ULong, ByRef c As ULong, ByRef d As ULong)
        a = BlaMkaScalar(a, b)
        d = BitOperations.RotateRight(d Xor a, 32)
        c = BlaMkaScalar(c, d)
        b = BitOperations.RotateRight(b Xor c, 24)
        a = BlaMkaScalar(a, b)
        d = BitOperations.RotateRight(d Xor a, 16)
        c = BlaMkaScalar(c, d)
        b = BitOperations.RotateRight(b Xor c, 63)
    End Sub

    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Private Function BlaMkaScalar(a As ULong, b As ULong) As ULong
        Dim xy As ULong = (a And &HFFFFFFFFUL) * (b And &HFFFFFFFFUL)
        Return Add64(Add64(a, b), xy << 1)
    End Function

    ''' <summary>Modulo-2^64 addition safe under VB's default overflow checking.</summary>
    <MethodImpl(MethodImplOptions.AggressiveInlining)>
    Private Function Add64(a As ULong, b As ULong) As ULong
        Dim lo As ULong = (a And &HFFFFFFFFUL) + (b And &HFFFFFFFFUL)
        Dim hi As ULong = ((a >> 32) + (b >> 32) + (lo >> 32)) And &HFFFFFFFFUL
        Return (hi << 32) Or (lo And &HFFFFFFFFUL)
    End Function

End Module
#End If
