Imports System.IO
Imports System.Text
Imports Xunit

Namespace CrashScope

    Public Class DumpHeaderTests

        Private Shared Function KernelHeader64(code As UInteger, ParamArray args As ULong()) As MemoryStream
            Dim b(&H2000 - 1) As Byte
            Encoding.ASCII.GetBytes("PAGEDU64").CopyTo(b, 0)
            BitConverter.GetBytes(code).CopyTo(b, &H38)
            For i As Integer = 0 To args.Length - 1
                BitConverter.GetBytes(args(i)).CopyTo(b, &H40 + i * 8)
            Next
            Return New MemoryStream(b)
        End Function

        <Fact>
        Public Sub ReadsKernelStopCodeAndArguments()
            Dim q = DumpHeader.Read(KernelHeader64(&H133UI, 1UL, &H1E00UL, &HFFFFF80012345678UL, 0UL))
            Assert.True(q.IsKernel)
            Assert.Equal(&H133UI, q.BugCheckCode)
            Assert.Equal(4, q.BugCheckArgs.Count)
            Assert.Equal(&H1E00UL, q.BugCheckArgs(1))
        End Sub

        <Fact>
        Public Sub ReadsKernelCrashTime()
            Dim ms = KernelHeader64(&H133UI)
            Dim crash As New DateTime(2026, 12, 18, 21, 30, 0, DateTimeKind.Utc)
            ms.Position = &HFA8
            ms.Write(BitConverter.GetBytes(crash.ToFileTimeUtc()), 0, 8)
            Dim q = DumpHeader.Read(ms)
            Assert.Equal(crash, q.DumpTime.ToUniversalTime())
            ' nonsense values are ignored
            Assert.Equal(DateTime.MinValue, DumpHeader.FromFileTime(0))
            Assert.Equal(DateTime.MinValue, DumpHeader.FromFileTime(Long.MaxValue))
            Assert.Equal(DateTime.MinValue, DumpHeader.Read(KernelHeader64(&H133UI)).DumpTime)
        End Sub

        <Fact>
        Public Sub NormalizesExtendedStopCodes()
            Dim q = DumpHeader.Read(KernelHeader64(&H1000007EUI))
            Dim a = DumpHeader.ToAnalysis(q)
            Assert.Equal(&H7EUI, a.BugCheckCode)
        End Sub

        <Fact>
        Public Sub Reads32BitKernelHeader()
            Dim b(&H1000 - 1) As Byte
            Encoding.ASCII.GetBytes("PAGEDUMP").CopyTo(b, 0)
            BitConverter.GetBytes(&HD1UI).CopyTo(b, &H20)
            BitConverter.GetBytes(7UI).CopyTo(b, &H24)
            Dim q = DumpHeader.Read(New MemoryStream(b))
            Assert.True(q.IsKernel)
            Assert.Equal(&HD1UI, q.BugCheckCode)
            Assert.Equal(7UL, q.BugCheckArgs(0))
        End Sub

        ''' <summary>A tiny but valid user-mode minidump: a module list (app.exe, crashy.dll) and an exception inside crashy.dll.</summary>
        Private Shared Function UserMinidump() As MemoryStream
            Dim ms As New MemoryStream()
            Dim w As New BinaryWriter(ms)
            ' header (32 bytes)
            w.Write(Encoding.ASCII.GetBytes("MDMP"))
            w.Write(&HA793UI)          ' version
            w.Write(2UI)               ' streams
            w.Write(32UI)              ' directory rva
            w.Write(0UI)               ' checksum
            w.Write(1700000000UI)      ' time stamp
            w.Write(0UL)               ' flags
            ' directory at 32: 2 entries x 12 bytes -> data starts at 56
            Dim excRva As UInteger = 56UI
            Dim excSize As UInteger = 168UI
            Dim modRva As UInteger = excRva + excSize
            w.Write(6UI) : w.Write(excSize) : w.Write(excRva)
            w.Write(4UI) : w.Write(4UI + 2UI * 108UI) : w.Write(modRva)
            ' exception stream
            w.Write(1234UI)            ' thread id
            w.Write(0UI)               ' alignment
            w.Write(&HC0000005UI)      ' code
            w.Write(0UI)               ' flags
            w.Write(0UL)               ' nested record
            w.Write(&H180001234UL)     ' address
            w.Write(New Byte(CInt(excSize) - 32 - 1) {})
            ' module list
            Dim namesRva As UInteger = modRva + 4UI + 2UI * 108UI
            w.Write(2UI)
            Dim names = {"C:\Program Files\App\app.exe", "C:\Program Files\App\crashy.dll"}
            Dim bases = {&H140000000UL, &H180000000UL}
            Dim nameRvas(1) As UInteger
            nameRvas(0) = namesRva
            nameRvas(1) = namesRva + 4UI + CUInt(Encoding.Unicode.GetByteCount(names(0)))
            For i As Integer = 0 To 1
                w.Write(bases(i))
                w.Write(&H10000UI)     ' size
                w.Write(0UI) : w.Write(0UI)
                w.Write(nameRvas(i))
                w.Write(New Byte(108 - 24 - 1) {})
            Next
            For i As Integer = 0 To 1
                Dim bytes = Encoding.Unicode.GetBytes(names(i))
                w.Write(CUInt(bytes.Length))
                w.Write(bytes)
            Next
            w.Flush()
            ms.Position = 0
            Return ms
        End Function

        <Fact>
        Public Sub ReadsUserMinidumpExceptionProcessAndModule()
            Dim q = DumpHeader.Read(UserMinidump())
            Assert.True(q.IsUserMinidump)
            Assert.Equal(&HC0000005UI, q.ExceptionCode)
            Assert.Equal("app.exe", q.ProcessImage)
            Assert.Equal("crashy.dll", q.FaultingModule)
            Assert.Equal("C:\Program Files\App\app.exe", q.ProcessPath)
            Assert.Equal("C:\Program Files\App\crashy.dll", q.FaultingModulePath)
            Assert.Equal(2023, q.DumpTime.ToUniversalTime().Year)
        End Sub

        <Fact>
        Public Sub UserMinidumpBecomesAppCrashExplanation()
            Dim a = DumpHeader.ToAnalysis(DumpHeader.Read(UserMinidump()))
            Dim d As New DumpFile With {.Path = "x.dmp", .Kind = DumpKind.App}
            Explainer.Explain(d, a)
            Assert.Equal("app.exe crashed (Access violation)", a.Title)
            Assert.Contains("crashy.dll", a.Summary)
            Assert.Equal(Verdict.Software, a.Verdict)
        End Sub

        <Fact>
        Public Sub GarbageAndTruncatedFilesDoNotThrow()
            Assert.False(DumpHeader.Read(New MemoryStream(New Byte(10) {})).IsKernel)
            Dim b(63) As Byte
            Encoding.ASCII.GetBytes("MDMP").CopyTo(b, 0)
            BitConverter.GetBytes(UInteger.MaxValue).CopyTo(b, 8)
            BitConverter.GetBytes(UInteger.MaxValue).CopyTo(b, 12)
            Dim q = DumpHeader.Read(New MemoryStream(b))
            Assert.True(q.IsUserMinidump)
            Assert.Equal(0UI, q.ExceptionCode)
        End Sub
    End Class
End Namespace
