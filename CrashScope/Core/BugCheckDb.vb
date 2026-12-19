Option Strict On

Imports System.Collections.Generic

Namespace CrashScope

    ''' <summary>How likely a crash type is caused by hardware: -1 usually software/drivers, 0 either, 1 usually hardware.</summary>
    Public Class CodeInfo
        Public Property Code As UInteger
        Public Property Name As String = ""
        Public Property Explanation As String = ""
        Public Property HardwareLean As Integer
        Public Property Steps As New List(Of String)
        Public Property Fixes As New List(Of FixAction)
    End Class

    ''' <summary>Plain-language explanations of Windows stop codes (blue screens) and app exception codes.</summary>
    Public Module BugCheckDb

        Private ReadOnly _bug As New Dictionary(Of UInteger, CodeInfo)
        Private ReadOnly _exc As New Dictionary(Of UInteger, CodeInfo)

        Private Sub B(code As UInteger, name As String, hw As Integer, explanation As String, steps As String(), ParamArray fixes As FixAction())
            _bug(code) = New CodeInfo With {.Code = code, .Name = name, .HardwareLean = hw, .Explanation = explanation,
                                            .Steps = New List(Of String)(steps), .Fixes = New List(Of FixAction)(fixes)}
        End Sub

        Private Sub E(code As UInteger, name As String, hw As Integer, explanation As String, steps As String(), ParamArray fixes As FixAction())
            _exc(code) = New CodeInfo With {.Code = code, .Name = name, .HardwareLean = hw, .Explanation = explanation,
                                            .Steps = New List(Of String)(steps), .Fixes = New List(Of FixAction)(fixes)}
        End Sub

        Private Const UpdateDriver As String = "Update the driver named above from the maker's website (not only Windows Update). If the crashes started after a driver update, roll it back in Device Manager instead."
        Private Const RemoveOverclock As String = "If the CPU, RAM (XMP/EXPO) or graphics card is overclocked or undervolted, go back to default settings in the BIOS or the tuning tool."
        Private Const TestRam As String = "Test the RAM: run Windows Memory Diagnostic, or better MemTest86 from a USB stick for a few passes."
        Private Const TestDisk As String = "Check the disk: run a disk check and look at the drive's health (SMART) with the maker's tool or CrystalDiskInfo."
        Private Const UpdateBios As String = "Update the BIOS/UEFI and chipset drivers from the motherboard or laptop maker's website."
        Private Const RepairWindows As String = "Repair Windows system files: run SFC, then DISM."
        Private Const RemoveSecurity As String = "Third-party antivirus, VPN, RGB/fan control and anti-cheat tools install low-level drivers. Uninstall the ones you don't need and test again."
        Private Const CheckTemps As String = "Check temperatures under load (CPU and GPU). Clean dust from fans and heatsinks."

        Sub New()
            ' ---------------- blue screens ----------------
            B(&HAUI, "IRQL_NOT_LESS_OR_EQUAL", -1,
              "A driver tried to read or write memory it was not allowed to touch at that moment. This is almost always a faulty or outdated driver; sometimes faulty RAM.",
              {UpdateDriver, RemoveSecurity, TestRam}, FixAction.DeviceManager, FixAction.WindowsUpdate, FixAction.MemoryTest)
            B(&HD1UI, "DRIVER_IRQL_NOT_LESS_OR_EQUAL", -1,
              "A driver accessed memory it should not have. Network (Wi-Fi/Ethernet), storage and USB drivers are the usual suspects.",
              {UpdateDriver, "Network drivers are a common cause: get the newest Wi-Fi/LAN driver from the PC or chip maker (Intel, Realtek, Killer...).", RemoveSecurity}, FixAction.DeviceManager, FixAction.WindowsUpdate)
            B(&H1AUI, "MEMORY_MANAGEMENT", 1,
              "Windows found its memory bookkeeping damaged. Faulty or unstable RAM is the most common reason; a bad driver can also cause it.",
              {TestRam, RemoveOverclock, "Try one RAM stick at a time to find a bad one.", UpdateDriver}, FixAction.MemoryTest, FixAction.Sfc)
            B(&H1EUI, "KMODE_EXCEPTION_NOT_HANDLED", -1,
              "A driver hit an error it could not handle. Usually a buggy or incompatible driver.",
              {UpdateDriver, RemoveSecurity, RepairWindows}, FixAction.DeviceManager, FixAction.Sfc)
            B(&H3BUI, "SYSTEM_SERVICE_EXCEPTION", -1,
              "An error happened while Windows was switching from a program into the kernel. Graphics drivers, antivirus and anti-cheat drivers are frequent causes.",
              {UpdateDriver, RemoveSecurity, RepairWindows}, FixAction.DeviceManager, FixAction.Sfc, FixAction.Dism)
            B(&H50UI, "PAGE_FAULT_IN_NONPAGED_AREA", 0,
              "Windows tried to use memory that wasn't there. Causes: a faulty driver, faulty RAM, a failing disk, or antivirus software.",
              {UpdateDriver, TestRam, TestDisk, RemoveSecurity}, FixAction.MemoryTest, FixAction.CheckDisk, FixAction.DeviceManager)
            B(&H7EUI, "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", -1,
              "A Windows system thread crashed, almost always inside a driver.",
              {UpdateDriver, "If the driver is a graphics driver, do a clean reinstall (DDU in Safe Mode, then the newest driver).", RepairWindows}, FixAction.DeviceManager, FixAction.Sfc)
            B(&H7FUI, "UNEXPECTED_KERNEL_MODE_TRAP", 1,
              "The CPU hit a problem the kernel could not handle (often a 'double fault'). Usually hardware: overclocking, overheating or faulty RAM.",
              {RemoveOverclock, CheckTemps, TestRam, UpdateBios}, FixAction.MemoryTest)
            B(&H9FUI, "DRIVER_POWER_STATE_FAILURE", -1,
              "A driver did not respond while the PC was going to sleep, waking up or shutting down.",
              {UpdateDriver, "Turn off Fast Startup (Control Panel > Power Options > Choose what the power buttons do) and test again.", "Update chipset, Wi-Fi, Bluetooth and USB drivers.", UpdateBios}, FixAction.PowerOptions, FixAction.DeviceManager)
            B(&HA0UI, "INTERNAL_POWER_ERROR", -1,
              "Windows' power management (sleep/hibernate) hit a fatal error.",
              {"Turn off Fast Startup and hybrid sleep, then test again.", UpdateBios, UpdateDriver}, FixAction.PowerOptions)
            B(&HC2UI, "BAD_POOL_CALLER", -1,
              "A driver used kernel memory the wrong way.",
              {UpdateDriver, RemoveSecurity, TestRam}, FixAction.DeviceManager, FixAction.MemoryTest)
            B(&H19UI, "BAD_POOL_HEADER", 0,
              "Kernel memory was damaged, usually by a driver, sometimes by faulty RAM.",
              {UpdateDriver, RemoveSecurity, TestRam}, FixAction.MemoryTest, FixAction.DeviceManager)
            B(&HC5UI, "DRIVER_CORRUPTED_EXPOOL", -1,
              "A driver damaged kernel memory.",
              {UpdateDriver, RemoveSecurity}, FixAction.DeviceManager)
            B(&HEFUI, "CRITICAL_PROCESS_DIED", 0,
              "A process Windows can't live without stopped unexpectedly. Damaged system files, a failing disk, or a bad driver/update.",
              {RepairWindows, TestDisk, "Uninstall the most recent Windows or driver update if the crashes started right after it."}, FixAction.Sfc, FixAction.Dism, FixAction.CheckDisk)
            B(&HF4UI, "CRITICAL_OBJECT_TERMINATION", 1,
              "A critical Windows process ended. Often the system disk stopped responding (SSD firmware, cable, power saving).",
              {TestDisk, "Update the SSD firmware with the maker's tool.", "Check SATA cables or reseat the NVMe drive.", RepairWindows}, FixAction.CheckDisk, FixAction.Sfc)
            B(&HFCUI, "ATTEMPTED_EXECUTE_OF_NOEXECUTE_MEMORY", -1,
              "A driver tried to run code from memory that is marked as data.",
              {UpdateDriver, RemoveSecurity, TestRam}, FixAction.DeviceManager)
            B(&HBEUI, "ATTEMPTED_WRITE_TO_READONLY_MEMORY", -1,
              "A driver tried to write to read-only memory.",
              {UpdateDriver, RemoveSecurity}, FixAction.DeviceManager)
            B(&H101UI, "CLOCK_WATCHDOG_TIMEOUT", 1,
              "One CPU core stopped responding. Typical causes: CPU overclock/undervolt, unstable BIOS settings, overheating or a faulty CPU.",
              {RemoveOverclock, UpdateBios, CheckTemps, "Load BIOS defaults (optimized defaults) and test."}, FixAction.None)
            B(&H116UI, "VIDEO_TDR_FAILURE", 0,
              "The graphics card stopped responding and Windows could not reset it. Usually the graphics driver; sometimes an overheating or failing graphics card or a weak power supply.",
              {"Clean-install the graphics driver: remove it with DDU in Safe Mode, then install the newest (or a slightly older, stable) version.", RemoveOverclock, CheckTemps, "Check the graphics card's power cables and that the power supply is strong enough."}, FixAction.DriverDownload, FixAction.DeviceManager)
            B(&H117UI, "VIDEO_TDR_TIMEOUT_DETECTED", 0,
              "The graphics card stopped responding for a moment and Windows reset the driver (the screen went black and came back).",
              {"Update or clean-install the graphics driver.", RemoveOverclock, CheckTemps}, FixAction.DriverDownload, FixAction.DeviceManager)
            B(&H141UI, "VIDEO_ENGINE_TIMEOUT_DETECTED", 0,
              "A part of the graphics card hung and Windows reset it.",
              {"Update or clean-install the graphics driver.", RemoveOverclock, CheckTemps}, FixAction.DriverDownload)
            B(&H119UI, "VIDEO_SCHEDULER_INTERNAL_ERROR", 0,
              "The graphics scheduler found a fatal problem. Mostly graphics drivers; sometimes the graphics card itself.",
              {"Clean-install the graphics driver.", RemoveOverclock, RepairWindows}, FixAction.DriverDownload, FixAction.Sfc)
            B(&H10EUI, "VIDEO_MEMORY_MANAGEMENT_INTERNAL", 0,
              "The graphics memory manager failed. Graphics driver, or failing graphics memory.",
              {"Clean-install the graphics driver.", RemoveOverclock, CheckTemps}, FixAction.DriverDownload)
            B(&H113UI, "VIDEO_DXGKRNL_FATAL_ERROR", -1,
              "The DirectX graphics kernel hit a fatal error. Usually the graphics driver.",
              {"Clean-install the graphics driver.", RepairWindows}, FixAction.DriverDownload, FixAction.Sfc)
            B(&H193UI, "VIDEO_DXGKRNL_LIVEDUMP", 0,
              "Windows saved a snapshot because the graphics system had a problem. It recovered on its own.",
              {"Update the graphics driver if this keeps happening."}, FixAction.DriverDownload)
            B(&H124UI, "WHEA_UNCORRECTABLE_ERROR", 1,
              "The hardware itself reported an error it could not correct. This is a hardware problem: CPU, RAM, motherboard, power, or an unstable overclock.",
              {RemoveOverclock, CheckTemps, UpdateBios, TestRam, "Check the power supply and that all power cables are seated firmly.", "If it keeps happening at default settings, the CPU, RAM or motherboard may be failing."}, FixAction.MemoryTest)
            B(&H9CUI, "MACHINE_CHECK_EXCEPTION", 1,
              "The CPU reported a hardware error.",
              {RemoveOverclock, CheckTemps, UpdateBios, TestRam}, FixAction.MemoryTest)
            B(&H133UI, "DPC_WATCHDOG_VIOLATION", -1,
              "A driver took too long to finish its work. Very often storage (SSD/SATA controller) drivers or SSD firmware; also network or audio drivers.",
              {UpdateDriver, "Update the SSD firmware and the storage controller driver (Intel RST, AMD SATA/NVMe, or use the standard Microsoft driver).", UpdateBios}, FixAction.DeviceManager, FixAction.CheckDisk)
            B(&H139UI, "KERNEL_SECURITY_CHECK_FAILURE", 0,
              "Windows found damaged data in the kernel. A faulty driver, or faulty RAM.",
              {UpdateDriver, TestRam, RepairWindows, RemoveSecurity}, FixAction.MemoryTest, FixAction.Sfc, FixAction.DeviceManager)
            B(&H13AUI, "KERNEL_MODE_HEAP_CORRUPTION", 0,
              "Kernel memory was damaged, usually by a driver (graphics drivers are common), sometimes by RAM.",
              {UpdateDriver, TestRam}, FixAction.MemoryTest, FixAction.DeviceManager)
            B(&H154UI, "UNEXPECTED_STORE_EXCEPTION", 1,
              "Windows' memory compression store failed reading from the disk. Usually the system disk or its driver/firmware; also antivirus.",
              {TestDisk, "Update the SSD firmware.", RemoveSecurity, RepairWindows}, FixAction.CheckDisk, FixAction.Sfc)
            B(&H7AUI, "KERNEL_DATA_INPAGE_ERROR", 1,
              "Windows could not read needed data from the disk (page file). Failing disk, loose cable, or faulty RAM.",
              {TestDisk, "Reseat or replace the SATA cable / NVMe drive.", TestRam}, FixAction.CheckDisk, FixAction.MemoryTest)
            B(&H77UI, "KERNEL_STACK_INPAGE_ERROR", 1,
              "Windows could not read kernel data back from the disk. Failing disk, cable or RAM.",
              {TestDisk, TestRam}, FixAction.CheckDisk, FixAction.MemoryTest)
            B(&H24UI, "NTFS_FILE_SYSTEM", 1,
              "The NTFS file system hit a problem. The disk or the file system on it may be damaged.",
              {TestDisk, "Run chkdsk /f on the drive (needs a restart for the system drive).", RepairWindows}, FixAction.CheckDisk, FixAction.Sfc)
            B(&H4EUI, "PFN_LIST_CORRUPT", 1,
              "Windows' list of physical memory pages is damaged. Usually faulty RAM; sometimes a driver.",
              {TestRam, RemoveOverclock, UpdateDriver}, FixAction.MemoryTest)
            B(&H12BUI, "FAULTY_HARDWARE_CORRUPTED_PAGE", 1,
              "Windows found a memory page damaged by faulty hardware, most likely RAM.",
              {TestRam, RemoveOverclock}, FixAction.MemoryTest)
            B(&H109UI, "CRITICAL_STRUCTURE_CORRUPTION", 0,
              "Windows found a core kernel structure changed. Caused by drivers that patch the kernel (old anti-cheat, virtualization or hacking tools) or by faulty RAM.",
              {RemoveSecurity, "Uninstall old virtualization or system tweaking tools.", TestRam}, FixAction.MemoryTest, FixAction.AppsSettings)
            B(&H10DUI, "WDF_VIOLATION", -1,
              "A driver built on Microsoft's driver framework broke its rules. Often keyboard, mouse or other USB device drivers.",
              {UpdateDriver, "Unplug USB devices one by one (and uninstall their software) to find the one at fault."}, FixAction.DeviceManager)
            B(&HC4UI, "DRIVER_VERIFIER_DETECTED_VIOLATION", -1,
              "Driver Verifier (a Windows testing tool) caught a driver doing something wrong.",
              {"The driver named above is faulty: update or remove it.", "If you turned on Driver Verifier yourself, turn it off with: verifier /reset"}, FixAction.DeviceManager)
            B(&HCEUI, "DRIVER_UNLOADED_WITHOUT_CANCELLING_PENDING_OPERATIONS", -1,
              "A driver was unloaded but left work behind.",
              {UpdateDriver}, FixAction.DeviceManager)
            B(&H7BUI, "INACCESSIBLE_BOOT_DEVICE", 1,
              "Windows could not reach the system disk while starting. Disk, storage controller setting (AHCI/RAID) or storage driver.",
              {"Check the SATA/NVMe mode in the BIOS was not changed.", TestDisk}, FixAction.CheckDisk)
            B(&HE2UI, "MANUALLY_INITIATED_CRASH", 0,
              "Someone started this crash on purpose (a keyboard shortcut or a tool). It does not point to a problem.",
              {"Nothing to fix unless you didn't do this yourself."}, FixAction.None)
            B(&HDEADDEADUI, "MANUALLY_INITIATED_CRASH1", 0,
              "This crash was started on purpose (for example by a debugger). It does not point to a problem.",
              {"Nothing to fix unless you didn't do this yourself."}, FixAction.None)
            B(&H1C8UI, "MANUALLY_INITIATED_POWER_BUTTON_HOLD", 0,
              "The power button was held down, so Windows saved a snapshot before turning off. Look at why the PC was frozen at that time.",
              {"Check the events before this time for what made the PC hang."}, FixAction.ReliabilityMonitor)
            B(&H144UI, "BUGCODE_USB3_DRIVER", -1,
              "The USB 3 driver had a problem with a device. Windows usually recovers.",
              {"Update the USB/chipset drivers.", "Try the device on another port or without a hub."}, FixAction.DeviceManager)
            B(&H15FUI, "CONNECTED_STANDBY_WATCHDOG_TIMEOUT_LIVEDUMP", -1,
              "A driver blocked the PC from entering or leaving modern standby (sleep).",
              {UpdateDriver, UpdateBios}, FixAction.PowerOptions)
            B(&H1A8UI, "BUGCODE_WIFIADAPTER_DRIVER", -1,
              "The Wi-Fi driver had a problem.",
              {"Update the Wi-Fi driver from the PC or chip maker."}, FixAction.DeviceManager)
            B(&H18BUI, "SECURE_KERNEL_ERROR", 0,
              "The secure kernel (part of virtualization-based security) hit an error.",
              {UpdateBios, UpdateDriver, TestRam}, FixAction.WindowsUpdate)

            ' ---------------- app exceptions ----------------
            E(&HC0000005UI, "Access violation", -1,
              "The program tried to read or write memory it did not own. This is a bug in the program, a plug-in/overlay injected into it, or (rarely) faulty RAM.",
              {"Update the program.", "Turn off overlays and injectors (Discord, Steam, MSI Afterburner/RivaTuner, GeForce/Radeon overlays) and test.", "Reinstall the program."}, FixAction.AppsSettings)
            E(&HC0000409UI, "Stack buffer overrun / fail fast", -1,
              "The program stopped itself on purpose because it detected damaged memory or an impossible state. Usually a program bug, a bad plug-in, or damaged program files.",
              {"Update or reinstall the program.", "Remove plug-ins/mods and test."}, FixAction.AppsSettings)
            E(&HC0000374UI, "Heap corruption", -1,
              "The program damaged its own memory. A program bug, a plug-in, or (rarely) faulty RAM.",
              {"Update or reinstall the program.", "If many different programs crash this way, test the RAM."}, FixAction.AppsSettings, FixAction.MemoryTest)
            E(&HC00000FDUI, "Stack overflow", -1,
              "The program ran out of stack memory, usually because of endless recursion. A program bug.",
              {"Update the program or report the crash to its makers."}, FixAction.AppsSettings)
            E(&HE0434352UI, ".NET exception", -1,
              "A .NET program hit an error it did not handle. The event log (.NET Runtime, Application Error) usually has the exact error text.",
              {"Look at the '.NET Runtime' events near the crash time for the error message.", "Repair or reinstall the program and the .NET runtime it needs."}, FixAction.EventViewer)
            E(&H80131623UI, ".NET fail fast", -1,
              "The .NET program stopped itself on purpose (Environment.FailFast) because something went badly wrong inside it.",
              {"Look at the '.NET Runtime' events near the crash time for the reason.", "Update or reinstall the program."}, FixAction.EventViewer)
            E(&H80131506UI, ".NET runtime internal error", -1,
              "The .NET runtime inside the program found its own state damaged (ExecutionEngineException). Usually a bug in native code the program uses, a plug-in, or damaged .NET files.",
              {"Update the program and repair the .NET runtime it uses.", "If it happens in many .NET programs, repair Windows (SFC, DISM) and test the RAM."}, FixAction.Sfc)
            E(&HE0434F4DUI, ".NET exception (old runtime)", -1,
              "A program using the old .NET Framework hit an error it did not handle.",
              {"Look at the '.NET Runtime' events near the crash time for the error message.", "Repair the program and the .NET Framework."}, FixAction.EventViewer)
            E(&HC0000008UI, "Invalid handle", -1,
              "The program used a handle (a reference to a file, window or other object) that was already closed. A program bug.",
              {"Update the program."}, FixAction.AppsSettings)
            E(&HC000041DUI, "Unhandled exception in a callback", -1,
              "An error happened inside code that Windows called back into (for example a window message handler) and nothing handled it.",
              {"Update the program.", "Remove plug-ins, shell extensions or overlays that load into it."}, FixAction.AppsSettings)
            E(&HC0000420UI, "Assertion failure", -1,
              "The program checked something it expected to be true and it wasn't, so it stopped.",
              {"Update or reinstall the program."}, FixAction.AppsSettings)
            E(&HC0000025UI, "Noncontinuable exception", -1,
              "The program tried to continue after an error that can't be continued from. A program bug.",
              {"Update the program."}, FixAction.AppsSettings)
            E(&HE06D7363UI, "C++ exception", -1,
              "A C++ program threw an error and nothing caught it. A program bug or missing/damaged files.",
              {"Update or reinstall the program.", "Install the latest Microsoft Visual C++ Redistributable (x64 and x86)."}, FixAction.AppsSettings)
            E(&H80000003UI, "Breakpoint", -1,
              "The program hit a debugger breakpoint, which programs also use to stop on a fatal error.",
              {"Update or reinstall the program."}, FixAction.AppsSettings)
            E(&HC000001DUI, "Illegal instruction", 0,
              "The program ran a CPU instruction this CPU doesn't support or the code was damaged. Can also be an unstable CPU overclock.",
              {"Check that the program supports your CPU.", RemoveOverclock}, FixAction.None)
            E(&HC0000006UI, "In-page error", 1,
              "Windows could not read part of the program from the disk. The disk or a network drive failed.",
              {TestDisk, "If the program runs from a USB or network drive, copy it to the local disk."}, FixAction.CheckDisk)
            E(&HC0000094UI, "Integer divide by zero", -1,
              "The program divided by zero. A program bug.",
              {"Update the program or report the crash."}, FixAction.None)
            E(&HC0000135UI, "DLL not found", -1,
              "The program could not find a DLL it needs.",
              {"Reinstall the program.", "Install the latest Microsoft Visual C++ Redistributable and .NET runtimes."}, FixAction.AppsSettings)
            E(&HC0000142UI, "DLL initialization failed", -1,
              "A DLL the program needs failed to start.",
              {"Reinstall the program.", RepairWindows}, FixAction.Sfc)
            E(&HC06D007EUI, "Module not found (delay load)", -1,
              "The program tried to load a DLL later in its run and it was missing.",
              {"Reinstall the program and its runtimes."}, FixAction.AppsSettings)
            E(&HC0000417UI, "Invalid parameter (C runtime)", -1,
              "The program passed a bad value to the C runtime library. A program bug.",
              {"Update the program."}, FixAction.None)
            E(&HC0000602UI, "Fail fast exception", -1,
              "The program shut itself down immediately because of an unrecoverable error.",
              {"Update or reinstall the program."}, FixAction.AppsSettings)
            E(&H40000015UI, "Fatal app exit (abort)", -1,
              "The program called abort() and ended itself.",
              {"Update or reinstall the program."}, FixAction.AppsSettings)
            E(&HCFFFFFFFUI, "Application hang", -1,
              "The program stopped responding and was closed (by you or by Windows).",
              {"Check whether the program was waiting on a slow disk or network drive.", "Update the program."}, FixAction.None)
        End Sub

        Public Function Lookup(code As UInteger) As CodeInfo
            Dim info As CodeInfo = Nothing
            If _bug.TryGetValue(code, info) Then Return info
            Return Nothing
        End Function

        Public Function LookupException(code As UInteger) As CodeInfo
            Dim info As CodeInfo = Nothing
            If _exc.TryGetValue(code, info) Then Return info
            Return Nothing
        End Function

        Public Function BugCheckCount() As Integer
            Return _bug.Count
        End Function

        ''' <summary>Turns "0x133", "133", "0x00000133" or "1000007e" into a number (the 0x1000xxxx variants mean the same as 0xxx).</summary>
        Public Function ParseCode(text As String) As UInteger
            If String.IsNullOrWhiteSpace(text) Then Return 0UI
            Dim t As String = text.Trim().Replace("`", "")
            If t.StartsWith("0x", StringComparison.OrdinalIgnoreCase) Then t = t.Substring(2)
            Dim v As ULong
            If Not ULong.TryParse(t, Globalization.NumberStyles.HexNumber, Globalization.CultureInfo.InvariantCulture, v) Then Return 0UI
            If v > UInteger.MaxValue Then v = v And &HFFFFFFFFUL
            Return CUInt(v)
        End Function

        ''' <summary>0x1000007E is the same stop code as 0x7E (the high bit only says the dump has extra data).</summary>
        Public Function NormalizeBugCheck(code As UInteger) As UInteger
            If (code And &HFFFFF000UI) = &H10000000UI Then Return code And &HFFFUI
            Return code
        End Function

        Public Function Hex(code As UInteger) As String
            If code > &HFFFFUI Then Return "0x" & code.ToString("X8")
            Return "0x" & code.ToString("X")
        End Function
    End Module
End Namespace
