Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Text.RegularExpressions

Namespace CrashScope

    ''' <summary>
    ''' Which Windows events matter for crashes, and what they mean. Each event is sorted into a finding (events of
    ''' the same kind - for app crashes, of the same app - are grouped) with an explanation, steps and fix buttons.
    ''' </summary>
    Public Module EventKnowledge

        ''' <summary>Event IDs read from the System log (the provider is checked afterwards).</summary>
        Public ReadOnly SystemIds As Integer() = {41, 6008, 1001, 1, 17, 18, 19, 20, 46, 47, 7, 11, 51, 153, 154, 129, 55, 98, 161, 4101, 13, 14, 37, 2004, 7031, 7034, 7000, 7009, 7023, 7024, 20, 219}
        ''' <summary>Event IDs read from the Application log.</summary>
        Public ReadOnly ApplicationIds As Integer() = {1000, 1002, 1026, 33}

        Private ReadOnly DotNetApp As New Regex("Application:\s*(\S+)", RegexOptions.Compiled Or RegexOptions.IgnoreCase)
        Private ReadOnly BugcheckInText As New Regex("0x([0-9a-fA-F]{8})", RegexOptions.Compiled)

        Private Function P(e As LogEvent, i As Integer) As String
            If e.Properties Is Nothing OrElse i >= e.Properties.Count OrElse e.Properties(i) Is Nothing Then Return ""
            Return e.Properties(i).Trim()
        End Function

        Private Function Prov(e As LogEvent, ParamArray names As String()) As Boolean
            For Each n In names
                If e.Provider.Equals(n, StringComparison.OrdinalIgnoreCase) Then Return True
            Next
            Return False
        End Function

        Private Function NewFinding(key As String, title As String, category As String, sev As Severity, hardware As Boolean,
                                    explanation As String, steps As String(), ParamArray fixes As FixAction()) As EventFinding
            Dim f As New EventFinding With {.Key = key, .Title = title, .Category = category, .Severity = sev, .IsHardware = hardware,
                                            .Explanation = explanation, .Steps = New List(Of String)(steps)}
            For Each fx In fixes
                f.Fixes.Add(Explainer.Fix(fx))
            Next
            Return f
        End Function

        ''' <summary>Returns a finding template for this event (without events in it), or Nothing when CrashScope ignores it.</summary>
        Public Function Classify(e As LogEvent) As EventFinding
            Dim id As Integer = e.EventId
            Dim isApp As Boolean = e.LogName.Equals("Application", StringComparison.OrdinalIgnoreCase)
            ' only warnings, errors and critical events: the same IDs are used for "all is well" messages by some
            ' sources (Ntfs 98 is usually "Volume C: is healthy")
            If e.Level < 1 OrElse e.Level > 3 Then Return Nothing

            If isApp Then
                If id = 1000 AndAlso Prov(e, "Application Error") Then
                    Dim app As String = P(e, 0), modName As String = P(e, 3)
                    If modName.Equals("unknown", StringComparison.OrdinalIgnoreCase) Then modName = ""
                    Dim code As UInteger = BugCheckDb.ParseCode(P(e, 6))
                    Dim info = BugCheckDb.LookupException(code)
                    Dim excText As String = If(info IsNot Nothing, info.Name, If(code <> 0UI, BugCheckDb.Hex(code), "unknown error"))
                    Dim appPath As String = P(e, 10), modPath As String = P(e, 11)
                    Dim f = NewFinding("AppCrash|" & app.ToLowerInvariant(), If(app = "", "An app crashed", app & " crashed"), "App crash", Severity.Error, code = &HC0000006UI,
                                       If(info IsNot Nothing, info.Explanation, "The program stopped because of an error it could not handle.") &
                                       If(modName <> "", " The last crash happened in " & modName & " (" & excText & ").", "") &
                                       If(appPath <> "", vbCrLf & vbCrLf & "Program: " & appPath, "") &
                                       If(modPath <> "" AndAlso Not modPath.Equals(appPath, StringComparison.OrdinalIgnoreCase), vbCrLf & "Crashed in: " & modPath, ""),
                                       If(info IsNot Nothing, info.Steps.ToArray(), {"Update or reinstall the program."}), FixAction.AppsSettings)
                    Return f
                End If
                If id = 1002 AndAlso Prov(e, "Application Hang") Then
                    Dim app As String = P(e, 0)
                    Return NewFinding("AppHang|" & app.ToLowerInvariant(), If(app = "", "An app stopped responding", app & " stopped responding"), "App crash", Severity.Warning, False,
                                      "The program froze and was closed (by you or by Windows). Hangs are usually the program waiting on a slow disk, the network, or a bug.",
                                      {"Update the program.", "If many programs hang at the same time, check the disk (disk errors below) and free memory."}, FixAction.AppsSettings)
                End If
                If id = 1026 AndAlso Prov(e, ".NET Runtime") Then
                    Dim m = DotNetApp.Match(e.Message)
                    Dim app As String = If(m.Success, m.Groups(1).Value, "")
                    Return NewFinding("DotNet|" & app.ToLowerInvariant(), If(app = "", ".NET app error", ".NET error in " & app), "App crash", Severity.Error, False,
                                      "A .NET program crashed with an error it did not handle. The full error text (in the event details) usually says exactly what went wrong.",
                                      {"Read the error text in the details below.", "Repair or reinstall the program and the .NET runtime it needs."}, FixAction.AppsSettings)
                End If
                If id = 33 AndAlso Prov(e, "SideBySide") Then
                    Return NewFinding("SideBySide", "A program could not start (missing runtime)", "App crash", Severity.Error, False,
                                      "A program could not find the Visual C++ runtime version it needs.",
                                      {"Install the latest Microsoft Visual C++ Redistributable (both x64 and x86).", "Reinstall the program."}, FixAction.AppsSettings)
                End If
                Return Nothing
            End If

            ' ---------------- System log ----------------
            If id = 41 AndAlso Prov(e, "Microsoft-Windows-Kernel-Power") Then
                Dim bc As UInteger = 0UI
                UInteger.TryParse(P(e, 0), bc)
                Dim extra As String = If(bc <> 0UI, " Windows recorded a blue screen (" & BugCheckDb.Hex(bc) & ") at that time.",
                                         " No blue screen was recorded, so the PC lost power, was reset, or froze so hard it could not write a dump.")
                Return NewFinding("Microsoft-Windows-Kernel-Power/41", "Unexpected restart or power loss", "Power", Severity.Critical, bc = 0UI,
                                  "Windows started again without shutting down properly." & extra,
                                  {"If you held the power button or there was a power cut, this is expected.",
                                   "Otherwise check the power supply (especially under gaming load), temperatures, and loose power cables.",
                                   "Turn off Fast Startup and test.", "Remove CPU/GPU overclocks."}, FixAction.PowerOptions, FixAction.ReliabilityMonitor)
            End If
            If id = 6008 AndAlso Prov(e, "EventLog") Then
                Return NewFinding("EventLog/6008", "Previous shutdown was unexpected", "Power", Severity.Error, False,
                                  "Windows noticed it was not shut down properly the last time (a crash, freeze, power loss or reset).",
                                  {"Look at the blue screens and 'Unexpected restart' entries around the same time."}, FixAction.ReliabilityMonitor)
            End If
            If id = 1001 AndAlso (Prov(e, "Microsoft-Windows-WER-SystemErrorReporting", "BugCheck")) Then
                Dim m = BugcheckInText.Match(e.Message)
                Dim code As String = If(m.Success, BugCheckDb.Hex(BugCheckDb.NormalizeBugCheck(BugCheckDb.ParseCode(m.Groups(1).Value))), "")
                Dim info = If(m.Success, BugCheckDb.Lookup(BugCheckDb.NormalizeBugCheck(BugCheckDb.ParseCode(m.Groups(1).Value))), Nothing)
                Return NewFinding("BugCheck", "Blue screens recorded", "Blue screen", Severity.Critical, False,
                                  "Windows restarted after a blue screen." & If(code <> "", " The last one was " & If(info IsNot Nothing, info.Name & " ", "") & "(" & code & ").", "") &
                                  " The Crashes page explains each dump in detail.",
                                  {"Open the Crashes page and analyze the dumps from these times."}, FixAction.None)
            End If
            If Prov(e, "Microsoft-Windows-WHEA-Logger") Then
                Select Case id
                    Case 1, 18, 20, 46
                        Return NewFinding("WHEA/fatal", "Fatal hardware error", "Hardware", Severity.Critical, True,
                                          "The CPU, memory or a bus reported an error it could not correct. This is a hardware problem (or an unstable overclock), not a driver.",
                                          {"Remove all overclocks and XMP/EXPO, load BIOS defaults.", "Update the BIOS.", "Check CPU temperature and the power supply.", "Test the RAM with MemTest86."}, FixAction.MemoryTest)
                    Case 17
                        Return NewFinding("WHEA/pcie", "Corrected PCIe errors", "Hardware", Severity.Warning, True,
                                          "A PCI Express device (graphics card, NVMe SSD, Wi-Fi card) had signal errors that were corrected. Many of them can cause crashes.",
                                          {"Reseat the graphics card / NVMe drive.", "Set the PCIe slot to Gen 3/Gen 4 in the BIOS if it is set to Auto with a riser cable.", "Update the BIOS and chipset drivers."})
                    Case 19
                        Return NewFinding("WHEA/cpu", "Corrected CPU errors", "Hardware", Severity.Warning, True,
                                          "The CPU (cache or bus) corrected internal errors. Often an unstable overclock/undervolt or too little voltage.",
                                          {"Remove CPU overclock/undervolt and load BIOS defaults.", "Update the BIOS."})
                    Case 47
                        Return NewFinding("WHEA/memory", "Corrected memory errors", "Hardware", Severity.Warning, True,
                                          "Memory errors were found and corrected. Unstable or failing RAM.",
                                          {"Turn off XMP/EXPO and test.", "Test the RAM with MemTest86."}, FixAction.MemoryTest)
                End Select
                Return Nothing
            End If
            If Prov(e, "disk") Then
                Select Case id
                    Case 7
                        Return NewFinding("Disk/7", "Disk has bad blocks", "Disk", Severity.Error, True,
                                          "The disk reported a bad block. The disk may be failing.",
                                          {"Back up your files now.", "Check the disk's health (SMART) with the maker's tool or CrystalDiskInfo.", "Run a disk check."}, FixAction.CheckDisk)
                    Case 11
                        Return NewFinding("Disk/11", "Disk controller error", "Disk", Severity.Error, True,
                                          "The disk's controller reported an error. Cable, port, drive or controller driver.",
                                          {"Check or replace the SATA cable, try another port.", "Update the storage/chipset driver.", "Check the disk's health."}, FixAction.CheckDisk)
                    Case 51
                        Return NewFinding("Disk/51", "Error while paging to disk", "Disk", Severity.Warning, True,
                                          "Windows had an error while reading or writing memory pages to the disk. Can cause freezes and crashes.",
                                          {"Check the disk's health.", "If it is a USB drive, this can happen when it is unplugged."}, FixAction.CheckDisk)
                    Case 153, 154
                        Return NewFinding("Disk/153", "Disk operations had to be retried", "Disk", Severity.Warning, True,
                                          "The disk did not answer in time and Windows had to retry. Often SSD power saving, firmware, a cable, or a failing drive.",
                                          {"Update the SSD firmware.", "Check the cable or reseat the drive.", "Check the disk's health."}, FixAction.CheckDisk)
                End Select
                Return Nothing
            End If
            If id = 129 AndAlso (e.Provider.IndexOf("stor", StringComparison.OrdinalIgnoreCase) >= 0 OrElse e.Provider.IndexOf("iaStor", StringComparison.OrdinalIgnoreCase) >= 0) Then
                Return NewFinding("Disk/129", "Disk was reset (stopped responding)", "Disk", Severity.Warning, True,
                                  "The storage driver (" & e.Provider & ") had to reset a disk that stopped responding. Causes freezes; often SSD firmware or power-saving settings.",
                                  {"Update the SSD firmware and storage/chipset drivers.", "In Power Options, set 'PCI Express > Link State Power Management' to Off and test."}, FixAction.PowerOptions, FixAction.DeviceManager)
            End If
            If (id = 55 OrElse id = 98) AndAlso e.Provider.IndexOf("Ntfs", StringComparison.OrdinalIgnoreCase) >= 0 Then
                Return NewFinding("Disk/ntfs", "File system needs repair", "Disk", Severity.Error, True,
                                  "The NTFS file system on a drive is damaged. This can follow crashes or power loss, or come from a failing disk.",
                                  {"Run a disk check with repair (chkdsk /f, needs a restart for drive C:).", "Check the disk's health."}, FixAction.CheckDisk)
            End If
            If (id = 46 OrElse id = 161) AndAlso Prov(e, "volmgr") Then
                Return NewFinding("volmgr/dump", "Windows could not save a crash dump", "Windows", Severity.Warning, False,
                                  "Windows could not prepare or write the crash dump file, so a blue screen may have left nothing to analyze.",
                                  {"Make sure the page file is on drive C: and is system managed.", "Keep at least 10 GB free on drive C:.", "Check Startup and Recovery settings: 'Write debugging information' should be 'Automatic memory dump' or 'Small memory dump'."}, FixAction.StartupRecovery, FixAction.StorageSettings)
            End If
            If id = 4101 AndAlso Prov(e, "Display") Then
                Return NewFinding("Display/4101", "Graphics driver stopped responding and recovered", "Graphics", Severity.Warning, False,
                                  "The screen went black for a moment while Windows reset the graphics driver (a 'TDR'). Usually the graphics driver, an overclock, or an overheating graphics card.",
                                  {"Update or clean-install the graphics driver.", "Remove graphics card overclocks.", "Check graphics card temperature and power cables."}, FixAction.DeviceManager)
            End If
            If (id = 13 OrElse id = 14 OrElse id = 153) AndAlso Prov(e, "nvlddmkm") Then
                Dim f = NewFinding("nvlddmkm", "NVIDIA graphics driver errors", "Graphics", Severity.Warning, False,
                                   "The NVIDIA driver logged errors (graphics engine faults or resets). Usually the driver, a game, an overclock, or graphics card power/heat.",
                                   {"Clean-install the NVIDIA driver.", "Remove graphics card overclocks.", "Check graphics card temperature and power cables."})
                f.Fixes.Insert(0, Explainer.Fix(FixAction.DriverDownload, DriverDb.NvidiaUrl, "NVIDIA"))
                Return f
            End If
            If id = 37 AndAlso Prov(e, "Microsoft-Windows-Kernel-Processor-Power") Then
                Return NewFinding("CpuThrottle", "CPU speed limited by firmware", "Hardware", Severity.Warning, True,
                                  "The BIOS slowed the CPU down, usually because it got too hot or the power limits were reached.",
                                  {"Clean dust from the CPU cooler and fans; check the cooler is mounted well.", "Update the BIOS."}, FixAction.PowerOptions)
            End If
            If id = 2004 AndAlso Prov(e, "Microsoft-Windows-Resource-Exhaustion-Detector") Then
                Return NewFinding("LowMemory", "Windows ran low on memory", "Memory", Severity.Warning, False,
                                  "Windows ran out of memory and may have closed programs. The event names the programs that used the most.",
                                  {"Close programs you don't need, or find the one that keeps growing.", "Let Windows manage the page file size."}, FixAction.StorageSettings)
            End If
            If Prov(e, "Service Control Manager") Then
                Dim svc As String = P(e, 0)
                Select Case id
                    Case 7031, 7034
                        Return NewFinding("ServiceCrash|" & svc.ToLowerInvariant(), If(svc = "", "A service crashed", "Service crashed: " & svc), "Service", Severity.Warning, False,
                                          "A Windows service ended unexpectedly. Windows often restarts it by itself.",
                                          {"If it keeps happening, update or reinstall the program the service belongs to.", "For Windows services, repair system files (SFC, DISM)."}, FixAction.Sfc)
                    Case 7000, 7009, 7023, 7024
                        Return NewFinding("ServiceFail|" & svc.ToLowerInvariant(), If(svc = "", "A service failed to start", "Service failed: " & svc), "Service", Severity.Warning, False,
                                          "A service could not start or stopped with an error. Often harmless (leftovers of uninstalled programs), sometimes the cause of missing features.",
                                          {"If the service belongs to a program you removed, you can ignore this.", "Otherwise reinstall that program."}, FixAction.AppsSettings)
                End Select
                Return Nothing
            End If
            If id = 20 AndAlso Prov(e, "Microsoft-Windows-WindowsUpdateClient") Then
                Return NewFinding("WuFail", "Windows Update failed to install an update", "Updates", Severity.Warning, False,
                                  "An update could not be installed. Failing updates can leave drivers or system files half-updated.",
                                  {"Run Windows Update again.", "Repair Windows with DISM, then SFC, and retry."}, FixAction.WindowsUpdate, FixAction.Dism, FixAction.Sfc)
            End If
            If id = 219 AndAlso Prov(e, "Microsoft-Windows-Kernel-PnP") Then
                Return NewFinding("DriverLoad", "A driver failed to load", "Drivers", Severity.Warning, False,
                                  "Windows could not load a device driver at startup. The device may not work.",
                                  {"Look in Device Manager for devices with a yellow mark and update their drivers."}, FixAction.DeviceManager)
            End If
            Return Nothing
        End Function

        ''' <summary>Groups events into findings, most serious and most recent first.</summary>
        Public Function Analyze(events As IEnumerable(Of LogEvent)) As List(Of EventFinding)
            Dim map As New Dictionary(Of String, EventFinding)(StringComparer.OrdinalIgnoreCase)
            For Each e In events.OrderByDescending(Function(x) x.Time)
                Dim t = Classify(e)
                If t Is Nothing Then Continue For
                Dim f As EventFinding = Nothing
                If Not map.TryGetValue(t.Key, f) Then
                    f = t          ' the newest event of each kind decides the text
                    map(t.Key) = f
                End If
                f.Events.Add(e)
            Next
            Return map.Values.OrderByDescending(Function(f) f.Severity).ThenByDescending(Function(f) f.LastSeen).ToList()
        End Function

        Public Function TimelineKindOf(f As EventFinding) As TimelineKind
            Select Case f.Category
                Case "Blue screen" : Return TimelineKind.BlueScreen
                Case "App crash" : Return TimelineKind.AppCrash
                Case "Power" : Return TimelineKind.UnexpectedShutdown
                Case "Hardware" : Return TimelineKind.HardwareError
                Case "Disk" : Return TimelineKind.DiskError
                Case "Graphics" : Return TimelineKind.DriverHang
                Case "Updates" : Return TimelineKind.Update
                Case Else : Return TimelineKind.Other
            End Select
        End Function
    End Module
End Namespace
