Imports System.Collections.Generic
Imports System.Linq
Imports Xunit

Namespace CrashScope

    Public Class EventsAndMoreTests

        Private Shared Function Ev(log As String, provider As String, id As Integer, time As DateTime, Optional message As String = "", Optional props As String() = Nothing) As LogEvent
            Return New LogEvent With {.LogName = log, .Provider = provider, .EventId = id, .Time = time, .Level = 2, .Message = message,
                                      .Properties = New List(Of String)(If(props, Array.Empty(Of String)()))}
        End Function

        <Fact>
        Public Sub GroupsAppCrashesPerApp()
            Dim t As New DateTime(2026, 12, 1, 10, 0, 0)
            Dim evs = {
                Ev("Application", "Application Error", 1000, t, , {"game.exe", "1.0", "x", "d3d11.dll", "1", "x", "c0000005"}),
                Ev("Application", "Application Error", 1000, t.AddHours(1), , {"game.exe", "1.0", "x", "ntdll.dll", "1", "x", "0xc0000374"}),
                Ev("Application", "Application Error", 1000, t.AddHours(2), , {"other.exe", "1.0", "x", "other.dll", "1", "x", "c0000409"})}
            Dim f = EventKnowledge.Analyze(evs)
            Assert.Equal(2, f.Count)
            Dim game = f.First(Function(x) x.Title = "game.exe crashed")
            Assert.Equal(2, game.Count)
            ' the newest event decides the text
            Assert.Contains("ntdll.dll", game.Explanation)
            Assert.Contains("Heap corruption", game.Explanation)
        End Sub

        <Fact>
        Public Sub ClassifiesSystemEvents()
            Dim t = DateTime.Now
            Assert.Equal("Microsoft-Windows-Kernel-Power/41", EventKnowledge.Classify(Ev("System", "Microsoft-Windows-Kernel-Power", 41, t, , {"0"})).Key)
            Assert.True(EventKnowledge.Classify(Ev("System", "Microsoft-Windows-Kernel-Power", 41, t, , {"0"})).IsHardware)
            Assert.False(EventKnowledge.Classify(Ev("System", "Microsoft-Windows-Kernel-Power", 41, t, , {"307"})).IsHardware)
            Assert.Equal("WHEA/memory", EventKnowledge.Classify(Ev("System", "Microsoft-Windows-WHEA-Logger", 47, t)).Key)
            Assert.Equal("Disk/7", EventKnowledge.Classify(Ev("System", "disk", 7, t)).Key)
            Assert.Equal("Disk/129", EventKnowledge.Classify(Ev("System", "stornvme", 129, t)).Key)
            Assert.Equal("Display/4101", EventKnowledge.Classify(Ev("System", "Display", 4101, t)).Key)
            Assert.Null(EventKnowledge.Classify(Ev("System", "Some-Random-Provider", 7, t)))
            Dim bc = EventKnowledge.Classify(Ev("System", "Microsoft-Windows-WER-SystemErrorReporting", 1001, t, "The computer has rebooted from a bugcheck.  The bugcheck was: 0x00000133 (0x0000000000000001, ...)."))
            Assert.Contains("DPC_WATCHDOG_VIOLATION", bc.Explanation)
        End Sub

        <Fact>
        Public Sub IgnoresInformationEvents()
            Dim ok = Ev("System", "Microsoft-Windows-Ntfs", 98, DateTime.Now, "Volume C: is healthy.")
            ok.Level = 4
            Assert.Null(EventKnowledge.Classify(ok))
            ok.Level = 2
            Assert.NotNull(EventKnowledge.Classify(ok))
        End Sub

        <Fact>
        Public Sub DotNetCrashTakesAppNameFromMessage()
            Dim f = EventKnowledge.Classify(Ev("Application", ".NET Runtime", 1026, DateTime.Now, "Application: MyTool.exe" & vbCrLf & "CoreCLR Version: 10.0"))
            Assert.Equal(".NET error in MyTool.exe", f.Title)
        End Sub

        <Fact>
        Public Sub TimelineMergesAndSkipsDuplicateBlueScreens()
            Dim t As New DateTime(2026, 12, 10, 20, 0, 0)
            Dim dump As New DumpFile With {.Path = "C:\Windows\Minidump\a.dmp", .Kind = DumpKind.KernelMini, .Created = t,
                                           .Analysis = New CrashAnalysis With {.Title = "DPC_WATCHDOG_VIOLATION (0x133)"}}
            Dim bugcheck = EventKnowledge.Analyze({Ev("System", "Microsoft-Windows-WER-SystemErrorReporting", 1001, t.AddMinutes(2), "bugcheck 0x00000133"),
                                                   Ev("System", "disk", 153, t.AddDays(-1))})
            Dim rel = {New ReliabilityRecord With {.SourceName = "MsiInstaller", .EventId = 11707, .ProductName = "Some Driver Suite", .Time = t.AddDays(-2)},
                       New ReliabilityRecord With {.SourceName = "Application Error", .EventId = 1000, .Time = t.AddDays(-3)}}
            Dim items = Timeline.Build({dump}, bugcheck, rel)
            Assert.Equal(3, items.Count)
            Assert.Equal(TimelineKind.BlueScreen, items(0).Kind)
            Assert.Equal(TimelineKind.DiskError, items(1).Kind)
            Assert.Equal(TimelineKind.Install, items(2).Kind)
            Assert.Equal("Some Driver Suite", items(2).Title)
        End Sub

        <Fact>
        Public Sub TimelineSkipsAppCrashEventWhenDumpExists()
            Dim t As New DateTime(2026, 12, 10, 20, 0, 0)
            Dim dump As New DumpFile With {.Path = "C:\Users\a\AppData\Local\CrashDumps\game.exe.1.dmp", .Kind = DumpKind.App, .Created = t,
                                           .Analysis = New CrashAnalysis With {.ProcessName = "game.exe", .Title = "game.exe crashed"}}
            Dim f = EventKnowledge.Analyze({Ev("Application", "Application Error", 1000, t.AddSeconds(20), , {"game.exe", "1", "x", "a.dll", "1", "x", "c0000005"}),
                                            Ev("Application", "Application Error", 1000, t.AddHours(5), , {"game.exe", "1", "x", "a.dll", "1", "x", "c0000005"})})
            Dim items = Timeline.Build({dump}, f, Nothing)
            Assert.Equal(2, items.Count)
        End Sub

        <Fact>
        Public Sub UnknownExceptionCodeIsNotRepeated()
            Dim a As New CrashAnalysis With {.ExceptionCode = &HDEAD0001UI, .ProcessName = "x.exe"}
            Explainer.Explain(New DumpFile With {.Kind = DumpKind.App}, a)
            Assert.Equal("x.exe crashed (error 0xDEAD0001)", a.Title)
            Assert.Equal("x.exe crashed with error 0xDEAD0001.", a.Summary)
            Dim b As New CrashAnalysis With {.ExceptionCode = &H80131623UI, .ProcessName = "x.exe"}
            Explainer.Explain(New DumpFile With {.Kind = DumpKind.App}, b)
            Assert.Equal("x.exe crashed with .NET fail fast (0x80131623).", b.Summary)
        End Sub

        <Fact>
        Public Sub TimelineLabelsAndProductNames()
            Assert.Equal("Foo App 1.2", Timeline.ProductFromMessage("Product: Foo App 1.2 -- Installation completed successfully.", "MsiInstaller"))
            Assert.Equal("MsiInstaller", Timeline.ProductFromMessage("Something else", "MsiInstaller"))
            Dim f = EventKnowledge.Analyze({Ev("System", "Service Control Manager", 7031, DateTime.Now, "x", {"Some Service"})})
            Dim items = Timeline.Build(Nothing, f, Nothing)
            Assert.Equal("Service", items(0).KindText)
        End Sub

        <Fact>
        Public Sub FindsTheDumpsThatBelongToEvents()
            Dim t As New DateTime(2026, 12, 10, 20, 0, 0)
            Dim appDump As New DumpFile With {.Path = "a.dmp", .Kind = DumpKind.App, .Created = t, .Hint = "game.exe", .Analysis = New CrashAnalysis()}
            Dim otherApp As New DumpFile With {.Path = "b.dmp", .Kind = DumpKind.App, .Created = t, .Hint = "other.exe", .Analysis = New CrashAnalysis()}
            Dim bsod As New DumpFile With {.Path = "c.dmp", .Kind = DumpKind.KernelMini, .Created = t.AddMinutes(-20), .Analysis = New CrashAnalysis()}
            Dim oldBsod As New DumpFile With {.Path = "d.dmp", .Kind = DumpKind.KernelMini, .Created = t.AddDays(-3), .Analysis = New CrashAnalysis()}
            Dim tdr As New DumpFile With {.Path = "e.dmp", .Kind = DumpKind.LiveKernel, .Created = t.AddMinutes(1), .Analysis = New CrashAnalysis()}
            Dim all = {appDump, otherApp, bsod, oldBsod, tdr}

            Dim crash = EventKnowledge.Analyze({Ev("Application", "Application Error", 1000, t, , {"Game.exe"})})(0)
            Assert.Equal({"a.dmp"}, Timeline.DumpsFor(crash, all).Select(Function(d) d.Path).ToArray())
            Dim power = EventKnowledge.Analyze({Ev("System", "Microsoft-Windows-Kernel-Power", 41, t, , {"0"})})(0)
            Assert.Equal({"c.dmp"}, Timeline.DumpsFor(power, all).Select(Function(d) d.Path).ToArray())
            Dim display = EventKnowledge.Analyze({Ev("System", "Display", 4101, t)})(0)
            Assert.Equal({"e.dmp"}, Timeline.DumpsFor(display, all).Select(Function(d) d.Path).ToArray())
            Dim disk = EventKnowledge.Analyze({Ev("System", "disk", 7, t)})(0)
            Assert.Empty(Timeline.DumpsFor(disk, all))
        End Sub

        <Fact>
        Public Sub EventPromptDescribesTheFinding()
            Dim t As New DateTime(2026, 12, 10, 20, 0, 0)
            Dim f = EventKnowledge.Analyze({Ev("System", "disk", 153, t), Ev("System", "disk", 153, t.AddDays(1))})(0)
            Dim p = AiPrompt.EventPrompt(f, "CPU: test")
            Assert.Contains("Disk operations had to be retried", p)
            Assert.Contains("Logged 2 time(s)", p)
            Assert.Contains("occurrences.txt", p)
            Assert.Contains("- CPU: test", p)
            Assert.Contains("Category: Disk (points to hardware)", AiPrompt.FindingSummary(f))
        End Sub

        <Fact>
        Public Sub EventsBeforeCrashWindow()
            Dim t As New DateTime(2026, 12, 10, 20, 0, 0)
            Dim evs = {Ev("System", "a", 1, t.AddMinutes(-30)), Ev("System", "b", 1, t.AddMinutes(-5)), Ev("System", "c", 1, t.AddSeconds(30)), Ev("System", "d", 1, t.AddMinutes(5))}
            Dim before = Timeline.Before(evs, t, 10)
            Assert.Equal({"c", "b"}, before.Select(Function(e) e.Provider).ToArray())
        End Sub

        <Fact>
        Public Sub AnonymizerHidesUserAndPcName()
            Dim a As New Anonymizer("bob", "DESKTOP-42", "CORP")
            Dim s = a.Apply("C:\Users\bob\AppData\x.dmp on DESKTOP-42, user Bob in CORP; bobcat stays")
            Assert.Equal("C:\Users\<USER>\AppData\x.dmp on <PC>, user <USER> in <HIDDEN>; bobcat stays", s)
            ' a very short user name only disappears from profile paths
            Dim b As New Anonymizer("al", "PC1")
            Assert.Equal("C:\Users\<USER>\file in alpha al", b.Apply("C:\Users\al\file in alpha al"))
        End Sub

        <Fact>
        Public Sub DumpLocationRules()
            Assert.Equal(DumpKind.KernelFull, DumpLocations.KindFromPath("C:\Windows\MEMORY.DMP", "C:\Windows"))
            Assert.Equal(DumpKind.KernelMini, DumpLocations.KindFromPath("c:\windows\Minidump\1.dmp", "C:\Windows\"))
            Assert.Equal(DumpKind.LiveKernel, DumpLocations.KindFromPath("C:\Windows\LiveKernelReports\WATCHDOG\w.dmp", "C:\Windows"))
            Assert.Equal(DumpKind.App, DumpLocations.KindFromPath("C:\Users\a\AppData\Local\CrashDumps\x.exe.1.dmp", "C:\Windows"))
            Assert.Equal("WATCHDOG", DumpLocations.HintFromPath("C:\Windows\LiveKernelReports\WATCHDOG\w.dmp", DumpKind.LiveKernel))
            Assert.Equal("chrome.exe", DumpLocations.HintFromPath("C:\Users\a\AppData\Local\CrashDumps\chrome.exe.12345.dmp", DumpKind.App))
            Assert.Equal("game.exe", DumpLocations.HintFromPath("C:\ProgramData\Microsoft\Windows\WER\ReportArchive\AppCrash_game.exe_abc_123\memory.hdmp", DumpKind.App))
            Assert.True(DumpLocations.IsDumpFile("a.DMP"))
            Assert.True(DumpLocations.IsDumpFile("a.mdmp"))
            Assert.False(DumpLocations.IsDumpFile("a.txt"))
            Assert.NotEqual("", DumpLocations.LiveKernelReason("WATCHDOG"))
        End Sub

        <Fact>
        Public Sub UpdateHelpers()
            Assert.Equal(New Version(1, 2, 3), UpdateLogic.ParseVersion("v1.2.3"))
            Assert.Equal(New Version(1, 2, 0), UpdateLogic.ParseVersion("CrashScope 1.2"))
            Assert.Null(UpdateLogic.ParseVersion("none"))
            Assert.True(UpdateLogic.IsNewer(New Version(1, 10, 0), New Version(1, 9, 9)))
            Assert.False(UpdateLogic.IsNewer(New Version(1, 0, 0), New Version(1, 0, 0)))
            Assert.False(UpdateLogic.IsNewer(Nothing, New Version(1, 0, 0)))
            Dim sums = "AABBCC" & New String("0"c, 58) & "  CrashScope-win-x64.zip" & vbCrLf & New String("1"c, 64) & " *other.txt"
            Assert.Equal("aabbcc" & New String("0"c, 58), UpdateLogic.HashFromSums(sums, "crashscope-win-x64.zip"))
            Assert.Equal(New String("1"c, 64), UpdateLogic.HashFromSums(sums, "other.txt"))
            Assert.Equal("", UpdateLogic.HashFromSums(sums, "missing.zip"))
        End Sub

        <Fact>
        Public Sub HtmlReportEncodesText()
            Dim d As New DumpFile With {.Path = "C:\x<script>.dmp", .Kind = DumpKind.App, .Created = DateTime.Now,
                                        .Analysis = New CrashAnalysis With {.Title = "<b>bad</b>", .Summary = "a & b"}}
            Dim html = HtmlReport.Build("1.0.0", "CPU: x", {d}, New EventFinding() {}, Verdict.Software, {"reason <1>"})
            Assert.DoesNotContain("<script>", html)
            Assert.Contains("&lt;b&gt;bad&lt;/b&gt;", html)
            Assert.Contains("a &amp; b", html)
            Assert.Contains("reason &lt;1&gt;", html)
        End Sub

        <Fact>
        Public Sub PromptMentionsFilesAndCrash()
            Dim a As New CrashAnalysis With {.BugCheckCode = &H133UI, .ImageName = "nvlddmkm.sys", .RawOutput = "x"}
            Dim d As New DumpFile With {.Path = "C:\Windows\Minidump\121925-01.dmp", .Kind = DumpKind.KernelMini, .Created = New DateTime(2026, 12, 19, 7, 0, 0), .Analysis = a}
            Explainer.Explain(d, a)
            Dim p = AiPrompt.Prompt(d, True, "Windows: 11" & vbCrLf & "CPU: test")
            Assert.Contains("debugger-analysis.txt", p)
            Assert.Contains("121925-01.dmp", p)
            Assert.Contains("DPC_WATCHDOG_VIOLATION", p)
            Assert.Contains("- CPU: test", p)
            Dim noDump = AiPrompt.Prompt(d, False, "")
            Assert.DoesNotContain("the crash dump file itself", noDump)
        End Sub
    End Class
End Namespace
