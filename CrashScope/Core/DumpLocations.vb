Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Text.RegularExpressions

Namespace CrashScope

    ''' <summary>Where Windows keeps crash dumps, and how to tell what kind of crash a file is from its path and name.</summary>
    Public Module DumpLocations

        Private ReadOnly AppDumpName As New Regex("^(.+?\.exe)\.\d+\.dmp$", RegexOptions.Compiled Or RegexOptions.IgnoreCase)
        Private ReadOnly WerFolder As New Regex("^(?:AppCrash|AppHang|Critical|NonCritical|BEX64|BEX)_(.+?\.exe)_", RegexOptions.Compiled Or RegexOptions.IgnoreCase)

        ''' <summary>Folders and files to look in. windowsDir = C:\Windows, programData = C:\ProgramData, usersDir = C:\Users.</summary>
        Public Function Folders(windowsDir As String, programData As String, usersDir As String) As List(Of String)
            Dim l As New List(Of String) From {
                Path.Combine(windowsDir, "Minidump"),
                Path.Combine(windowsDir, "LiveKernelReports"),
                Path.Combine(programData, "Microsoft", "Windows", "WER", "ReportArchive"),
                Path.Combine(programData, "Microsoft", "Windows", "WER", "ReportQueue"),
                Path.Combine(windowsDir, "System32", "config", "systemprofile", "AppData", "Local", "CrashDumps")
            }
            Try
                If Directory.Exists(usersDir) Then
                    For Each u In Directory.GetDirectories(usersDir)
                        l.Add(Path.Combine(u, "AppData", "Local", "CrashDumps"))
                    Next
                End If
            Catch
            End Try
            Return l
        End Function

        Public Function IsDumpFile(fileName As String) As Boolean
            Dim ext As String = Path.GetExtension(fileName).ToLowerInvariant()
            Return ext = ".dmp" OrElse ext = ".mdmp" OrElse ext = ".hdmp"
        End Function

        ''' <summary>The kind of crash, decided from where the file is (the header check can still correct it).</summary>
        Public Function KindFromPath(fullPath As String, windowsDir As String) As DumpKind
            Dim p As String = fullPath.Replace("/", "\")
            Dim w As String = windowsDir.TrimEnd("\"c) & "\"
            If p.Equals(w & "MEMORY.DMP", StringComparison.OrdinalIgnoreCase) Then Return DumpKind.KernelFull
            If p.StartsWith(w & "Minidump\", StringComparison.OrdinalIgnoreCase) Then Return DumpKind.KernelMini
            If p.StartsWith(w & "LiveKernelReports\", StringComparison.OrdinalIgnoreCase) Then Return DumpKind.LiveKernel
            Return DumpKind.App
        End Function

        ''' <summary>LiveKernelReports\WATCHDOG\x.dmp gives "WATCHDOG"; chrome.exe.1234.dmp or a WER folder AppCrash_chrome.exe_... gives "chrome.exe".</summary>
        Public Function HintFromPath(fullPath As String, kind As DumpKind) As String
            Dim p As String = fullPath.Replace("/", "\")
            ' split by hand: Path.GetFileName only knows "\" on Windows, and the tests also run on Linux
            Dim parts As String() = p.Split("\"c)
            Dim name As String = parts(parts.Length - 1)
            Dim parent As String = If(parts.Length >= 2, parts(parts.Length - 2), "")
            If kind = DumpKind.LiveKernel Then
                Return If(parent.Equals("LiveKernelReports", StringComparison.OrdinalIgnoreCase), "", parent)
            End If
            If kind = DumpKind.App Then
                Dim m = AppDumpName.Match(name)
                If m.Success Then Return m.Groups(1).Value
                m = WerFolder.Match(If(parent, ""))
                If m.Success Then Return m.Groups(1).Value
            End If
            Return ""
        End Function

        ''' <summary>What LiveKernelReports subfolders mean.</summary>
        Public Function LiveKernelReason(folder As String) As String
            Select Case If(folder, "").ToUpperInvariant()
                Case "WATCHDOG" : Return "The graphics driver stopped responding and was reset."
                Case "USBHUB3", "USBXHCI", "USB" : Return "A USB device or controller stopped responding."
                Case "POW32KWATCHDOG" : Return "The display/desktop stopped responding during sleep or wake."
                Case "NDIS" : Return "A network driver stopped responding."
                Case "PDCWATCHDOG" : Return "A driver blocked sleep (modern standby)."
                Case "STORAGE", "STORPORT" : Return "A disk stopped responding."
                Case "" : Return ""
                Case Else : Return "A driver or device (" & folder & ") stopped responding."
            End Select
        End Function
    End Module
End Namespace
