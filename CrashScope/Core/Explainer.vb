Option Strict On

Imports System.Collections.Generic
Imports System.Linq

Namespace CrashScope

    ''' <summary>Turns what the debugger found into a plain-language explanation, steps, fix buttons and a hardware/software verdict.</summary>
    Public Module Explainer

        Public Function FixLabel(a As FixAction) As String
            Select Case a
                Case FixAction.Sfc : Return "Repair system files (SFC)"
                Case FixAction.Dism : Return "Repair Windows image (DISM)"
                Case FixAction.CheckDisk : Return "Check disk"
                Case FixAction.MemoryTest : Return "Test memory (RAM)"
                Case FixAction.WindowsUpdate : Return "Windows Update"
                Case FixAction.OptionalUpdates : Return "Optional driver updates"
                Case FixAction.DeviceManager : Return "Device Manager"
                Case FixAction.PowerOptions : Return "Power options"
                Case FixAction.ReliabilityMonitor : Return "Reliability Monitor"
                Case FixAction.EventViewer : Return "Event Viewer"
                Case FixAction.StartupRecovery : Return "Startup and recovery settings"
                Case FixAction.StorageSettings : Return "Storage settings"
                Case FixAction.AppsSettings : Return "Installed apps"
                Case FixAction.DriverDownload : Return "Download driver"
                Case FixAction.OpenUrl : Return "Open web page"
                Case Else : Return ""
            End Select
        End Function

        Public Function Fix(a As FixAction, Optional url As String = "", Optional vendor As String = "") As FixButton
            Dim label As String = FixLabel(a)
            If a = FixAction.DriverDownload AndAlso vendor <> "" Then label = vendor & " drivers"
            Return New FixButton(a, label, url)
        End Function

        Public Function VerdictText(v As Verdict) As String
            Select Case v
                Case Verdict.Hardware : Return "Hardware likely"
                Case Verdict.Software : Return "Software / driver likely"
                Case Verdict.Mixed : Return "Could be either"
                Case Else : Return "Not enough information"
            End Select
        End Function

        ''' <summary>Fills Title, Summary, Explanation, Steps, Fixes and the verdict of one crash.</summary>
        Public Sub Explain(d As DumpFile, a As CrashAnalysis)
            a.Steps.Clear()
            a.Fixes.Clear()
            a.VerdictReasons.Clear()

            Dim culprit As String = a.Culprit
            Dim drv As DriverInfo = DriverDb.Lookup(culprit)
            If drv Is Nothing AndAlso a.ModuleName <> "" Then drv = DriverDb.Lookup(a.ModuleName)
            If drv IsNot Nothing Then
                a.DriverVendor = drv.Vendor
                a.DriverDescription = drv.Description
            End If

            Dim score As Integer = 0   ' > 0 hardware, < 0 software

            If d IsNot Nothing AndAlso d.Kind = DumpKind.App OrElse (a.BugCheckCode = 0UI AndAlso a.ExceptionCode <> 0UI) Then
                ExplainApp(a, drv, score)
            Else
                ExplainKernel(d, a, drv, score)
            End If

            ' who made the culprit file
            If drv IsNot Nothing Then
                If drv.Advice <> "" Then a.Steps.Insert(0, drv.Advice)
                If drv.Url <> "" Then a.Fixes.Insert(0, Fix(FixAction.DriverDownload, drv.Url, drv.Vendor))
                If drv.Category = "Hardware" OrElse drv.Category = "Hardware?" Then
                    score += 2
                    a.VerdictReasons.Add("The debugger could not blame a single driver (" & culprit & "), which points to hardware such as RAM.")
                ElseIf Not drv.IsWindows Then
                    score -= 1
                    a.VerdictReasons.Add(culprit & " is a third-party " & drv.Category.ToLowerInvariant() & " driver (" & drv.Vendor & ").")
                End If
            ElseIf culprit <> "" AndAlso a.BugCheckCode <> 0UI Then
                a.VerdictReasons.Add(culprit & " is not in CrashScope's list. Search the file name to find out which program or device it belongs to.")
            End If

            Dim nothingKnown As Boolean = a.BugCheckCode = 0UI AndAlso a.ExceptionCode = 0UI AndAlso culprit = ""
            a.Verdict = If(nothingKnown, Verdict.Unknown, If(score >= 2, Verdict.Hardware, If(score <= -1, Verdict.Software, Verdict.Mixed)))
            If a.Steps.Count = 0 Then a.Steps.Add("Check the events from the minutes before the crash, and whether other crashes look the same.")
            If a.SymbolsWrong Then
                a.Steps.Add("Note: the debugger could not get matching Windows symbols (common on Windows Insider builds, or right after an update). " &
                            "CrashScope used what is stored in the dump itself; press 'Analyze again' in a few days for a more detailed result.")
            End If
            ' no duplicate buttons
            a.Fixes = a.Fixes.Where(Function(x) x.Action <> FixAction.None).GroupBy(Function(x) x.Action.ToString() & x.Url).Select(Function(g) g.First()).ToList()
            a.Steps = a.Steps.Distinct().ToList()
        End Sub

        Private Sub ExplainKernel(d As DumpFile, a As CrashAnalysis, drv As DriverInfo, ByRef score As Integer)
            Dim info As CodeInfo = BugCheckDb.Lookup(a.BugCheckCode)
            Dim name As String = If(a.BugCheckName <> "", a.BugCheckName, If(info IsNot Nothing, info.Name, ""))
            If name = "" AndAlso a.BugCheckCode <> 0UI Then name = "Stop code " & BugCheckDb.Hex(a.BugCheckCode)
            a.BugCheckName = name

            Dim what As String = If(d IsNot Nothing AndAlso d.Kind = DumpKind.LiveKernel, "Driver hang (Windows recovered)", "Blue screen")
            If a.BugCheckCode = 0UI Then
                a.Title = what
                a.Summary = "The stop code could not be read yet. Analyze the dump to see what happened."
                Return
            End If

            a.Title = name & " (" & BugCheckDb.Hex(a.BugCheckCode) & ")"
            Dim by As String = ""
            If a.Culprit <> "" Then
                by = ", caused by " & a.Culprit
                If drv IsNot Nothing Then by &= " - " & drv.Description
            End If
            a.Summary = what & ": " & name & by & "."

            If info IsNot Nothing Then
                a.Explanation = info.Explanation
                a.Steps.AddRange(info.Steps)
                For Each fx In info.Fixes
                    If fx = FixAction.DriverDownload AndAlso (drv Is Nothing OrElse drv.Url = "") Then
                        a.Fixes.Add(Fix(FixAction.DeviceManager))
                    ElseIf fx <> FixAction.DriverDownload Then
                        a.Fixes.Add(Fix(fx))
                    End If
                Next
                score += info.HardwareLean * 2
                If info.HardwareLean > 0 Then a.VerdictReasons.Add(name & " is usually caused by hardware.")
                If info.HardwareLean < 0 Then a.VerdictReasons.Add(name & " is usually caused by a driver or other software.")
                If info.HardwareLean = 0 Then a.VerdictReasons.Add(name & " can be caused by either a driver or hardware.")
            Else
                a.Explanation = "Windows stopped because of a problem it could not recover from. This stop code is less common; the driver named by the debugger is the best lead."
                a.Steps.Add("Search for the stop code " & BugCheckDb.Hex(a.BugCheckCode) & " together with the driver name.")
                a.Fixes.Add(Fix(FixAction.WindowsUpdate))
            End If
            If d IsNot Nothing AndAlso d.Kind = DumpKind.LiveKernel Then
                a.Explanation &= " Windows recovered on its own this time, so the PC kept running; if it happens often, it can turn into a real blue screen."
            End If
        End Sub

        Private Sub ExplainApp(a As CrashAnalysis, drv As DriverInfo, ByRef score As Integer)
            Dim info As CodeInfo = BugCheckDb.LookupException(a.ExceptionCode)
            Dim app As String = If(a.ProcessName <> "", a.ProcessName, "An app")
            Dim excName As String = If(info IsNot Nothing, info.Name, If(a.ExceptionCode <> 0UI, "error " & BugCheckDb.Hex(a.ExceptionCode), "unknown error"))
            a.ExceptionName = If(info IsNot Nothing, info.Name, "Unknown error")
            a.Title = app & " crashed (" & excName & ")"
            Dim inMod As String = If(a.Culprit <> "" AndAlso Not a.Culprit.Equals(a.ProcessName, StringComparison.OrdinalIgnoreCase), " in " & a.Culprit, "")
            ' the code in brackets only when the name isn't already the code
            a.Summary = app & " crashed with " & excName & If(info IsNot Nothing AndAlso a.ExceptionCode <> 0UI, " (" & BugCheckDb.Hex(a.ExceptionCode) & ")", "") & inMod & "."

            If info IsNot Nothing Then
                a.Explanation = info.Explanation
                a.Steps.AddRange(info.Steps)
                For Each fx In info.Fixes
                    a.Fixes.Add(Fix(fx))
                Next
                score += info.HardwareLean * 2
            Else
                a.Explanation = "The program stopped because of an error it could not handle."
                a.Steps.Add("Update or reinstall the program.")
                a.Fixes.Add(Fix(FixAction.AppsSettings))
            End If

            ' a crash inside a Windows dll usually still means the program (or something injected into it) passed bad data
            Dim m As String = a.Culprit.ToLowerInvariant()
            If m.StartsWith("ntdll") OrElse m.StartsWith("kernelbase") OrElse m.StartsWith("ucrtbase") OrElse m.StartsWith("kernel32") Then
                a.Steps.Add(a.Culprit & " is a Windows file. The crash happened there, but the program (or a plug-in or overlay inside it) usually caused it.")
            ElseIf m <> "" AndAlso a.ProcessName <> "" AndAlso Not m.Equals(a.ProcessName, StringComparison.OrdinalIgnoreCase) AndAlso drv Is Nothing Then
                a.Steps.Add("The crash happened in " & a.Culprit & ", which is not the program itself. Find out which program or plug-in installed it (right-click it > Properties > Details) and update or remove it.")
            End If
            a.VerdictReasons.Add(If(score > 0, excName & " points to a disk or hardware problem.", "App crashes are almost always caused by the app itself or something injected into it."))
            If score = 0 Then score = -1
        End Sub

        ''' <summary>
        ''' Looks at all crashes and hardware-related events together: many different stop codes pointing at Windows itself
        ''' suggests RAM; hardware (WHEA) or disk errors point at hardware; the same third-party driver every time points at it.
        ''' </summary>
        Public Function Overall(dumps As IEnumerable(Of DumpFile), findings As IEnumerable(Of EventFinding), ByRef reasons As List(Of String)) As Verdict
            reasons = New List(Of String)
            Dim hw As Integer = 0, sw As Integer = 0
            Dim kernel = dumps.Where(Function(d) d.Kind <> DumpKind.App AndAlso d.Analysis IsNot Nothing AndAlso d.Analysis.BugCheckCode <> 0UI).ToList()

            Dim f = If(findings, Enumerable.Empty(Of EventFinding)()).ToList()
            Dim whea = f.Where(Function(x) x.Key.StartsWith("WHEA", StringComparison.OrdinalIgnoreCase)).Sum(Function(x) x.Count)
            If whea > 0 Then
                hw += 3
                reasons.Add(whea & " hardware error report(s) (WHEA) in the event log.")
            End If
            Dim disk = f.Where(Function(x) x.Category = "Disk" AndAlso x.Severity >= Severity.Error).Sum(Function(x) x.Count)
            If disk > 0 Then
                hw += 2
                reasons.Add(disk & " disk error(s) in the event log.")
            End If

            If kernel.Count > 0 Then
                Dim codes = kernel.Select(Function(d) d.Analysis.BugCheckCode).Distinct().Count()
                Dim winBlamed = kernel.Where(Function(d)
                                                 Dim di = DriverDb.Lookup(d.Analysis.Culprit)
                                                 Return d.Analysis.Culprit = "" OrElse (di IsNot Nothing AndAlso (di.IsWindows OrElse di.Category.StartsWith("Hardware")))
                                             End Function).Count()
                If kernel.Count >= 3 AndAlso codes >= 3 AndAlso winBlamed >= kernel.Count \ 2 + 1 Then
                    hw += 2
                    reasons.Add(kernel.Count & " blue screens with " & codes & " different stop codes, mostly blaming Windows itself: typical of faulty RAM or an unstable overclock.")
                End If
                Dim lean = kernel.Select(Function(d) BugCheckDb.Lookup(d.Analysis.BugCheckCode)).Where(Function(i) i IsNot Nothing).Sum(Function(i) i.HardwareLean)
                If lean > 0 Then hw += 1
                If lean < 0 Then sw += 1

                Dim third = kernel.Select(Function(d) d.Analysis.Culprit).
                    Where(Function(c)
                              Dim di = DriverDb.Lookup(c)
                              Return c <> "" AndAlso (di Is Nothing OrElse Not (di.IsWindows OrElse di.Category.StartsWith("Hardware")))
                          End Function).
                    GroupBy(Function(c) c.ToLowerInvariant()).OrderByDescending(Function(g) g.Count()).FirstOrDefault()
                If third IsNot Nothing AndAlso third.Count() >= Math.Max(1, kernel.Count \ 2) Then
                    sw += 3
                    Dim di = DriverDb.Lookup(third.First())
                    reasons.Add(third.First() & If(di IsNot Nothing, " (" & di.Description & ")", "") & " is blamed in " & third.Count() & " of " & kernel.Count & " blue screens.")
                End If
            End If

            Dim power = f.Where(Function(x) x.Key = "Microsoft-Windows-Kernel-Power/41").Sum(Function(x) x.Count)
            If power > 0 AndAlso kernel.Count = 0 Then
                reasons.Add(power & " sudden power loss/restart(s) without a crash dump: can be the power supply, overheating, or a hard freeze.")
            End If

            If hw = 0 AndAlso sw = 0 Then
                If reasons.Count = 0 Then reasons.Add("No blue screens or hardware errors found.")
                Return Verdict.Unknown
            End If
            If hw >= 2 AndAlso sw >= 2 Then Return Verdict.Mixed
            If hw > sw Then Return Verdict.Hardware
            If sw > hw Then Return Verdict.Software
            Return Verdict.Mixed
        End Function
    End Module
End Namespace
