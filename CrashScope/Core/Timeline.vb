Option Strict On

Imports System.Collections.Generic
Imports System.Linq

Namespace CrashScope

    ''' <summary>Puts crash dumps, important events and software installs/updates on one time line, newest first.</summary>
    Public Module Timeline

        Public Function Build(dumps As IEnumerable(Of DumpFile), findings As IEnumerable(Of EventFinding), reliability As IEnumerable(Of ReliabilityRecord)) As List(Of TimelineItem)
            Dim items As New List(Of TimelineItem)
            Dim dl = If(dumps, Enumerable.Empty(Of DumpFile)()).ToList()

            For Each d In dl
                Dim kind As TimelineKind = If(d.Kind = DumpKind.App, TimelineKind.AppCrash, If(d.Kind = DumpKind.LiveKernel, TimelineKind.DriverHang, TimelineKind.BlueScreen))
                Dim title As String = If(d.Analysis IsNot Nothing AndAlso d.Analysis.Title <> "", d.Analysis.Title, d.KindText)
                items.Add(New TimelineItem With {.Time = d.Created, .Kind = kind, .Title = title,
                                                 .Detail = If(d.Analysis IsNot Nothing, d.Analysis.Summary, ""), .Source = d.Path})
            Next

            Dim kernelTimes = dl.Where(Function(d) d.Kind <> DumpKind.App).Select(Function(d) d.Created).ToList()
            Dim appDumps = dl.Where(Function(d) d.Kind = DumpKind.App).ToList()
            For Each f In If(findings, Enumerable.Empty(Of EventFinding)())
                Dim kind = EventKnowledge.TimelineKindOf(f)
                For Each e In f.Events
                    ' a blue screen that also left a dump is already on the list
                    ' (Windows logs it after the restart, so allow some time between the crash and the event)
                    If f.Key = "BugCheck" AndAlso kernelTimes.Any(Function(t) (e.Time - t).TotalMinutes > -2 AndAlso (e.Time - t).TotalMinutes < 30) Then Continue For
                    ' the same for an app crash that left a dump
                    If f.Key.StartsWith("AppCrash|") AndAlso appDumps.Any(Function(d) Math.Abs((d.Created - e.Time).TotalMinutes) < 3 AndAlso
                                                                           f.Key.Equals("AppCrash|" & AppOf(d), StringComparison.OrdinalIgnoreCase)) Then Continue For
                    items.Add(New TimelineItem With {.Time = e.Time, .Kind = kind, .Title = f.Title, .Label = f.Category,
                                                     .Detail = FirstLine(e.Message), .Source = e.LogName & " / " & e.Provider & " / " & e.EventId})
                Next
            Next

            For Each r In If(reliability, Enumerable.Empty(Of ReliabilityRecord)())
                Dim k = ReliabilityKind(r)
                If k = TimelineKind.Other Then Continue For
                items.Add(New TimelineItem With {.Time = r.Time, .Kind = k,
                                                 .Title = If(r.ProductName <> "", r.ProductName, ProductFromMessage(r.Message, r.SourceName)),
                                                 .Detail = FirstLine(r.Message), .Source = "Reliability history / " & r.SourceName})
            Next

            Return items.OrderByDescending(Function(i) i.Time).ToList()
        End Function

        ''' <summary>Only installs, removals and updates are taken from the reliability history (crashes come from the event log).</summary>
        Public Function ReliabilityKind(r As ReliabilityRecord) As TimelineKind
            Dim src As String = If(r.SourceName, "")
            If src.Equals("MsiInstaller", StringComparison.OrdinalIgnoreCase) Then
                Select Case r.EventId
                    Case 1033, 1034, 11707, 11724, 1022, 11728 : Return TimelineKind.Install
                End Select
                Return TimelineKind.Other
            End If
            If src.IndexOf("WindowsUpdateClient", StringComparison.OrdinalIgnoreCase) >= 0 Then
                If r.EventId = 19 OrElse r.EventId = 20 Then Return TimelineKind.Update
                Return TimelineKind.Other
            End If
            If src.Equals("Application Installation", StringComparison.OrdinalIgnoreCase) OrElse
               src.Equals("Microsoft-Windows-Application-Experience", StringComparison.OrdinalIgnoreCase) OrElse
               src.IndexOf("Store", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
               src.IndexOf("UserPnp", StringComparison.OrdinalIgnoreCase) >= 0 Then
                Return TimelineKind.Install
            End If
            Return TimelineKind.Other
        End Function

        Private Function AppOf(d As DumpFile) As String
            Dim n As String = If(d.Analysis IsNot Nothing AndAlso d.Analysis.ProcessName <> "", d.Analysis.ProcessName, d.Hint)
            Return If(n, "").ToLowerInvariant()
        End Function

        ''' <summary>
        ''' The crash dumps that belong to a group of events, newest first: an app's own dumps for its crashes and hangs,
        ''' blue-screen dumps written around an unexpected restart or recorded blue screen, and driver-hang dumps around
        ''' graphics driver resets.
        ''' </summary>
        Public Function DumpsFor(f As EventFinding, dumps As IEnumerable(Of DumpFile)) As List(Of DumpFile)
            Dim dl = If(dumps, Enumerable.Empty(Of DumpFile)()).ToList()
            Dim times = f.Events.Select(Function(e) e.Time).ToList()
            Dim near = Function(d As DumpFile, before As Double, after As Double) times.Any(Function(t) (d.Created - t).TotalMinutes >= -before AndAlso (d.Created - t).TotalMinutes <= after)
            Dim found As IEnumerable(Of DumpFile) = Enumerable.Empty(Of DumpFile)()
            Dim bar As Integer = f.Key.IndexOf("|"c)
            If bar > 0 AndAlso (f.Key.StartsWith("AppCrash|") OrElse f.Key.StartsWith("AppHang|") OrElse f.Key.StartsWith("DotNet|")) Then
                Dim app As String = f.Key.Substring(bar + 1)
                If app <> "" Then found = dl.Where(Function(d) d.Kind = DumpKind.App AndAlso AppOf(d) = app)
            ElseIf f.Key = "BugCheck" OrElse f.Key = "Microsoft-Windows-Kernel-Power/41" OrElse f.Key = "EventLog/6008" OrElse f.Key = "WHEA/fatal" Then
                ' these are logged after the restart, so the crash is up to an hour before the event
                found = dl.Where(Function(d) (d.Kind = DumpKind.KernelMini OrElse d.Kind = DumpKind.KernelFull) AndAlso near(d, 60, 10))
            ElseIf f.Key = "Display/4101" OrElse f.Key = "nvlddmkm" Then
                found = dl.Where(Function(d) d.Kind = DumpKind.LiveKernel AndAlso near(d, 10, 10))
            End If
            Return found.OrderByDescending(Function(d) d.Created).ToList()
        End Function

        ''' <summary>"Product: Foo 1.2 -- Installation completed successfully." gives "Foo 1.2".</summary>
        Public Function ProductFromMessage(message As String, fallback As String) As String
            Dim m As String = If(message, "").Trim()
            If m.StartsWith("Product:", StringComparison.OrdinalIgnoreCase) Then
                Dim t As String = m.Substring(8).Trim()
                Dim i As Integer = t.IndexOf(" -- ", StringComparison.Ordinal)
                If i > 0 Then t = t.Substring(0, i)
                If t <> "" Then Return t
            End If
            Return fallback
        End Function

        Public Function FirstLine(text As String) As String
            If String.IsNullOrEmpty(text) Then Return ""
            Dim t As String = text.Trim()
            Dim i As Integer = t.IndexOfAny({ChrW(13), ChrW(10)})
            If i > 0 Then t = t.Substring(0, i)
            If t.Length > 220 Then t = t.Substring(0, 217) & "..."
            Return t
        End Function

        ''' <summary>Events from the minutes before a crash (newest first).</summary>
        Public Function Before(events As IEnumerable(Of LogEvent), crashTime As DateTime, minutes As Integer) As List(Of LogEvent)
            Dim from As DateTime = crashTime.AddMinutes(-minutes)
            Return events.Where(Function(e) e.Time >= from AndAlso e.Time <= crashTime.AddMinutes(1)).OrderByDescending(Function(e) e.Time).ToList()
        End Function
    End Module
End Namespace
