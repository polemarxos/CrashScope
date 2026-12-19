Option Strict On

Imports System.Diagnostics
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

Namespace CrashScope

    ''' <summary>Runs "cdb -z dump -c "!analyze -v; q"" and keeps the result, so a dump is only analyzed once.</summary>
    Public Module CdbRunner

        Private Function CacheFolder() As String
            Return Path.Combine(AppSettings.DataFolder(), "analysis")
        End Function

        ''' <summary>Same file (path, size, time) gives the same cache name.</summary>
        Private Function CacheFile(d As DumpFile) As String
            Dim key As String = d.Path.ToLowerInvariant() & "|" & d.Size & "|" & d.Created.Ticks
            Dim hash As Byte() = SHA256.HashData(Encoding.UTF8.GetBytes(key))
            Return Path.Combine(CacheFolder(), Convert.ToHexString(hash).Substring(0, 24) & ".txt")
        End Function

        Public Function Cached(d As DumpFile) As String
            Try
                Dim f As String = CacheFile(d)
                If File.Exists(f) Then Return File.ReadAllText(f)
            Catch
            End Try
            Return Nothing
        End Function

        Public Sub ForgetCache(d As DumpFile)
            Try
                Dim f As String = CacheFile(d)
                If File.Exists(f) Then File.Delete(f)
            Catch
            End Try
        End Sub

        ''' <summary>Runs the debugger. onLine gets each output line (for a live log). Kernel dumps can take minutes the first time (symbols).</summary>
        Public Async Function AnalyzeAsync(d As DumpFile, cdbPath As String, onLine As Action(Of String), ct As CancellationToken) As Task(Of String)
            Directory.CreateDirectory(DebuggerTool.SymbolsFolder())
            Dim sympath As String = "srv*" & DebuggerTool.SymbolsFolder() & "*" & DebuggerTool.SymbolServer
            ' -z dump, -y symbol path (downloads from Microsoft's symbol server into tools\symbols), -c commands;
            ' ".ecxr" first switches app dumps to the crashing thread's context
            Dim commands As String = If(d.IsKernel, "!analyze -v; q", ".ecxr; !analyze -v; q")
            Dim psi As New ProcessStartInfo(cdbPath) With {
                .UseShellExecute = False, .CreateNoWindow = True,
                .RedirectStandardOutput = True, .RedirectStandardError = True, .RedirectStandardInput = True,
                .StandardOutputEncoding = Encoding.UTF8, .WorkingDirectory = Path.GetDirectoryName(cdbPath)
            }
            psi.ArgumentList.Add("-y")
            psi.ArgumentList.Add(sympath)
            psi.ArgumentList.Add("-z")
            psi.ArgumentList.Add(d.Path)
            psi.ArgumentList.Add("-c")
            psi.ArgumentList.Add(commands)
            psi.Environment("_NT_SYMBOL_PATH") = sympath

            Dim sb As New StringBuilder()
            Using p As New Process With {.StartInfo = psi, .EnableRaisingEvents = True}
                AddHandler p.OutputDataReceived, Sub(s, e)
                                                     If e.Data Is Nothing Then Return
                                                     SyncLock sb
                                                         sb.AppendLine(e.Data)
                                                     End SyncLock
                                                     If onLine IsNot Nothing Then onLine(e.Data)
                                                 End Sub
                AddHandler p.ErrorDataReceived, Sub(s, e)
                                                    If e.Data Is Nothing Then Return
                                                    SyncLock sb
                                                        sb.AppendLine(e.Data)
                                                    End SyncLock
                                                End Sub
                p.Start()
                p.BeginOutputReadLine()
                p.BeginErrorReadLine()
                p.StandardInput.Close()      ' never wait for typed input
                Try
                    Using timeout As New CancellationTokenSource(TimeSpan.FromMinutes(20))
                        Using both = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token)
                            Await p.WaitForExitAsync(both.Token)
                        End Using
                    End Using
                Catch ex As OperationCanceledException
                    Try
                        p.Kill(True)
                    Catch
                    End Try
                    Throw
                End Try
                p.WaitForExit()     ' flush the remaining output
            End Using

            Dim text As String
            SyncLock sb
                text = sb.ToString()
            End SyncLock
            ' only keep results that actually contain an analysis
            If text.Contains("Bugcheck Analysis") OrElse text.Contains("Exception Analysis") OrElse text.Contains("FAILURE_BUCKET_ID") Then
                Try
                    Directory.CreateDirectory(CacheFolder())
                    File.WriteAllText(CacheFile(d), text)
                Catch ex As Exception
                    Log.Write("Could not cache the analysis", ex)
                End Try
            End If
            Return text
        End Function
    End Module
End Namespace
