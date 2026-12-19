Option Strict On

Imports System.IO
Imports System.IO.Compression
Imports System.Net.Http
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks

Namespace CrashScope

    ''' <summary>
    ''' Gets Microsoft's command-line debugger (cdb.exe) into the "tools" folder next to CrashScope.exe.
    ''' It comes from the official WinDbg package: the .appinstaller file at aka.ms/windbg/download names the current
    ''' windbg.msixbundle; only the x64 package inside it is read (with HTTP range requests, so the other
    ''' architectures are not downloaded) and its "amd64" folder is extracted to tools\windbg. Nothing is installed.
    ''' </summary>
    Public Module DebuggerTool

        Public Const AppInstallerUrl As String = "https://aka.ms/windbg/download"
        Public Const SymbolServer As String = "https://msdl.microsoft.com/download/symbols"

        Public Function ToolsFolder() As String
            Return Path.Combine(Path.GetDirectoryName(Environment.ProcessPath), "tools")
        End Function

        Public Function DebuggerFolder() As String
            Return Path.Combine(ToolsFolder(), "windbg")
        End Function

        Public Function SymbolsFolder() As String
            Return Path.Combine(ToolsFolder(), "symbols")
        End Function

        ''' <summary>cdb.exe in tools\windbg, else an installed copy from the Windows SDK/WDK; "" when there is none.</summary>
        Public Function FindCdb() As String
            Dim own As String = Path.Combine(DebuggerFolder(), "cdb.exe")
            If File.Exists(own) Then Return own
            For Each pf In {Environment.GetEnvironmentVariable("ProgramFiles(x86)"), Environment.GetEnvironmentVariable("ProgramFiles")}
                If String.IsNullOrEmpty(pf) Then Continue For
                Dim kit As String = Path.Combine(pf, "Windows Kits", "10", "Debuggers", "x64", "cdb.exe")
                If File.Exists(kit) Then Return kit
            Next
            Return ""
        End Function

        Public Function IsOwnCopy(cdbPath As String) As Boolean
            Return cdbPath.StartsWith(DebuggerFolder(), StringComparison.OrdinalIgnoreCase)
        End Function

        Private Function NewClient() As HttpClient
            Dim h As New HttpClientHandler With {.AllowAutoRedirect = True}
            Dim c As New HttpClient(h) With {.Timeout = TimeSpan.FromMinutes(30)}
            c.DefaultRequestHeaders.UserAgent.ParseAdd("CrashScope")
            Return c
        End Function

        Private Function IsMicrosoftHost(u As Uri) As Boolean
            Dim h As String = u.Host.ToLowerInvariant()
            Return u.Scheme = Uri.UriSchemeHttps AndAlso (h.EndsWith(".microsoft.com") OrElse h = "microsoft.com" OrElse h = "aka.ms")
        End Function

        ''' <summary>Downloads and extracts the debugger. progress gets a short text and 0-100 (or -1 when unknown).</summary>
        Public Async Function DownloadAsync(progress As Action(Of String, Integer), ct As CancellationToken) As Task(Of String)
            Using client = NewClient()
                progress("Looking up the newest WinDbg version...", -1)
                Dim xml As String = Await client.GetStringAsync(AppInstallerUrl, ct)
                Dim m = Regex.Match(xml, "<MainBundle[^>]*\sUri=""([^""]+\.msixbundle)""", RegexOptions.IgnoreCase)
                If Not m.Success Then Throw New InvalidDataException("The WinDbg download page did not name a package.")
                Dim bundleUri As New Uri(m.Groups(1).Value)
                If Not IsMicrosoftHost(bundleUri) Then Throw New InvalidDataException("Refusing to download the debugger from " & bundleUri.Host)
                Log.Write("Debugger package: " & bundleUri.ToString())

                Dim work As String = Path.Combine(ToolsFolder(), "download")
                If Directory.Exists(work) Then Directory.Delete(work, True)
                Directory.CreateDirectory(work)
                Dim msix As String = Path.Combine(work, "windbg_x64.msix")

                ' 1) the x64 package out of the bundle
                Using remote As New HttpRangeStream(client, bundleUri)
                    Await remote.InitAsync(ct)
                    Using bundle As New ZipArchive(remote, ZipArchiveMode.Read)
                        Dim entry As ZipArchiveEntry = Nothing
                        For Each en In bundle.Entries
                            Dim n As String = Uri.UnescapeDataString(en.FullName).ToLowerInvariant()
                            If n.EndsWith(".msix") AndAlso (n.Contains("x64") OrElse n.Contains("amd64")) AndAlso Not n.Contains("arm64") Then entry = en : Exit For
                        Next
                        If entry Is Nothing Then Throw New InvalidDataException("The WinDbg package has no x64 part.")
                        Using src = entry.Open(), dst As New FileStream(msix, FileMode.Create, FileAccess.Write)
                            Dim buf(1024 * 1024 - 1) As Byte
                            Dim total As Long = entry.Length, done As Long = 0
                            Do
                                ct.ThrowIfCancellationRequested()
                                Dim n As Integer = Await src.ReadAsync(buf, 0, buf.Length, ct)
                                If n <= 0 Then Exit Do
                                Await dst.WriteAsync(buf, 0, n, ct)
                                done += n
                                progress("Downloading the debugger (" & IoAggregator.FormatBytes(done) & " of " & IoAggregator.FormatBytes(total) & ")",
                                         If(total > 0, CInt(done * 100 \ total), -1))
                            Loop
                        End Using
                    End Using
                End Using

                ' 2) its amd64 folder into tools\windbg (a fresh folder, then swapped in)
                progress("Extracting...", -1)
                Dim target As String = DebuggerFolder()
                Dim fresh As String = target & ".new"
                If Directory.Exists(fresh) Then Directory.Delete(fresh, True)
                Directory.CreateDirectory(fresh)
                Dim fullFresh As String = Path.GetFullPath(fresh) & Path.DirectorySeparatorChar
                Using pkg = ZipFile.OpenRead(msix)
                    For Each en In pkg.Entries
                        Dim n As String = Uri.UnescapeDataString(en.FullName).Replace("\", "/")
                        If Not n.StartsWith("amd64/", StringComparison.OrdinalIgnoreCase) OrElse n.EndsWith("/") Then Continue For
                        Dim rel As String = n.Substring(6).Replace("/", Path.DirectorySeparatorChar)
                        Dim dest As String = Path.GetFullPath(Path.Combine(fresh, rel))
                        If Not dest.StartsWith(fullFresh, StringComparison.OrdinalIgnoreCase) Then Continue For   ' no "..\" tricks
                        Directory.CreateDirectory(Path.GetDirectoryName(dest))
                        en.ExtractToFile(dest, True)
                    Next
                End Using
                Dim cdb As String = Path.Combine(fresh, "cdb.exe")
                If Not File.Exists(cdb) Then Throw New InvalidDataException("cdb.exe was not found in the WinDbg package.")
                If Not Signature.IsMicrosoftSigned(cdb) Then
                    Directory.Delete(fresh, True)
                    Throw New InvalidDataException("The downloaded cdb.exe is not signed by Microsoft, so it was deleted.")
                End If
                If Directory.Exists(target) Then Directory.Delete(target, True)
                Directory.Move(fresh, target)
                Try
                    Directory.Delete(work, True)
                Catch
                End Try
                progress("Debugger ready.", 100)
                Return Path.Combine(target, "cdb.exe")
            End Using
        End Function
    End Module

    ''' <summary>
    ''' A read-only, seekable stream over a file on a web server that supports HTTP range requests, so ZipArchive can read
    ''' one entry of a big archive without downloading all of it. Falls back to a full download if ranges are refused.
    ''' </summary>
    Public Class HttpRangeStream
        Inherits Stream

        Private ReadOnly _client As HttpClient
        Private ReadOnly _uri As Uri
        Private _length As Long
        Private _pos As Long
        Private _buf As Byte() = Array.Empty(Of Byte)()
        Private _bufStart As Long = -1
        Private Const Chunk As Integer = 4 * 1024 * 1024
        Private _whole As FileStream            ' used when the server does not do ranges

        Public Sub New(client As HttpClient, uri As Uri)
            _client = client
            _uri = uri
        End Sub

        Public Async Function InitAsync(ct As CancellationToken) As Task
            Using req As New HttpRequestMessage(HttpMethod.Get, _uri)
                req.Headers.Range = New Headers.RangeHeaderValue(0, 0)
                Using resp = Await _client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct)
                    resp.EnsureSuccessStatusCode()
                    If resp.StatusCode = Net.HttpStatusCode.PartialContent AndAlso resp.Content.Headers.ContentRange IsNot Nothing AndAlso resp.Content.Headers.ContentRange.Length.HasValue Then
                        _length = resp.Content.Headers.ContentRange.Length.Value
                        Return
                    End If
                End Using
            End Using
            ' no range support: download the whole file to a temp file
            Dim tmp As String = Path.GetTempFileName()
            Using resp = Await _client.GetAsync(_uri, HttpCompletionOption.ResponseHeadersRead, ct)
                resp.EnsureSuccessStatusCode()
                Using src = Await resp.Content.ReadAsStreamAsync(ct), dst As New FileStream(tmp, FileMode.Create, FileAccess.Write)
                    Await src.CopyToAsync(dst, ct)
                End Using
            End Using
            _whole = New FileStream(tmp, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.DeleteOnClose)
            _length = _whole.Length
        End Function

        Public Overrides ReadOnly Property CanRead As Boolean = True
        Public Overrides ReadOnly Property CanSeek As Boolean = True
        Public Overrides ReadOnly Property CanWrite As Boolean = False
        Public Overrides ReadOnly Property Length As Long
            Get
                Return _length
            End Get
        End Property

        Public Overrides Property Position As Long
            Get
                Return _pos
            End Get
            Set(value As Long)
                _pos = value
            End Set
        End Property

        Public Overrides Function Read(buffer() As Byte, offset As Integer, count As Integer) As Integer
            If _pos >= _length OrElse count <= 0 Then Return 0
            If _whole IsNot Nothing Then
                _whole.Position = _pos
                Dim got As Integer = _whole.Read(buffer, offset, count)
                _pos += got
                Return got
            End If
            If _bufStart < 0 OrElse _pos < _bufStart OrElse _pos >= _bufStart + _buf.Length Then Fill(_pos)
            Dim avail As Integer = CInt(_bufStart + _buf.Length - _pos)
            Dim n As Integer = Math.Min(count, avail)
            Array.Copy(_buf, CInt(_pos - _bufStart), buffer, offset, n)
            _pos += n
            Return n
        End Function

        Private Sub Fill(start As Long)
            Dim last As Long = Math.Min(_length - 1, start + Chunk - 1)
            For attempt As Integer = 1 To 3
                Try
                    Using req As New HttpRequestMessage(HttpMethod.Get, _uri)
                        req.Headers.Range = New Headers.RangeHeaderValue(start, last)
                        Using resp = _client.Send(req, HttpCompletionOption.ResponseContentRead)
                            If resp.StatusCode <> Net.HttpStatusCode.PartialContent Then Throw New IOException("The server stopped sending parts of the file (HTTP " & CInt(resp.StatusCode) & ").")
                            Using s = resp.Content.ReadAsStream()
                                Dim ms As New MemoryStream()
                                s.CopyTo(ms)
                                _buf = ms.ToArray()
                                _bufStart = start
                                If _buf.Length = 0 Then Throw New IOException("Empty answer from the server.")
                                Return
                            End Using
                        End Using
                    End Using
                Catch ex As Exception When attempt < 3 AndAlso Not TypeOf ex Is OperationCanceledException
                    Thread.Sleep(1000 * attempt)
                End Try
            Next
        End Sub

        Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
            Select Case origin
                Case SeekOrigin.Begin : _pos = offset
                Case SeekOrigin.Current : _pos += offset
                Case SeekOrigin.End : _pos = _length + offset
            End Select
            Return _pos
        End Function

        Public Overrides Sub Flush()
        End Sub

        Public Overrides Sub SetLength(value As Long)
            Throw New NotSupportedException()
        End Sub

        Public Overrides Sub Write(buffer() As Byte, offset As Integer, count As Integer)
            Throw New NotSupportedException()
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing AndAlso _whole IsNot Nothing Then _whole.Dispose()
            MyBase.Dispose(disposing)
        End Sub
    End Class
End Namespace
