Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Text

Namespace CrashScope

    ''' <summary>Builds the text files that go into the AI package: the prompt, the crash summary and the events.</summary>
    Public Module AiPrompt

        Public Const LocalMindUrl As String = "https://github.com/polemarxos/LocalMind"

        Public Function Prompt(d As DumpFile, includesDump As Boolean, systemInfo As String) As String
            Dim a As CrashAnalysis = d.Analysis
            Dim sb As New StringBuilder()
            sb.AppendLine("I need help finding out why my Windows PC crashed, and how to fix it.")
            sb.AppendLine()
            sb.AppendLine("The attached ZIP was made by CrashScope and contains:")
            sb.AppendLine("- crash-summary.txt: what CrashScope found (stop code or exception, the file it blames, its first explanation)")
            If a IsNot Nothing AndAlso a.RawOutput <> "" Then sb.AppendLine("- debugger-analysis.txt: the full output of the Windows debugger (cdb, !analyze -v)")
            sb.AppendLine("- events-before-crash.txt: Windows event log entries from the minutes before the crash")
            sb.AppendLine("- event-findings.txt: crash-related events from the last weeks (hardware errors, disk errors, app crashes, unexpected restarts)")
            sb.AppendLine("- system-info.txt: Windows version, CPU, RAM, graphics card, disks")
            If includesDump Then sb.AppendLine("- " & d.FileName & ": the crash dump file itself")
            sb.AppendLine()
            sb.AppendLine("If you can't open the ZIP, I can paste the text files.")
            sb.AppendLine()
            sb.AppendLine("Crash in short:")
            sb.AppendLine("- Type: " & d.KindText)
            sb.AppendLine("- When: " & d.Created.ToString("yyyy-MM-dd HH:mm"))
            If a IsNot Nothing Then
                If a.Summary <> "" Then sb.AppendLine("- " & a.Summary)
                If a.FailureBucket <> "" Then sb.AppendLine("- Failure bucket: " & a.FailureBucket)
            End If
            If Not String.IsNullOrWhiteSpace(systemInfo) Then
                sb.AppendLine()
                sb.AppendLine("My PC:")
                For Each line In systemInfo.Split({vbCrLf, vbLf}, StringSplitOptions.RemoveEmptyEntries).Take(8)
                    sb.AppendLine("- " & line.Trim())
                Next
            End If
            sb.AppendLine()
            sb.AppendLine("Please:")
            sb.AppendLine("1. Tell me the most likely cause in plain language, and how sure you are.")
            sb.AppendLine("2. Say whether it looks like a hardware or a software/driver problem, and why.")
            sb.AppendLine("3. Give me step-by-step fixes, easiest and safest first.")
            sb.AppendLine("4. Tell me what to check or collect next if the first fixes don't help.")
            sb.AppendLine("I am not an expert, so please avoid jargon or explain it.")
            Return sb.ToString()
        End Function

        ''' <summary>The prompt for a group of events from the Event logs page.</summary>
        Public Function EventPrompt(f As EventFinding, systemInfo As String) As String
            Dim sb As New StringBuilder()
            sb.AppendLine("I need help with a problem Windows keeps logging on my PC, and how to fix it.")
            sb.AppendLine()
            sb.AppendLine("The attached ZIP was made by CrashScope and contains:")
            sb.AppendLine("- finding.txt: what CrashScope found and its first explanation")
            sb.AppendLine("- occurrences.txt: every time this was logged, with the full event text")
            sb.AppendLine("- events-around-last.txt: other warnings and errors from the minutes before the last time it happened")
            sb.AppendLine("- event-findings.txt: other crash-related events from the last weeks")
            sb.AppendLine("- system-info.txt: Windows version, CPU, RAM, graphics card, disks")
            sb.AppendLine()
            sb.AppendLine("If you can't open the ZIP, I can paste the text files.")
            sb.AppendLine()
            sb.AppendLine("The problem in short:")
            sb.AppendLine("- " & f.Title & " (" & f.Category & ")")
            sb.AppendLine("- Logged " & f.Count & " time(s), first " & f.FirstSeen.ToString("yyyy-MM-dd HH:mm") & ", last " & f.LastSeen.ToString("yyyy-MM-dd HH:mm"))
            Dim last = f.Events.OrderByDescending(Function(e) e.Time).FirstOrDefault()
            If last IsNot Nothing Then sb.AppendLine("- Event: " & last.LogName & " / " & last.Provider & " / ID " & last.EventId)
            If Not String.IsNullOrWhiteSpace(systemInfo) Then
                sb.AppendLine()
                sb.AppendLine("My PC:")
                For Each line In systemInfo.Split({vbCrLf, vbLf}, StringSplitOptions.RemoveEmptyEntries).Take(8)
                    sb.AppendLine("- " & line.Trim())
                Next
            End If
            sb.AppendLine()
            sb.AppendLine("Please:")
            sb.AppendLine("1. Tell me what this means and the most likely cause, in plain language, and how sure you are.")
            sb.AppendLine("2. Say whether it looks like a hardware or a software/driver problem, and why.")
            sb.AppendLine("3. Tell me if it is serious or something I can ignore.")
            sb.AppendLine("4. Give me step-by-step fixes, easiest and safest first.")
            sb.AppendLine("I am not an expert, so please avoid jargon or explain it.")
            Return sb.ToString()
        End Function

        Public Function FindingSummary(f As EventFinding) As String
            Dim sb As New StringBuilder()
            sb.AppendLine("CrashScope finding")
            sb.AppendLine(New String("="c, 40))
            sb.AppendLine(f.Title)
            sb.AppendLine("Category: " & f.Category & If(f.IsHardware, " (points to hardware)", ""))
            sb.AppendLine("Logged " & f.Count & " time(s), first " & f.FirstSeen.ToString("yyyy-MM-dd HH:mm") & ", last " & f.LastSeen.ToString("yyyy-MM-dd HH:mm"))
            sb.AppendLine()
            sb.AppendLine("CrashScope's explanation: " & f.Explanation)
            sb.AppendLine()
            sb.AppendLine("Suggested steps:")
            For Each s In f.Steps
                sb.AppendLine("  - " & s)
            Next
            Return sb.ToString()
        End Function

        Public Function CrashSummary(d As DumpFile) As String
            Dim a As CrashAnalysis = d.Analysis
            Dim sb As New StringBuilder()
            sb.AppendLine("CrashScope crash summary")
            sb.AppendLine(New String("="c, 40))
            sb.AppendLine("Dump file: " & d.FileName)
            sb.AppendLine("Type: " & d.KindText)
            sb.AppendLine("Time: " & d.Created.ToString("yyyy-MM-dd HH:mm:ss"))
            sb.AppendLine("Size: " & d.Size & " bytes")
            If d.Hint <> "" Then sb.AppendLine("Hint: " & d.Hint)
            If a Is Nothing Then Return sb.ToString()
            sb.AppendLine()
            If a.HasBugCheck Then
                sb.AppendLine("Stop code: " & a.BugCheckName & " (" & BugCheckDb.Hex(a.BugCheckCode) & ")")
                If a.BugCheckArgs.Count > 0 Then sb.AppendLine("Arguments: " & String.Join(", ", a.BugCheckArgs))
            End If
            If a.ExceptionCode <> 0UI Then sb.AppendLine("Exception: " & a.ExceptionName & " (" & BugCheckDb.Hex(a.ExceptionCode) & ")")
            If a.ProcessName <> "" Then sb.AppendLine("Process: " & a.ProcessName)
            If a.ProcessPath <> "" Then sb.AppendLine("Process path: " & a.ProcessPath)
            If a.ModulePath <> "" Then sb.AppendLine("Faulting module path: " & a.ModulePath)
            If a.ModuleName <> "" Then sb.AppendLine("Module: " & a.ModuleName)
            If a.ImageName <> "" Then sb.AppendLine("Image: " & a.ImageName)
            If a.DriverDescription <> "" Then sb.AppendLine("Image is: " & a.DriverDescription & " (" & a.DriverVendor & ")")
            If a.SymbolName <> "" Then sb.AppendLine("Symbol: " & a.SymbolName)
            If a.FailureBucket <> "" Then sb.AppendLine("Failure bucket: " & a.FailureBucket)
            If a.OsBuild <> "" Then sb.AppendLine("OS build: " & a.OsBuild)
            sb.AppendLine()
            sb.AppendLine("CrashScope's explanation: " & a.Explanation)
            sb.AppendLine("CrashScope's verdict: " & Explainer.VerdictText(a.Verdict))
            For Each r In a.VerdictReasons
                sb.AppendLine("  - " & r)
            Next
            sb.AppendLine()
            sb.AppendLine("Suggested steps:")
            For Each s In a.Steps
                sb.AppendLine("  - " & s)
            Next
            Return sb.ToString()
        End Function

        Public Function EventsText(events As IEnumerable(Of LogEvent), title As String) As String
            Dim sb As New StringBuilder()
            sb.AppendLine(title)
            sb.AppendLine(New String("="c, 40))
            Dim any As Boolean = False
            For Each e In events
                any = True
                sb.AppendLine(e.Time.ToString("yyyy-MM-dd HH:mm:ss") & "  [" & e.LevelText & "]  " & e.LogName & " / " & e.Provider & " / " & e.EventId)
                Dim msg As String = If(e.Message, "").Trim()
                If msg.Length > 1500 Then msg = msg.Substring(0, 1500) & "..."
                For Each line In msg.Split({vbCrLf, vbLf}, StringSplitOptions.RemoveEmptyEntries)
                    sb.AppendLine("    " & line.TrimEnd())
                Next
                sb.AppendLine()
            Next
            If Not any Then sb.AppendLine("(none)")
            Return sb.ToString()
        End Function

        Public Function FindingsText(findings As IEnumerable(Of EventFinding)) As String
            Dim sb As New StringBuilder()
            sb.AppendLine("Crash-related events (grouped)")
            sb.AppendLine(New String("="c, 40))
            Dim any As Boolean = False
            For Each f In findings
                any = True
                sb.AppendLine(f.Title & "  x" & f.Count & "  (" & f.Category & ", last " & f.LastSeen.ToString("yyyy-MM-dd HH:mm") & ")")
                sb.AppendLine("    " & f.Explanation)
            Next
            If Not any Then sb.AppendLine("(none)")
            Return sb.ToString()
        End Function
    End Module
End Namespace
