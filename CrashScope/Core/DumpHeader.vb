Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Text

Namespace CrashScope

    ''' <summary>What can be read straight from a dump file's header, without the debugger (fast, no symbols).</summary>
    Public Class QuickInfo
        Public Property IsKernel As Boolean
        Public Property IsUserMinidump As Boolean
        Public Property BugCheckCode As UInteger
        Public Property BugCheckArgs As New List(Of ULong)
        Public Property ExceptionCode As UInteger
        Public Property ExceptionAddress As ULong
        Public Property ProcessImage As String = ""     ' first module of an app dump = the exe
        Public Property ProcessPath As String = ""      ' its full path
        Public Property FaultingModulePath As String = ""
        Public Property FaultingModule As String = ""   ' the module that contains the exception address
        Public Property DumpTime As DateTime            ' when the crash happened (user minidumps: time stamp; kernel dumps: SystemTime)
    End Class

    ''' <summary>
    ''' Reads kernel dump headers (PAGEDU64 / PAGEDUMP) and user-mode minidumps (MDMP) directly.
    ''' Layouts: DUMP_HEADER64/32 from the Windows DDK, MINIDUMP_HEADER/DIRECTORY/EXCEPTION_STREAM/MODULE from minidumpapiset.h.
    ''' </summary>
    Public Module DumpHeader

        Private Const ExceptionStream As UInteger = 6UI
        Private Const ModuleListStream As UInteger = 4UI
        Private Const ModuleEntrySize As Integer = 108
        ''' <summary>DUMP_HEADER64.SystemTime (a FILETIME in UTC): when the blue screen happened. The file itself is only
        ''' copied to C:\Windows\Minidump at the next start, so its date is the restart, not the crash.</summary>
        Private Const SystemTime64 As Integer = &HFA8

        Public Function Read(path As String) As QuickInfo
            Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                Return Read(fs)
            End Using
        End Function

        Public Function Read(s As Stream) As QuickInfo
            Dim q As New QuickInfo()
            If s.Length < 32 Then Return q
            Dim br As New BinaryReader(s, Encoding.ASCII, True)
            s.Position = 0
            Dim sig As String = Encoding.ASCII.GetString(br.ReadBytes(8))

            If sig = "PAGEDU64" Then
                q.IsKernel = True
                If s.Length >= &H60 Then
                    s.Position = &H38
                    q.BugCheckCode = br.ReadUInt32()
                    s.Position = &H40
                    For i As Integer = 0 To 3
                        q.BugCheckArgs.Add(br.ReadUInt64())
                    Next
                End If
                If s.Length >= SystemTime64 + 8 Then
                    s.Position = SystemTime64
                    q.DumpTime = FromFileTime(br.ReadInt64())
                End If
            ElseIf sig = "PAGEDUMP" Then
                q.IsKernel = True
                If s.Length >= &H30 Then
                    s.Position = &H20
                    q.BugCheckCode = br.ReadUInt32()
                    For i As Integer = 0 To 3
                        q.BugCheckArgs.Add(br.ReadUInt32())
                    Next
                End If
            ElseIf sig.StartsWith("MDMP") Then
                q.IsUserMinidump = True
                ReadMinidump(s, br, q)
            End If
            Return q
        End Function

        Private Sub ReadMinidump(s As Stream, br As BinaryReader, q As QuickInfo)
            s.Position = 8
            Dim streams As UInteger = br.ReadUInt32()
            Dim dirRva As UInteger = br.ReadUInt32()
            br.ReadUInt32()                               ' checksum
            Dim stamp As UInteger = br.ReadUInt32()
            If stamp > 0UI Then q.DumpTime = DateTimeOffset.FromUnixTimeSeconds(stamp).LocalDateTime
            If streams = 0UI OrElse streams > 4096UI OrElse CLng(dirRva) + CLng(streams) * 12 > s.Length Then Return

            Dim excRva As Long = -1, modRva As Long = -1
            For i As UInteger = 0UI To streams - 1UI
                s.Position = CLng(dirRva) + CLng(i) * 12
                Dim type As UInteger = br.ReadUInt32()
                br.ReadUInt32()                           ' size
                Dim rva As UInteger = br.ReadUInt32()
                If type = ExceptionStream Then excRva = rva
                If type = ModuleListStream Then modRva = rva
            Next

            If excRva >= 0 AndAlso excRva + 32 <= s.Length Then
                s.Position = excRva + 8                   ' ThreadId + alignment, then MINIDUMP_EXCEPTION
                q.ExceptionCode = br.ReadUInt32()
                br.ReadUInt32()                           ' flags
                br.ReadUInt64()                           ' nested record
                q.ExceptionAddress = br.ReadUInt64()
            End If

            If modRva >= 0 AndAlso modRva + 4 <= s.Length Then
                s.Position = modRva
                Dim n As UInteger = br.ReadUInt32()
                If n = 0UI OrElse n > 10000UI Then Return
                For i As UInteger = 0UI To n - 1UI
                    Dim entry As Long = modRva + 4 + CLng(i) * ModuleEntrySize
                    If entry + ModuleEntrySize > s.Length Then Exit For
                    s.Position = entry
                    Dim base As ULong = br.ReadUInt64()
                    Dim size As UInteger = br.ReadUInt32()
                    br.ReadUInt32() : br.ReadUInt32()     ' checksum, time stamp
                    Dim nameRva As UInteger = br.ReadUInt32()
                    Dim name As String = ReadMinidumpString(s, br, nameRva)
                    If i = 0UI Then
                        q.ProcessImage = LastPart(name)
                        q.ProcessPath = name
                    End If
                    If q.ExceptionAddress <> 0UL AndAlso q.ExceptionAddress >= base AndAlso q.ExceptionAddress - base < CULng(size) Then
                        q.FaultingModule = LastPart(name)
                        q.FaultingModulePath = name
                    End If
                Next
            End If
        End Sub

        ''' <summary>A FILETIME (UTC) as local time, or MinValue when it isn't a believable date.</summary>
        Public Function FromFileTime(ft As Long) As DateTime
            If ft <= 0 Then Return DateTime.MinValue
            Try
                Dim t As DateTime = DateTime.FromFileTimeUtc(ft)
                If t.Year < 2005 OrElse t > DateTime.UtcNow.AddDays(2) Then Return DateTime.MinValue
                Return t.ToLocalTime()
            Catch
                Return DateTime.MinValue
            End Try
        End Function

        ''' <summary>File name from a Windows path (split by hand, so it works the same in the Linux test run).</summary>
        Private Function LastPart(p As String) As String
            If String.IsNullOrEmpty(p) Then Return ""
            Dim i As Integer = p.LastIndexOfAny({"\"c, "/"c})
            Return If(i >= 0, p.Substring(i + 1), p)
        End Function

        Private Function ReadMinidumpString(s As Stream, br As BinaryReader, rva As UInteger) As String
            If rva = 0UI OrElse CLng(rva) + 4 > s.Length Then Return ""
            s.Position = rva
            Dim len As UInteger = br.ReadUInt32()
            If len = 0UI OrElse len > 4096UI OrElse CLng(rva) + 4 + CLng(len) > s.Length Then Return ""
            Return Encoding.Unicode.GetString(br.ReadBytes(CInt(len)))
        End Function

        ''' <summary>Copies the header facts into an analysis, so a dump can be explained before (or without) the debugger.</summary>
        Public Function ToAnalysis(q As QuickInfo) As CrashAnalysis
            Dim a As New CrashAnalysis()
            If q.IsKernel Then
                a.BugCheckCode = BugCheckDb.NormalizeBugCheck(q.BugCheckCode)
                For Each arg In q.BugCheckArgs
                    a.BugCheckArgs.Add(arg.ToString("x"))
                Next
            ElseIf q.IsUserMinidump Then
                a.ExceptionCode = q.ExceptionCode
                a.ProcessName = q.ProcessImage
                a.ProcessPath = q.ProcessPath
                a.ImageName = q.FaultingModule
                a.ModulePath = q.FaultingModulePath
            End If
            Return a
        End Function
    End Module
End Namespace
