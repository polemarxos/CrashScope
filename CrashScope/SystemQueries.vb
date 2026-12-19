Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Management
Imports System.Text

Namespace CrashScope

    ''' <summary>WMI queries: Windows' reliability history, and a short description of this PC's hardware.</summary>
    Public Module SystemQueries

        Public Function ReadReliability(days As Integer) As List(Of ReliabilityRecord)
            Dim since As String = ManagementDateTimeConverter.ToDmtfDateTime(DateTime.Now.AddDays(-days))
            Dim list = QueryReliability(" WHERE TimeGenerated >= '" & since & "'")
            ' some PCs answer the filtered query with "Generic failure": then read everything and filter here
            If list Is Nothing Then list = QueryReliability("")
            If list Is Nothing Then Return New List(Of ReliabilityRecord)
            Dim from As DateTime = DateTime.Now.AddDays(-days)
            Return list.Where(Function(r) r.Time >= from).ToList()
        End Function

        Private Function QueryReliability(where As String) As List(Of ReliabilityRecord)
            Dim list As New List(Of ReliabilityRecord)
            Try
                Using s As New ManagementObjectSearcher("root\cimv2",
                        "SELECT SourceName, EventIdentifier, ProductName, Message, TimeGenerated FROM Win32_ReliabilityRecords" & where)
                    s.Options.Timeout = TimeSpan.FromSeconds(60)
                    For Each o As ManagementObject In s.Get()
                        Using o
                            Dim r As New ReliabilityRecord With {
                                .SourceName = Str(o("SourceName")), .ProductName = Str(o("ProductName")), .Message = Str(o("Message"))}
                            Dim id As Object = o("EventIdentifier")
                            If id IsNot Nothing Then r.EventId = System.Convert.ToInt32(id)
                            Dim t As String = Str(o("TimeGenerated"))
                            If t <> "" Then r.Time = ManagementDateTimeConverter.ToDateTime(t)
                            list.Add(r)
                        End Using
                    Next
                End Using
            Catch ex As Exception
                Log.Write("Reading the reliability history failed" & If(where = "", "", " (filtered)"), ex)
                Return Nothing
            End Try
            Return list
        End Function

        Private Function Str(o As Object) As String
            Return If(o Is Nothing, "", o.ToString().Trim())
        End Function

        Private Function Each1(query As String, fn As Func(Of ManagementObject, String)) As List(Of String)
            Dim l As New List(Of String)
            Try
                Using s As New ManagementObjectSearcher("root\cimv2", query)
                    s.Options.Timeout = TimeSpan.FromSeconds(20)
                    For Each o As ManagementObject In s.Get()
                        Using o
                            Dim v As String = fn(o)
                            If Not String.IsNullOrWhiteSpace(v) Then l.Add(v)
                        End Using
                    Next
                End Using
            Catch ex As Exception
                Log.Write("WMI query failed: " & query, ex)
            End Try
            Return l
        End Function

        ''' <summary>Windows version, CPU, RAM, graphics, disks, motherboard and BIOS - a few lines of plain text.</summary>
        Public Function Describe() As String
            Dim sb As New StringBuilder()
            Dim os = Each1("SELECT Caption, Version, BuildNumber FROM Win32_OperatingSystem",
                           Function(o) Str(o("Caption")) & " (build " & Str(o("BuildNumber")) & ")")
            Dim ubr As String = ""
            Try
                Using k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey("SOFTWARE\Microsoft\Windows NT\CurrentVersion")
                    If k IsNot Nothing Then
                        Dim dv = k.GetValue("DisplayVersion")
                        If dv IsNot Nothing Then ubr = " " & dv.ToString()
                    End If
                End Using
            Catch
            End Try
            sb.AppendLine("Windows: " & String.Join(", ", os) & ubr)
            sb.AppendLine("CPU: " & String.Join(", ", Each1("SELECT Name FROM Win32_Processor", Function(o) Str(o("Name")))))
            Dim ram As Long = 0
            For Each v In Each1("SELECT Capacity FROM Win32_PhysicalMemory", Function(o) Str(o("Capacity")))
                Dim n As Long
                If Long.TryParse(v, n) Then ram += n
            Next
            Dim sticks = Each1("SELECT Capacity, Speed, ConfiguredClockSpeed, Manufacturer FROM Win32_PhysicalMemory",
                               Function(o)
                                   Dim speed As String = Str(If(o("ConfiguredClockSpeed"), o("Speed")))
                                   Return (IoAggregator.FormatBytes(System.Convert.ToInt64(If(o("Capacity"), 0L))) & " " & Str(o("Manufacturer")) &
                                           If(speed <> "" AndAlso speed <> "0", " @ " & speed & " MT/s", "")).Trim()
                               End Function)
            sb.AppendLine("RAM: " & IoAggregator.FormatBytes(ram) & If(sticks.Count > 0, " (" & String.Join("; ", sticks) & ")", ""))
            sb.AppendLine("Graphics: " & String.Join("; ", Each1("SELECT Name, DriverVersion FROM Win32_VideoController",
                                                               Function(o) Str(o("Name")) & " (driver " & Str(o("DriverVersion")) & ")")))
            sb.AppendLine("Disks: " & String.Join("; ", Each1("SELECT Model, Size FROM Win32_DiskDrive",
                                                            Function(o) Str(o("Model")) & " " & IoAggregator.FormatBytes(System.Convert.ToInt64(If(o("Size"), 0L))))))
            sb.AppendLine("Motherboard: " & String.Join(", ", Each1("SELECT Manufacturer, Product FROM Win32_BaseBoard",
                                                                  Function(o) Str(o("Manufacturer")) & " " & Str(o("Product")))))
            sb.AppendLine("BIOS: " & String.Join(", ", Each1("SELECT SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS",
                                                           Function(o)
                                                               Dim d As String = Str(o("ReleaseDate"))
                                                               Return Str(o("SMBIOSBIOSVersion")) & If(d.Length >= 8, " (" & d.Substring(0, 4) & "-" & d.Substring(4, 2) & "-" & d.Substring(6, 2) & ")", "")
                                                           End Function)))
            Return sb.ToString()
        End Function
    End Module
End Namespace
