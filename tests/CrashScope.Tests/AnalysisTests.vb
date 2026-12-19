Imports System.Collections.Generic
Imports System.Linq
Imports Xunit

Namespace CrashScope

    Public Class AnalysisTests

        Private Const KernelOutput As String =
"Loading Dump File [C:\Windows\Minidump\121925-9781-01.dmp]
Mini Kernel Dump File: Only registers and stack trace are available
BugCheck 133, {1, 1e00, fffff80548cfb320, 0}

*** WARNING: Unable to verify timestamp for nvlddmkm.sys
Probably caused by : nvlddmkm.sys ( nvlddmkm+12f3a1 )

Followup:     MachineOwner
---------

*******************************************************************************
*                                                                             *
*                        Bugcheck Analysis                                    *
*                                                                             *
*******************************************************************************

DPC_WATCHDOG_VIOLATION (133)
The DPC watchdog detected a prolonged run time at an IRQL of DISPATCH_LEVEL
Arguments:
Arg1: 0000000000000001, The system cumulatively spent an extended period of time at

Debugging Details:
------------------

BUGCHECK_CODE:  133

BUGCHECK_P1: 1

BUGCHECK_P2: 1e00

BUGCHECK_P3: fffff80548cfb320

BUGCHECK_P4: 0

PROCESS_NAME:  System

SYMBOL_NAME:  nvlddmkm+12f3a1

MODULE_NAME: nvlddmkm

IMAGE_NAME:  nvlddmkm.sys

FAILURE_BUCKET_ID:  0x133_ISR_nvlddmkm!unknown_function

OSBUILD:  26100
"

        Private Const AppOutput As String =
"Loading Dump File [C:\Users\bob\AppData\Local\CrashDumps\game.exe.4412.dmp]
User Mini Dump File: Only registers, stack and portions of memory are available

*******************************************************************************
*                        Exception Analysis                                   *
*******************************************************************************

EXCEPTION_RECORD:  (.exr -1)
ExceptionAddress: 00007ffd1a2b3c4d (overlay64!Hook+0x2d)
   ExceptionCode: c0000005 (Access violation)

PROCESS_NAME:  game.exe

ERROR_CODE: (NTSTATUS) 0xc0000005 - The instruction at 0x%p referenced memory at 0x%p.

EXCEPTION_CODE_STR:  c0000005

MODULE_NAME: overlay64

IMAGE_NAME:  overlay64.dll

FAILURE_BUCKET_ID:  NULL_POINTER_READ_c0000005_overlay64.dll!Hook
"

        <Fact>
        Public Sub ParsesKernelAnalysis()
            Dim a = CdbParser.Parse(KernelOutput)
            Assert.Equal(&H133UI, a.BugCheckCode)
            Assert.Equal("DPC_WATCHDOG_VIOLATION", a.BugCheckName)
            Assert.Equal(4, a.BugCheckArgs.Count)
            Assert.Equal("nvlddmkm.sys", a.ImageName)
            Assert.Equal("nvlddmkm", a.ModuleName)
            Assert.Equal("System", a.ProcessName)
            Assert.Equal("0x133_ISR_nvlddmkm!unknown_function", a.FailureBucket)
            Assert.Equal("nvlddmkm.sys", a.ProbablyCausedBy)
            Assert.Equal(0UI, a.ExceptionCode)
            Assert.Equal("26100", a.OsBuild)
        End Sub

        <Fact>
        Public Sub ExplainsKernelCrashWithDriverAndVendorLink()
            Dim a = CdbParser.Parse(KernelOutput)
            Dim d As New DumpFile With {.Path = "C:\Windows\Minidump\x.dmp", .Kind = DumpKind.KernelMini}
            Explainer.Explain(d, a)
            Assert.Equal("DPC_WATCHDOG_VIOLATION (0x133)", a.Title)
            Assert.Contains("NVIDIA graphics driver", a.Summary)
            Assert.Equal("NVIDIA", a.DriverVendor)
            Assert.Equal(Verdict.Software, a.Verdict)
            Assert.Contains(a.Fixes, Function(f) f.Action = FixAction.DriverDownload AndAlso f.Url = DriverDb.NvidiaUrl)
            Assert.NotEmpty(a.Steps)
            Assert.Equal(a.Steps.Count, a.Steps.Distinct().Count())
        End Sub

        <Fact>
        Public Sub ParsesAppAnalysis()
            Dim a = CdbParser.Parse(AppOutput)
            Assert.Equal(0UI, a.BugCheckCode)
            Assert.Equal(&HC0000005UI, a.ExceptionCode)
            Assert.Equal("game.exe", a.ProcessName)
            Assert.Equal("overlay64.dll", a.ImageName)
            Dim d As New DumpFile With {.Path = "x.dmp", .Kind = DumpKind.App}
            Explainer.Explain(d, a)
            Assert.Equal("game.exe crashed (Access violation)", a.Title)
            Assert.Contains(a.Steps, Function(s) s.Contains("overlay64.dll") AndAlso s.Contains("not the program itself"))
        End Sub

        <Fact>
        Public Sub ExceptionRecordWinsOverManagedCode()
            Dim text = "EXCEPTION_RECORD:  (.exr -1)" & vbLf & "   ExceptionCode: 80131623" & vbLf & "PROCESS_NAME:  powershell.exe" & vbLf &
                       "EXCEPTION_CODE_STR:  80131506" & vbLf & "IMAGE_NAME:  powershell.exe" & vbLf
            Dim a = CdbParser.Parse(text)
            Assert.Equal(&H80131623UI, a.ExceptionCode)
            Explainer.Explain(New DumpFile With {.Kind = DumpKind.App}, a)
            Assert.Equal("powershell.exe crashed with .NET fail fast (0x80131623).", a.Summary)
        End Sub

        <Fact>
        Public Sub WrongSymbolsPlaceholdersAreIgnored()
            ' shortened from a real analysis on a Windows Insider build without matching symbols
            Dim text = String.Join(vbLf, {
                "***** OS symbols are WRONG. Please fix symbols to do analysis.",
                "EXCEPTION_RECORD:  (.exr -1)",
                "ExceptionAddress: 00007fff0b28bbcc (clr+0x000000000005bbcc)",
                "   ExceptionCode: c0000005 (Access violation)",
                "WRONG_SYMBOLS_TIMESTAMP: 363d4cb0",
                "FAULTING_MODULE: 00007fff2f250000 ntdll",
                "BUGCHECK_CODE:  363d4cb0",
                "EXCEPTION_CODE_STR:  363d4cb0",
                "EXCEPTION_STR:  WRONG_SYMBOLS",
                "PROCESS_NAME:  ntdll.wrong.symbols.dll",
                "IMAGE_NAME:  ntdll.wrong.symbols.dll",
                "MODULE_NAME: ntdll_wrong_symbols",
                "SYMBOL_NAME:  ntdll_wrong_symbols!363D4CB026C000",
                "FAILURE_BUCKET_ID:  WRONG_SYMBOLS_X64_26100.1.amd64fre_ntdll.wrong.symbols.dll!363D4CB026C000",
                ""})
            Dim a = CdbParser.Parse(text)
            Assert.True(a.SymbolsWrong)
            Assert.Equal(0UI, a.BugCheckCode)
            Assert.Equal(&HC0000005UI, a.ExceptionCode)
            Assert.Equal("clr.dll", a.ImageName)
            Assert.Equal("", a.ProcessName)
            Assert.Equal("", a.FailureBucket)
            Dim header As New CrashAnalysis With {.ProcessName = "mscorsvw.exe", .ProcessPath = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\mscorsvw.exe",
                                                  .ImageName = "clr.dll", .ExceptionCode = &HC0000005UI}
            CdbParser.MergeHeader(a, header, False, "mscorsvw.exe")
            Dim d As New DumpFile With {.Kind = DumpKind.App}
            Explainer.Explain(d, a)
            Assert.Equal("mscorsvw.exe crashed (Access violation)", a.Title)
            Assert.Equal("mscorsvw.exe crashed with Access violation (0xC0000005) in clr.dll.", a.Summary)
            Assert.False(a.HasBugCheck)
            Assert.Contains(a.Steps, Function(x) x.Contains("matching Windows symbols"))
        End Sub

        <Fact>
        Public Sub AppCrashNeverKeepsAStopCode()
            Dim a = CdbParser.Parse("BUGCHECK_CODE:  1234" & vbLf & "PROCESS_NAME:  app.exe" & vbLf)
            CdbParser.MergeHeader(a, New CrashAnalysis With {.ExceptionCode = &HC0000409UI, .ProcessName = "app.exe"}, False, "app.exe")
            Assert.Equal(0UI, a.BugCheckCode)
            Assert.Equal(&HC0000409UI, a.ExceptionCode)
        End Sub

        <Fact>
        Public Sub WheaIsHardware()
            Dim a As New CrashAnalysis With {.BugCheckCode = &H124UI, .ImageName = "hardware"}
            Explainer.Explain(New DumpFile With {.Kind = DumpKind.KernelMini}, a)
            Assert.Equal(Verdict.Hardware, a.Verdict)
            Assert.Contains(a.Fixes, Function(f) f.Action = FixAction.MemoryTest)
        End Sub

        <Fact>
        Public Sub UnknownStopCodeStillExplained()
            Dim a As New CrashAnalysis With {.BugCheckCode = &H999UI}
            Explainer.Explain(New DumpFile With {.Kind = DumpKind.KernelMini}, a)
            Assert.Contains("0x999", a.Title)
            Assert.NotEqual("", a.Explanation)
        End Sub

        <Fact>
        Public Sub EmptyAnalysisIsUnknown()
            Dim a As New CrashAnalysis()
            Explainer.Explain(New DumpFile With {.Kind = DumpKind.KernelMini}, a)
            Assert.Equal(Verdict.Unknown, a.Verdict)
        End Sub

        <Fact>
        Public Sub DriverLookupHandlesNamesPathsAndPrefixes()
            Assert.Equal("NVIDIA", DriverDb.Lookup("nvlddmkm.sys").Vendor)
            Assert.Equal("NVIDIA", DriverDb.Lookup("C:\Windows\System32\DriverStore\x\nvlddmkm.sys").Vendor)
            Assert.Equal("Intel", DriverDb.Lookup("Netwtw14.sys").Vendor)
            Assert.True(DriverDb.Lookup("ntoskrnl.exe").IsWindows)
            Assert.Null(DriverDb.Lookup("totallyunknown.sys"))
            Assert.Null(DriverDb.Lookup(""))
        End Sub

        <Fact>
        Public Sub ParseCodeAcceptsCommonForms()
            Assert.Equal(&H133UI, BugCheckDb.ParseCode("0x133"))
            Assert.Equal(&H133UI, BugCheckDb.ParseCode("133"))
            Assert.Equal(&HC0000005UI, BugCheckDb.ParseCode("c0000005"))
            Assert.Equal(&HFFFFF805UI, BugCheckDb.ParseCode("fffff805`00000000".Substring(0, 8)))
            Assert.Equal(0UI, BugCheckDb.ParseCode("nonsense"))
            Assert.Equal("0x133", BugCheckDb.Hex(&H133UI))
            Assert.Equal("0xC0000005", BugCheckDb.Hex(&HC0000005UI))
        End Sub

        <Fact>
        Public Sub KnowledgeBasesAreFilled()
            Assert.True(BugCheckDb.BugCheckCount() >= 40)
            Assert.True(DriverDb.Count() >= 100)
            For Each code In {&HAUI, &H1AUI, &H3BUI, &H50UI, &H7EUI, &H9FUI, &HD1UI, &HEFUI, &H116UI, &H124UI, &H133UI, &H139UI}
                Dim info = BugCheckDb.Lookup(code)
                Assert.NotNull(info)
                Assert.NotEmpty(info.Steps)
            Next
        End Sub

        <Fact>
        Public Sub OverallSeesRamPatternAndHardwareEvents()
            Dim mk = Function(code As UInteger, img As String) As DumpFile
                         Dim a As New CrashAnalysis With {.BugCheckCode = code, .ImageName = img}
                         Dim d As New DumpFile With {.Kind = DumpKind.KernelMini, .Analysis = a}
                         Explainer.Explain(d, a)
                         Return d
                     End Function
            Dim dumps = {mk(&H1AUI, "ntoskrnl.exe"), mk(&H50UI, "memory_corruption"), mk(&H3BUI, "ntoskrnl.exe"), mk(&HAUI, "")}
            Dim reasons As List(Of String) = Nothing
            Assert.Equal(Verdict.Hardware, Explainer.Overall(dumps, Nothing, reasons))
            Assert.Contains(reasons, Function(r) r.Contains("RAM"))

            Dim nv = {mk(&H133UI, "nvlddmkm.sys"), mk(&H116UI, "nvlddmkm.sys"), mk(&H7EUI, "nvlddmkm.sys")}
            Assert.Equal(Verdict.Software, Explainer.Overall(nv, Nothing, reasons))
            Assert.Contains(reasons, Function(r) r.Contains("nvlddmkm.sys") AndAlso r.Contains("3 of 3"))

            Dim whea As New EventFinding With {.Key = "WHEA/fatal", .Category = "Hardware", .Severity = Severity.Critical}
            whea.Events.Add(New LogEvent())
            Assert.Equal(Verdict.Hardware, Explainer.Overall(New DumpFile() {}, {whea}, reasons))
        End Sub
    End Class
End Namespace
