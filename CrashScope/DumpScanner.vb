Option Strict On

Imports System.Collections.Generic
Imports System.IO
Imports System.Linq

Namespace CrashScope

    ''' <summary>Finds crash dumps on this PC and reads what it can from them right away (header, or a cached analysis).</summary>
    Public Module DumpScanner

        Public Function Scan() As List(Of DumpFile)
            Dim windir As String = Environment.GetFolderPath(Environment.SpecialFolder.Windows)
            Dim programData As String = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
            Dim users As String = Path.Combine(Path.GetPathRoot(windir), "Users")
            Dim found As New Dictionary(Of String, DumpFile)(StringComparer.OrdinalIgnoreCase)

            Dim opts As New EnumerationOptions With {.RecurseSubdirectories = True, .IgnoreInaccessible = True, .AttributesToSkip = FileAttributes.ReparsePoint}
            For Each folder In DumpLocations.Folders(windir, programData, users)
                Try
                    If Not Directory.Exists(folder) Then Continue For
                    For Each f In Directory.EnumerateFiles(folder, "*", opts)
                        If DumpLocations.IsDumpFile(f) AndAlso Not found.ContainsKey(f) Then
                            Dim d = Load(f, windir)
                            If d IsNot Nothing Then found(f) = d
                        End If
                    Next
                Catch ex As Exception
                    Log.Write("Could not scan " & folder, ex)
                End Try
            Next
            Dim memory As String = Path.Combine(windir, "MEMORY.DMP")
            If File.Exists(memory) AndAlso Not found.ContainsKey(memory) Then
                Dim d = Load(memory, windir)
                If d IsNot Nothing Then found(memory) = d
            End If
            Return found.Values.OrderByDescending(Function(x) x.Created).ToList()
        End Function

        ''' <summary>Reads one dump file (also used for files the user opens by hand). Nothing when it is not a usable dump.</summary>
        Public Function Load(path As String, Optional windir As String = Nothing) As DumpFile
            Try
                If windir Is Nothing Then windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows)
                Dim fi As New FileInfo(path)
                If Not fi.Exists OrElse fi.Length < 64 Then Return Nothing
                Dim d As New DumpFile With {.Path = fi.FullName, .Size = fi.Length, .Created = fi.LastWriteTime}
                d.Kind = DumpLocations.KindFromPath(fi.FullName, windir)

                Dim q As QuickInfo = Nothing
                Try
                    q = DumpHeader.Read(fi.FullName)
                Catch ex As Exception
                    Log.Write("Could not read the header of " & fi.FullName, ex)
                End Try
                If q IsNot Nothing Then
                    If q.IsKernel AndAlso d.Kind = DumpKind.App Then d.Kind = If(fi.Length > 64L * 1024 * 1024, DumpKind.KernelFull, DumpKind.KernelMini)
                    If q.IsUserMinidump AndAlso d.Kind <> DumpKind.App Then d.Kind = DumpKind.App
                    ' the crash time from inside the dump (a minidump file is only written at the next restart)
                    If q.DumpTime > DateTime.MinValue Then d.Created = q.DumpTime
                End If
                d.Hint = DumpLocations.HintFromPath(fi.FullName, d.Kind)

                Dim fromHeader As CrashAnalysis = If(q IsNot Nothing, DumpHeader.ToAnalysis(q), Nothing)
                Dim cached As String = CdbRunner.Cached(d)
                If cached IsNot Nothing Then
                    d.Analysis = CdbParser.Parse(cached)
                    CdbParser.MergeHeader(d.Analysis, fromHeader, d.IsKernel, d.Hint)
                Else
                    d.Analysis = If(fromHeader, New CrashAnalysis())
                End If
                If d.Kind = DumpKind.App AndAlso d.Analysis.ProcessName = "" Then d.Analysis.ProcessName = d.Hint
                Explainer.Explain(d, d.Analysis)
                If d.Kind = DumpKind.LiveKernel AndAlso d.Hint <> "" Then
                    Dim reason As String = DumpLocations.LiveKernelReason(d.Hint)
                    If reason <> "" AndAlso Not d.Analysis.Explanation.Contains(reason) Then d.Analysis.Explanation = reason & " " & d.Analysis.Explanation
                End If
                Return d
            Catch ex As Exception
                Log.Write("Could not load dump " & path, ex)
                Return Nothing
            End Try
        End Function
    End Module
End Namespace
