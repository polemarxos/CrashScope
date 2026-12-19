Option Strict On

Imports System.Collections.Generic

Namespace CrashScope

    Public Enum DumpKind
        KernelMini      ' C:\Windows\Minidump\*.dmp (a blue screen)
        KernelFull      ' C:\Windows\MEMORY.DMP (a blue screen, full or kernel memory)
        LiveKernel      ' C:\Windows\LiveKernelReports (a driver or the GPU hung, Windows recovered)
        App             ' an app crashed (CrashDumps, Windows Error Reporting)
    End Enum

    Public Enum Verdict
        Unknown
        Software
        Hardware
        Mixed
    End Enum

    Public Enum Severity
        Info
        Warning
        [Error]
        Critical
    End Enum

    ''' <summary>Something CrashScope can run or open to fix a problem (each one is confirmed by the user first).</summary>
    Public Enum FixAction
        None
        Sfc
        Dism
        CheckDisk
        MemoryTest
        WindowsUpdate
        OptionalUpdates
        DeviceManager
        PowerOptions
        ReliabilityMonitor
        EventViewer
        StartupRecovery
        StorageSettings
        AppsSettings
        DriverDownload      ' opens the vendor's driver page (FixUrl)
        OpenUrl             ' any other web page (FixUrl)
    End Enum

    Public Class FixButton
        Public Property Action As FixAction
        Public Property Label As String = ""
        Public Property Url As String = ""

        Public Sub New()
        End Sub

        Public Sub New(action As FixAction, label As String, Optional url As String = "")
            Me.Action = action
            Me.Label = label
            Me.Url = url
        End Sub
    End Class

    ''' <summary>A crash dump file found on this PC.</summary>
    Public Class DumpFile
        Public Property Path As String = ""
        Public Property Kind As DumpKind
        Public Property Created As DateTime
        Public Property Size As Long
        ''' <summary>For LiveKernelReports: the subfolder (WATCHDOG, USB, PoW32kWatchdog...). For app dumps: the exe name from the file name.</summary>
        Public Property Hint As String = ""
        Public Property Analysis As CrashAnalysis

        Public ReadOnly Property FileName As String
            Get
                Return System.IO.Path.GetFileName(Path)
            End Get
        End Property

        Public ReadOnly Property KindText As String
            Get
                Select Case Kind
                    Case DumpKind.KernelMini : Return "Blue screen (minidump)"
                    Case DumpKind.KernelFull : Return "Blue screen (full memory dump)"
                    Case DumpKind.LiveKernel : Return "Driver/GPU hang (Windows recovered)"
                    Case Else : Return "App crash"
                End Select
            End Get
        End Property

        ''' <summary>Short form for the list column.</summary>
        Public ReadOnly Property ShortKind As String
            Get
                Select Case Kind
                    Case DumpKind.KernelMini : Return "Blue screen"
                    Case DumpKind.KernelFull : Return "Blue screen (full)"
                    Case DumpKind.LiveKernel : Return "Driver/GPU hang"
                    Case Else : Return "App crash"
                End Select
            End Get
        End Property

        Public ReadOnly Property IsKernel As Boolean
            Get
                Return Kind <> DumpKind.App
            End Get
        End Property
    End Class

    ''' <summary>What the debugger found in one dump, plus CrashScope's explanation of it.</summary>
    Public Class CrashAnalysis
        Public Property BugCheckCode As UInteger
        Public Property BugCheckName As String = ""
        Public Property BugCheckArgs As New List(Of String)
        Public Property ExceptionCode As UInteger
        Public Property ExceptionName As String = ""
        Public Property ModuleName As String = ""
        Public Property ImageName As String = ""
        Public Property ProcessName As String = ""
        ''' <summary>Full path of the program that crashed (from the dump's module list).</summary>
        Public Property ProcessPath As String = ""
        ''' <summary>Full path of the module the crash happened in.</summary>
        Public Property ModulePath As String = ""
        Public Property SymbolName As String = ""
        Public Property FailureBucket As String = ""
        Public Property ProbablyCausedBy As String = ""
        Public Property OsBuild As String = ""
        Public Property RawOutput As String = ""
        ''' <summary>The debugger had no matching Windows symbols, so only the parts read from the dump itself can be trusted.</summary>
        Public Property SymbolsWrong As Boolean
        Public Property AnalyzedAt As DateTime

        ' filled in by Explainer
        Public Property Title As String = ""
        Public Property Summary As String = ""
        Public Property Explanation As String = ""
        Public Property Steps As New List(Of String)
        Public Property Fixes As New List(Of FixButton)
        Public Property Verdict As Verdict
        Public Property VerdictReasons As New List(Of String)
        Public Property DriverVendor As String = ""
        Public Property DriverDescription As String = ""

        Public ReadOnly Property HasBugCheck As Boolean
            Get
                Return BugCheckCode <> 0UI
            End Get
        End Property

        ''' <summary>The file that is most likely to blame (a driver like nvlddmkm.sys, or a dll/exe for app crashes).</summary>
        Public ReadOnly Property Culprit As String
            Get
                If ImageName <> "" Then Return ImageName
                If ProbablyCausedBy <> "" Then Return ProbablyCausedBy
                If ModuleName <> "" Then Return ModuleName
                Return ""
            End Get
        End Property
    End Class

    ''' <summary>One Windows event log entry that CrashScope cares about.</summary>
    Public Class LogEvent
        Public Property LogName As String = ""
        Public Property Provider As String = ""
        Public Property EventId As Integer
        Public Property Level As Integer          ' 1 critical, 2 error, 3 warning, 4 information
        Public Property Time As DateTime
        Public Property Message As String = ""
        Public Property Properties As New List(Of String)

        Public ReadOnly Property LevelText As String
            Get
                Select Case Level
                    Case 1 : Return "Critical"
                    Case 2 : Return "Error"
                    Case 3 : Return "Warning"
                    Case Else : Return "Information"
                End Select
            End Get
        End Property
    End Class

    ''' <summary>Events of the same kind grouped together, with an explanation and what to do.</summary>
    Public Class EventFinding
        Public Property Key As String = ""
        Public Property Title As String = ""
        Public Property Category As String = ""
        Public Property Severity As Severity
        Public Property Explanation As String = ""
        Public Property Steps As New List(Of String)
        Public Property Fixes As New List(Of FixButton)
        Public Property IsHardware As Boolean
        Public Property Events As New List(Of LogEvent)

        Public ReadOnly Property Count As Integer
            Get
                Return Events.Count
            End Get
        End Property

        Public ReadOnly Property LastSeen As DateTime
            Get
                Dim t As DateTime = DateTime.MinValue
                For Each e In Events
                    If e.Time > t Then t = e.Time
                Next
                Return t
            End Get
        End Property

        Public ReadOnly Property FirstSeen As DateTime
            Get
                Dim t As DateTime = DateTime.MaxValue
                For Each e In Events
                    If e.Time < t Then t = e.Time
                Next
                Return If(t = DateTime.MaxValue, DateTime.MinValue, t)
            End Get
        End Property
    End Class

    Public Enum TimelineKind
        BlueScreen
        DriverHang
        AppCrash
        UnexpectedShutdown
        HardwareError
        DiskError
        Install
        Update
        Other
    End Enum

    Public Class TimelineItem
        Public Property Time As DateTime
        Public Property Kind As TimelineKind
        Public Property Title As String = ""
        Public Property Detail As String = ""
        Public Property Source As String = ""
        ''' <summary>Shown instead of "Other" (e.g. "Service").</summary>
        Public Property Label As String = ""

        Public ReadOnly Property KindText As String
            Get
                If Kind = TimelineKind.Other AndAlso Label <> "" Then Return Label
                Select Case Kind
                    Case TimelineKind.BlueScreen : Return "Blue screen"
                    Case TimelineKind.DriverHang : Return "Driver hang"
                    Case TimelineKind.AppCrash : Return "App crash"
                    Case TimelineKind.UnexpectedShutdown : Return "Unexpected shutdown"
                    Case TimelineKind.HardwareError : Return "Hardware error"
                    Case TimelineKind.DiskError : Return "Disk error"
                    Case TimelineKind.Install : Return "Installed / removed"
                    Case TimelineKind.Update : Return "Windows Update"
                    Case Else : Return "Other"
                End Select
            End Get
        End Property
    End Class

    ''' <summary>A record from Windows' reliability history (Reliability Monitor).</summary>
    Public Class ReliabilityRecord
        Public Property Time As DateTime
        Public Property SourceName As String = ""
        Public Property EventId As Integer
        Public Property ProductName As String = ""
        Public Property Message As String = ""
    End Class
End Namespace
