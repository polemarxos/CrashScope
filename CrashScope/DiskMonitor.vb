Option Strict Off

Imports System.Collections.Concurrent
Imports System.Threading
Imports Microsoft.Diagnostics.Tracing.Parsers
Imports Microsoft.Diagnostics.Tracing.Parsers.Kernel
Imports Microsoft.Diagnostics.Tracing.Session

Namespace CrashScope

    ''' <summary>
    ''' Live disk/file activity from the Windows kernel trace (ETW), like Resource Monitor's Disk tab. Needs administrator
    ''' rights. Uses its own session name, so it doesn't stop other tools that use the classic "NT Kernel Logger"
    ''' (Windows 8 and later allow several kernel sessions).
    ''' </summary>
    Public Class DiskMonitor
        Implements IDisposable

        Public Enum Modes
            Disk = 0          ' physical disk reads/writes (what Resource Monitor shows)
            AllFiles = 1      ' every file read/write, also those served from the cache (much more)
        End Enum

        Public Const SessionName As String = "CrashScope-Live"

        Private ReadOnly _agg As IoAggregator
        Private _session As TraceEventSession
        Private _thread As Thread
        Private ReadOnly _names As New ConcurrentDictionary(Of Integer, String)
        Private _events As Long

        Public Property LastError As String = ""

        ''' <summary>Program paths and publishers of the processes seen.</summary>
        Public ReadOnly Property Programs As New ProgramInfoCache()

        Public Sub New(aggregator As IoAggregator)
            _agg = aggregator
        End Sub

        Public ReadOnly Property IsRunning As Boolean
            Get
                Return _session IsNot Nothing
            End Get
        End Property

        Public ReadOnly Property EventCount As Long
            Get
                Return Interlocked.Read(_events)
            End Get
        End Property

        Public Function Start(mode As Modes) As Boolean
            [Stop]()
            LastError = ""
            Try
                NativeLoader.EnsureKernelTraceControl()
                _session = New TraceEventSession(SessionName) With {.BufferSizeMB = 64}
                Dim kw As KernelTraceEventParser.Keywords = KernelTraceEventParser.Keywords.Process
                If mode = Modes.Disk Then
                    kw = kw Or KernelTraceEventParser.Keywords.DiskIO Or KernelTraceEventParser.Keywords.DiskFileIO
                Else
                    kw = kw Or KernelTraceEventParser.Keywords.FileIOInit Or KernelTraceEventParser.Keywords.FileIO Or KernelTraceEventParser.Keywords.DiskFileIO
                End If
                _session.EnableKernelProvider(kw)

                Dim k = _session.Source.Kernel
                If mode = Modes.Disk Then
                    AddHandler k.DiskIORead, Sub(d As DiskIOTraceData) OnDisk(d, False)
                    AddHandler k.DiskIOWrite, Sub(d As DiskIOTraceData) OnDisk(d, True)
                Else
                    AddHandler k.FileIORead, Sub(d As FileIOReadWriteTraceData) OnFile(d, False)
                    AddHandler k.FileIOWrite, Sub(d As FileIOReadWriteTraceData) OnFile(d, True)
                End If
                AddHandler k.ProcessStart, Sub(d As ProcessTraceData)
                                               _names(d.ProcessID) = ProcessFile(d.ImageFileName)
                                               Programs.Seen(d.ProcessID, ProcessFile(d.ImageFileName), d.CommandLine)
                                           End Sub
                AddHandler k.ProcessDCStart, Sub(d As ProcessTraceData)
                                                 _names(d.ProcessID) = ProcessFile(d.ImageFileName)
                                                 Programs.Seen(d.ProcessID, ProcessFile(d.ImageFileName), d.CommandLine)
                                             End Sub

                Dim s = _session
                _thread = New Thread(Sub()
                                         Try
                                             s.Source.Process()
                                         Catch ex As Exception
                                             LastError = ex.Message
                                             Log.Write("Live activity stopped", ex)
                                         End Try
                                     End Sub) With {.IsBackground = True, .Name = "CrashScope live activity"}
                _thread.Start()
                Return True
            Catch ex As Exception
                LastError = ex.Message
                Log.Write("Live activity could not start", ex)
                Try
                    If _session IsNot Nothing Then _session.Dispose()
                Catch
                End Try
                _session = Nothing
                Return False
            End Try
        End Function

        Private Shared Function ProcessFile(image As String) As String
            If String.IsNullOrEmpty(image) Then Return ""
            Dim i As Integer = image.LastIndexOf("\"c)
            Return If(i >= 0, image.Substring(i + 1), image)
        End Function

        Private Function NameOf_(pid As Integer, fromEvent As String) As String
            If pid = 0 Then Return "System Idle"
            If pid = 4 Then Return "System"
            Dim n As String = Nothing
            If _names.TryGetValue(pid, n) AndAlso n <> "" Then Return n
            If Not String.IsNullOrEmpty(fromEvent) Then
                n = fromEvent
                If Not n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) Then n &= ".exe"
            Else
                Try
                    Using p = System.Diagnostics.Process.GetProcessById(pid)
                        n = p.ProcessName & ".exe"
                    End Using
                Catch
                    n = "pid " & pid
                End Try
            End If
            _names(pid) = n
            Programs.Seen(pid, n)
            Return n
        End Function

        Private Sub OnDisk(d As DiskIOTraceData, isWrite As Boolean)
            Interlocked.Increment(_events)
            Dim pid As Integer = d.ProcessID
            If pid < 0 Then pid = 4
            Dim file As String = d.FileName
            If String.IsNullOrEmpty(file) Then file = "(disk " & d.DiskNumber & ", no file name)"
            _agg.Add(pid, NameOf_(pid, d.ProcessName), file, isWrite, d.TransferSize, d.TimeStamp.ToUniversalTime().Ticks, d.ElapsedTimeMSec)
        End Sub

        Private Sub OnFile(d As FileIOReadWriteTraceData, isWrite As Boolean)
            Interlocked.Increment(_events)
            Dim pid As Integer = d.ProcessID
            If pid < 0 Then pid = 4
            Dim file As String = d.FileName
            If String.IsNullOrEmpty(file) Then file = "(unknown file)"
            _agg.Add(pid, NameOf_(pid, d.ProcessName), file, isWrite, d.IoSize, d.TimeStamp.ToUniversalTime().Ticks)
        End Sub

        Public Sub [Stop]()
            Dim s = _session
            _session = Nothing
            If s IsNot Nothing Then
                Try
                    s.Stop()
                Catch
                End Try
                Try
                    s.Dispose()
                Catch
                End Try
            End If
            _thread = Nothing
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            [Stop]()
        End Sub
    End Class
End Namespace
