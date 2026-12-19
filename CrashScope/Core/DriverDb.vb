Option Strict On

Imports System.Collections.Generic

Namespace CrashScope

    Public Class DriverInfo
        Public Property Pattern As String = ""
        Public Property Vendor As String = ""
        Public Property Description As String = ""
        Public Property Category As String = ""
        Public Property Url As String = ""
        Public Property IsWindows As Boolean
        Public Property Advice As String = ""
    End Class

    ''' <summary>
    ''' Maps driver and module file names (nvlddmkm.sys, rt640x64.sys...) to who made them and what they are for,
    ''' so "nvlddmkm.sys" can be shown as "NVIDIA graphics driver" with a link to NVIDIA's driver page.
    ''' </summary>
    Public Module DriverDb

        Public Const NvidiaUrl As String = "https://www.nvidia.com/en-us/drivers/"
        Public Const AmdUrl As String = "https://www.amd.com/en/support/download/drivers.html"
        Public Const IntelUrl As String = "https://www.intel.com/content/www/us/en/support/detect.html"
        Public Const RealtekUrl As String = "https://www.realtek.com/Download/"

        Private ReadOnly _list As New List(Of DriverInfo)

        Private Sub A(patterns As String, vendor As String, description As String, category As String, url As String, Optional advice As String = "", Optional isWindows As Boolean = False)
            For Each p In patterns.Split(","c)
                _list.Add(New DriverInfo With {.Pattern = p.Trim().ToLowerInvariant(), .Vendor = vendor, .Description = description,
                                               .Category = category, .Url = url, .Advice = advice, .IsWindows = isWindows})
            Next
        End Sub

        Private Sub W(patterns As String, description As String, category As String, advice As String)
            A(patterns, "Microsoft (part of Windows)", description, category, "", advice, True)
        End Sub

        Sub New()
            ' ---- graphics ----
            A("nvlddmkm,nvkflt,nvdispco*,nvpcf", "NVIDIA", "NVIDIA graphics driver", "Graphics", NvidiaUrl,
              "Clean-install the NVIDIA driver (DDU in Safe Mode, then the newest Game Ready or Studio driver).")
            A("nvhda64v,nvvad64v,nvvhci,nvmodulestracker", "NVIDIA", "NVIDIA audio / virtual device driver", "Audio", NvidiaUrl)
            A("amdkmdag,atikmdag,atikmpag,amdkmpfd,amdfendr,amdxe,amdwddmg,amduw23*,amdacpbus,amdafd", "AMD", "AMD Radeon graphics driver", "Graphics", AmdUrl,
              "Clean-install the AMD driver (AMD Cleanup Utility or DDU, then the newest Adrenalin driver).")
            A("amdsata,amdsbs,amdpsp,amdgpio2,amdgpio3,amdi2c,amdxata,amdpcidev,amdmicrocode,amdfendrmgr,amdpmf", "AMD", "AMD chipset driver", "Chipset", AmdUrl,
              "Install the newest AMD chipset driver for your motherboard.")
            A("igdkmd64,igdkmdn64,igdkmdnd64,igdkmd32,igdkmdnd*,igfxn,igfx*", "Intel", "Intel graphics driver", "Graphics", IntelUrl,
              "Update the Intel graphics driver (Intel Driver & Support Assistant, or the PC maker's site for laptops).")
            ' ---- storage ----
            A("iastora,iastorac,iastorav,iastorvd,iastore,iastor*,rstmwdrv", "Intel", "Intel Rapid Storage Technology driver", "Storage", IntelUrl,
              "Update Intel RST from the PC/motherboard maker, or switch to Windows' own storage driver if you don't use RAID.")
            A("secnvme,samsungnvme*", "Samsung", "Samsung NVMe SSD driver", "Storage", "https://semiconductor.samsung.com/consumer-storage/support/tools/",
              "Update the SSD firmware and driver with Samsung Magician.")
            A("mvs91xx,mv91xx", "Marvell", "Marvell SATA controller driver", "Storage", "")
            A("nvstor,nvstor64", "NVIDIA", "NVIDIA storage driver (old chipsets)", "Storage", "")
            ' ---- network ----
            A("netwtw*,netwbw*,netwlv64,netwns64", "Intel", "Intel Wi-Fi driver", "Network", IntelUrl,
              "Update the Intel Wi-Fi driver (Intel Driver & Support Assistant).")
            A("e1d*,e1i*,e1r*,e2f*,ixgbn*,iansminiport", "Intel", "Intel Ethernet driver", "Network", IntelUrl)
            A("rt640x64,rtux64w10,rt68cx21,rtwlane*,rtwlanu*,rtkfilter,rtcx21x64,rtump64x64", "Realtek", "Realtek network driver", "Network", RealtekUrl,
              "Update the Realtek network driver from the motherboard/laptop maker or Realtek.")
            A("rtkvhd64,rtkvhd*,rtkaudiouniversalservice,rtkapo*", "Realtek", "Realtek audio driver", "Audio", RealtekUrl)
            A("kfeco*,killer*,e2kw10x64", "Rivet Networks (Killer)", "Killer network driver", "Network", "https://www.intel.com/content/www/us/en/products/details/wireless/killer.html")
            A("athw8x,athwnx,athw10x,qcamain*,qca61x4*", "Qualcomm Atheros", "Qualcomm Atheros Wi-Fi driver", "Network", "")
            A("bcmwl63a,bcmwl63al,bcmfn2", "Broadcom", "Broadcom Wi-Fi driver", "Network", "")
            A("mtkwlex,mtkwl6ex,mtkwecx", "MediaTek", "MediaTek Wi-Fi driver", "Network", "")
            A("ibtusb,ibtpcie", "Intel", "Intel Bluetooth driver", "Bluetooth", IntelUrl)
            A("wintun", "WireGuard", "Wintun VPN adapter (WireGuard and other VPNs)", "VPN", "")
            A("tap0901,tapwindows*,ovpn-dco", "OpenVPN", "OpenVPN network adapter", "VPN", "")
            A("npcap,npf", "Nmap Project", "Npcap packet capture driver (Wireshark)", "Network tools", "")
            ' ---- security ----
            A("aswsp*,aswsnx,aswmonflt,aswvmm,aswarpot,aswbidsdriver,aswbuniv,aswstm,aswrdr2,aswhdske,aswblog,aswkbd,aswrvrt,aswelam", "Gen Digital", "Avast / AVG antivirus driver", "Security", "",
              "Update or uninstall Avast/AVG (use their removal tool) and test with Microsoft Defender.")
            A("avgsp,avgsnx,avgmonflt", "Gen Digital", "AVG antivirus driver", "Security", "")
            A("klif,kneps,klflt,klhk,kl1,klbackupflt,klim6,klwfp,klpd", "Kaspersky", "Kaspersky security driver", "Security", "",
              "Update or uninstall Kaspersky (kavremover) and test with Microsoft Defender.")
            A("bdselfpr,gzflt,avc3,avckf,trufos,bddci,atc,bdfndisf6,bdvedisk", "Bitdefender", "Bitdefender security driver", "Security", "")
            A("mfehidk,mfewfpk,mfeavfk,mfefirek,mfeelamk,mfencbdc", "McAfee", "McAfee security driver", "Security", "",
              "Update or uninstall McAfee (MCPR tool) and test with Microsoft Defender.")
            A("epfwwfp,ehdrv,eamonm,edevmon,epfw", "ESET", "ESET security driver", "Security", "")
            A("sophosed,savonaccess,sntp,hmpalert", "Sophos", "Sophos security driver", "Security", "")
            A("symefasi*,srtsp*,symevnt*,bhdrvx64,ccsetx64", "Gen Digital", "Norton security driver", "Security", "")
            A("wdfilter,wdboot,wdnisdrv,mpfilter,mpkslx*", "Microsoft", "Microsoft Defender antivirus driver", "Security", "",
              "Rarely the real cause. Update Windows; if another antivirus is also installed, remove one of them.", True)
            ' ---- anti-cheat ----
            A("easyanticheat*,eac_*", "Epic Games", "Easy Anti-Cheat driver", "Anti-cheat", "",
              "Repair the game's Easy Anti-Cheat installation, or uninstall games you no longer play.")
            A("bedaisy,beservice", "BattlEye", "BattlEye anti-cheat driver", "Anti-cheat", "")
            A("vgk,vgc", "Riot Games", "Riot Vanguard anti-cheat driver", "Anti-cheat", "",
              "Reinstall Riot Vanguard or uninstall it if you no longer play Riot games.")
            A("faceit*", "FACEIT", "FACEIT anti-cheat driver", "Anti-cheat", "")
            A("mhyprot*", "HoYoverse", "miHoYo/HoYoverse anti-cheat driver", "Anti-cheat", "")
            A("xhunter1,xhunter64", "Wellbia", "XIGNCODE anti-cheat driver", "Anti-cheat", "")
            A("ace-base*,ace-core*,ace-game*,acesdk*", "Tencent", "ACE anti-cheat driver", "Anti-cheat", "")
            ' ---- hardware tools / RGB / overclocking ----
            A("rtcore64,rtcore32", "MSI / RivaTuner", "MSI Afterburner hardware access driver", "Tuning tool", "",
              "Close or uninstall MSI Afterburner/RivaTuner and remove any GPU overclock.")
            A("winring0x64,winring0,winring0_1_2_0", "OpenLibSys (various tools)", "WinRing0 hardware access driver (fan, RGB, monitoring tools)", "Tuning tool", "",
              "Uninstall fan-control, RGB and monitoring tools you don't need. WinRing0 is old and unsafe.")
            A("asio,asio2,asio3,asusgio*,asustp*,atkwmiacpi*,asusfan*", "ASUS", "ASUS utility driver (AI Suite, Armoury Crate)", "Tuning tool", "",
              "Uninstall AI Suite / Armoury Crate (use the ASUS uninstall tool) and test.")
            A("gdrv,gdrv2,gdrv3,gvcidrv64", "Gigabyte", "Gigabyte utility driver (App Center, RGB Fusion)", "Tuning tool", "")
            A("msio64,msio32,ntiolib*,nticore*", "MSI", "MSI utility driver (Dragon Center, Mystic Light)", "Tuning tool", "")
            A("cpuz1*,cpuz_x64", "CPUID", "CPU-Z / HWMonitor driver", "Tuning tool", "")
            A("hwinfo64a,hwinfo64i,hwinfo_x64", "REALiX", "HWiNFO driver", "Tuning tool", "")
            A("inpoutx64,inpout32", "Various", "InpOut hardware access driver", "Tuning tool", "")
            A("corsairvbusdriver,corsairvhiddriver,cpuidsdk", "Corsair", "Corsair iCUE driver", "Tuning tool", "")
            A("rzudd,rzpnk,rzendpt,rzdev*", "Razer", "Razer device driver", "Devices", "")
            A("lgbusenum,lgvirhid,lgjoyxlcore,logi_*", "Logitech", "Logitech device driver", "Devices", "")
            ' ---- virtualization ----
            A("vboxdrv,vboxnetlwf,vboxusbmon,vboxnetadp6,vboxsup", "Oracle", "VirtualBox driver", "Virtualization", "https://www.virtualbox.org/wiki/Downloads",
              "Update VirtualBox or uninstall it.")
            A("vmx86,vmci,vmnetadapter,vmnetbridge,vmnetuserif,hcmon,vmusb", "Broadcom (VMware)", "VMware driver", "Virtualization", "")
            ' ---- Windows itself ----
            W("ntoskrnl,ntkrnlmp,ntkrnlpa,ntkrpamp,nt", "Windows kernel", "Windows",
              "The Windows kernel is named when the real culprit left no clear trace. Look at the other crashes and the hardware events: faulty RAM or another driver is the usual cause.")
            W("hal", "Windows hardware abstraction layer", "Windows", "Usually a hardware or BIOS problem. Update the BIOS and check for hardware errors (WHEA events).")
            W("win32kfull,win32kbase,win32k,win32kns", "Windows graphics/window subsystem", "Windows", "Often caused by graphics drivers or programs that hook into the desktop (overlays, skins).")
            W("dxgkrnl,dxgmms2,dxgmms1,watchdog,basicrender,basicdisplay", "DirectX graphics kernel", "Graphics", "Almost always the graphics card driver underneath. Update or clean-install it.")
            W("tcpip,ndis,netio,afd,fwpkclnt,wfplwfs,pacer,nwifi,vwififlt", "Windows networking", "Network", "Usually a network driver, VPN or firewall product underneath. Update network drivers and remove extra VPN/firewall software.")
            W("fltmgr", "Windows file system filter manager", "Storage", "File system filters belong to antivirus, backup, cloud sync and encryption tools. Remove extra ones.")
            W("ntfs,refs,fastfat,exfat", "Windows file system", "Storage", "Check the disk for errors and its health.")
            W("storport,stornvme,storahci,disk,classpnp,partmgr,volmgr,volsnap,iorate","Windows storage driver", "Storage", "Check the disk's health and update the SSD firmware and storage/chipset drivers.")
            W("usbxhci,ucx01000,usbhub3,usbport,usbehci,usbccgp,usbstor,uaspstor", "Windows USB driver", "USB", "A USB device or the USB controller. Update chipset drivers and try devices on other ports.")
            W("hidclass,kbdhid,mouhid,hidusb,kbdclass,mouclass,i8042prt", "Windows keyboard/mouse driver", "Devices", "A keyboard, mouse or other input device or its software.")
            W("portcls,hdaudbus,hdaudio,ks,ksthunk,usbaudio,usbaudio2,audiosrv", "Windows audio", "Audio", "Usually the sound card or headset driver underneath. Update the audio driver.")
            W("acpi,pci,intelpep,amdpep", "Windows ACPI/PCI (motherboard)", "Chipset", "Update the BIOS and chipset drivers.")
            W("intelppm,amdppm,processr", "Windows processor power management", "Chipset", "Update the BIOS. Undo CPU overclocks/undervolts.")
            W("cldflt", "Windows cloud files (OneDrive and others)", "Storage", "Update OneDrive or other cloud sync apps.")
            W("bthusb,bthport,bthenum,btfilter,rfcomm", "Windows Bluetooth", "Bluetooth", "Update the Bluetooth driver from the PC maker.")
            W("wdf01000","Windows driver framework", "Windows", "Another driver that uses this framework is the real cause.")
            W("ci,cng,ksecdd,msrpc", "Windows security/crypto component", "Windows", "Repair Windows system files (SFC, DISM).")
            W("vid,hvix64,hvax64,hvservice,vmbus,winhvr", "Windows Hyper-V", "Virtualization", "Update the BIOS; check virtualization settings and other virtualization software.")
            ' ---- pseudo-modules used by the debugger ----
            A("memory_corruption", "(unknown)", "Memory corruption - the debugger could not name a single driver", "Hardware?", "",
              "Often faulty RAM or an unstable overclock, sometimes a driver that damaged memory. Test the RAM.")
            A("hardware,hardware_disk,hardware_ram,hardware_cpu*", "(hardware)", "The hardware itself reported the error", "Hardware", "",
              "Check RAM, CPU temperature, power supply and overclocks.")
        End Sub

        ''' <summary>Finds a driver by file or module name (with or without .sys/.dll/.exe). Returns Nothing when unknown.</summary>
        Public Function Lookup(name As String) As DriverInfo
            If String.IsNullOrWhiteSpace(name) Then Return Nothing
            Dim n As String = name.Trim().ToLowerInvariant()
            Dim slash As Integer = n.LastIndexOfAny({"\"c, "/"c})
            If slash >= 0 Then n = n.Substring(slash + 1)
            For Each ext In {".sys", ".dll", ".exe"}
                If n.EndsWith(ext) Then n = n.Substring(0, n.Length - ext.Length) : Exit For
            Next
            ' exact names first, then prefixes ("netwtw*")
            For Each d In _list
                If Not d.Pattern.EndsWith("*") AndAlso d.Pattern = n Then Return d
            Next
            For Each d In _list
                If d.Pattern.EndsWith("*") AndAlso n.StartsWith(d.Pattern.TrimEnd("*"c)) Then Return d
            Next
            Return Nothing
        End Function

        Public Function Count() As Integer
            Return _list.Count
        End Function
    End Module
End Namespace
