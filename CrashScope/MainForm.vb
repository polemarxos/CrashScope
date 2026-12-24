Option Strict Off

Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Threading.Tasks
Imports System.Windows.Forms

Namespace CrashScope

    Public Class MainForm
        Inherits Form

        Private ReadOnly _state As New AppState()
        Private ReadOnly _nav As New NavBar()
        Private ReadOnly _content As New Panel With {.Dock = DockStyle.Fill}
        Private ReadOnly _pages As New List(Of Control)
        Private ReadOnly _crashes As CrashesPage
        Private ReadOnly _events As EventsPage
        Private ReadOnly _timeline As TimelinePage
        Private ReadOnly _statusLabel As New ToolStripStatusLabel With {.Spring = True, .TextAlign = ContentAlignment.MiddleLeft}
        Private ReadOnly _banner As FlowLayoutPanel
        Private ReadOnly _bannerText As Label
        Private _update As UpdateInfo
        Private ReadOnly _search As TextBox
        Private ReadOnly _searchTimer As New Timer With {.Interval = 350}

        ''' <summary>Set by "--selftest folder": load, analyze, screenshot every page into that folder, then close.</summary>
        Public Property SelfTestDir As String = ""

        Public Sub New()
            Text = "CrashScope"
            Icon = UiTheme.AppIcon()
            Size = Ui.DpxSize(1280, 820)
            MinimumSize = Ui.DpxSize(980, 640)
            StartPosition = FormStartPosition.CenterScreen
            Font = Ui.FontBody

            ' ---- header ----
            Dim header As New Panel With {.Dock = DockStyle.Top, .Height = Ui.Dpx(66), .Tag = "header"}
            Dim pic As New PictureBox With {.Size = Ui.DpxSize(44, 44), .Location = New Point(Ui.Dpx(16), Ui.Dpx(11)), .SizeMode = PictureBoxSizeMode.Zoom, .BackColor = Color.Transparent}
            Try
                Using s = GetType(MainForm).Assembly.GetManifestResourceStream("app.ico")
                    If s IsNot Nothing Then
                        Using ic As New Icon(s, New Size(48, 48))
                            pic.Image = ic.ToBitmap()
                        End Using
                    End If
                End Using
            Catch
            End Try
            Dim title As New Label With {.Text = "CrashScope", .Font = New Font("Segoe UI Semibold", 15.0F), .AutoSize = True, .Location = New Point(Ui.Dpx(68), Ui.Dpx(8)),
                                         .ForeColor = Color.White, .BackColor = Color.Transparent, .Tag = "keep"}
            Dim subtitle As New Label With {.Text = "Finds out why Windows or an app crashed  " & ChrW(&H2022) & "  version " & Updater.CurrentVersion().ToString(),
                                            .Font = Ui.FontSmall, .AutoSize = True, .Location = New Point(Ui.Dpx(70), Ui.Dpx(38)), .ForeColor = Color.FromArgb(156, 163, 175),
                                            .BackColor = Color.Transparent, .Tag = "keep"}
            Dim right As New FlowLayoutPanel With {.Dock = DockStyle.Right, .FlowDirection = FlowDirection.RightToLeft, .Width = Ui.Dpx(580), .Padding = Ui.DpxPad(0, 16, 14, 0),
                                                   .BackColor = Color.Transparent, .Tag = "keep", .WrapContents = False}
            Dim bUpdate = Ui.Btn("Check for updates", ButtonKind.Header)
            Dim bReport = Ui.Btn("Export report...", ButtonKind.Header)
            _search = New TextBox With {.Width = Ui.Dpx(250), .Font = Ui.FontBody, .Margin = Ui.DpxPad(0, 4, 16, 0),
                                        .PlaceholderText = "Search crashes and events..."}
            right.Controls.AddRange({bUpdate, bReport, _search})
            ' search after a short pause in typing; Enter searches now, Esc clears
            AddHandler _search.TextChanged, Sub()
                                                _searchTimer.Stop()
                                                _searchTimer.Start()
                                            End Sub
            AddHandler _search.KeyDown, Sub(s, e)
                                            If e.KeyCode = Keys.Escape Then
                                                _search.Clear()
                                                e.SuppressKeyPress = True
                                            ElseIf e.KeyCode = Keys.Enter Then
                                                e.SuppressKeyPress = True
                                                _searchTimer.Stop()
                                                ApplySearch()
                                            End If
                                        End Sub
            AddHandler _searchTimer.Tick, Sub()
                                              _searchTimer.Stop()
                                              ApplySearch()
                                          End Sub
            header.Controls.AddRange({pic, title, subtitle, right})
            AddHandler bUpdate.Click, Async Sub() Await CheckUpdatesAsync(True)
            AddHandler bReport.Click, AddressOf ExportReport

            ' ---- update banner ----
            _banner = New FlowLayoutPanel With {.Dock = DockStyle.Top, .Height = Ui.Dpx(46), .Padding = Ui.DpxPad(14, 8, 14, 4), .Visible = False, .WrapContents = False, .Tag = "card"}
            _bannerText = Ui.Lbl("", Ui.FontBold)
            _bannerText.Margin = Ui.DpxPad(0, 7, 12, 0)
            Dim bNow = Ui.Btn("Update now", ButtonKind.Primary)
            Dim bNotes = Ui.Btn("What's new", ButtonKind.Neutral)
            Dim bLater = Ui.Btn("Later", ButtonKind.Neutral)
            _banner.Controls.AddRange({_bannerText, bNow, bNotes, bLater})
            AddHandler bNow.Click, Async Sub() Await InstallUpdateAsync()
            AddHandler bNotes.Click, Sub()
                                         If _update IsNot Nothing Then MessageBox.Show(Me, If(_update.Notes <> "", _update.Notes, "No notes for this version."),
                                                                                       "CrashScope " & _update.Version.ToString(), MessageBoxButtons.OK, MessageBoxIcon.Information)
                                     End Sub
            AddHandler bLater.Click, Sub() _banner.Visible = False

            ' ---- pages ----
            _crashes = New CrashesPage(_state)
            _events = New EventsPage(_state)
            _timeline = New TimelinePage(_state)
            _pages.AddRange({_crashes, _events, _timeline})
            For Each p In _pages
                p.Visible = False
                _content.Controls.Add(p)
            Next
            _crashes.Visible = True
            _nav.SetItems("Crashes", "Event logs", "Timeline")
            AddHandler _nav.SelectedChanged, Sub() ShowPage(_nav.SelectedIndex)
            AddHandler _events.OpenDump, Async Sub(path, analyze)
                                             _nav.SelectedIndex = 0
                                             Await _crashes.OpenDumpAsync(path, analyze)
                                         End Sub
            AddHandler _timeline.OpenDump, Sub(path)
                                               _nav.SelectedIndex = 0
                                               _crashes.SelectDump(path)
                                           End Sub

            Dim status As New StatusStrip With {.SizingGrip = True}
            status.Items.Add(_statusLabel)

            Controls.Add(_content)
            Controls.Add(_nav)
            Controls.Add(_banner)
            Controls.Add(header)
            Controls.Add(status)

            UiTheme.Apply(Me)
        End Sub

        ''' <summary>Filters the Crashes, Event logs and Timeline pages and shows the number of matches on the tabs.</summary>
        Private Sub ApplySearch()
            Dim q As String = _search.Text.Trim()
            _crashes.SetSearch(q)
            _events.SetSearch(q)
            _timeline.SetSearch(q)
            If q = "" Then
                _nav.SetItems("Crashes", "Event logs", "Timeline")
                SetStatus("")
            Else
                Dim c As Integer = _crashes.MatchCount, ev As Integer = _events.MatchCount
                _nav.SetItems("Crashes (" & c & ")", "Event logs (" & ev & ")", "Timeline")
                SetStatus("Search """ & q & """: " & c & " crash(es) and " & ev & " kind(s) of event match. Press Esc in the search box to clear it.")
            End If
        End Sub

        Private Sub ShowPage(i As Integer)
            For k As Integer = 0 To _pages.Count - 1
                _pages(k).Visible = (k = i)
            Next
        End Sub

        Public Sub SetStatus(text As String)
            If InvokeRequired Then
                BeginInvoke(Sub() SetStatus(text))
                Return
            End If
            _statusLabel.Text = text
        End Sub

        Protected Overrides Sub OnLoad(e As EventArgs)
            MyBase.OnLoad(e)
            UiTheme.FitToScreen(Me)       ' at 150 % the window could be larger than the screen
        End Sub

        Protected Overrides Async Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            SetStatus("Looking for crash dumps and reading the event logs...")
            Try
                Await Task.WhenAll(_state.LoadDumpsAsync(), _state.LoadEventsAsync(), _state.LoadSystemInfoAsync())
                SetStatus(_state.Dumps.Count & " crash dump(s), " & _state.Findings.Count & " kind(s) of crash-related events in the last " & _state.Settings.EventDays & " days")
                Await _state.LoadReliabilityAsync()
            Catch ex As Exception
                Log.Write("Loading failed", ex)
                SetStatus("Loading failed: " & ex.Message)
            End Try
            If SelfTestDir <> "" Then
                Await RunSelfTestAsync()
                Close()
                Return
            End If
            If _state.Settings.CheckForUpdates Then Await CheckUpdatesAsync(False)
        End Sub

        ' ---------------- self-test (used by the CI screenshot workflow) ----------------

        Private Async Function RunSelfTestAsync() As Task
            Dim lines As New List(Of String)
            Dim say = Sub(t As String)
                          lines.Add(DateTime.Now.ToString("HH:mm:ss") & "  " & t)
                          Log.Write("Self-test: " & t)
                      End Sub
            Try
                IO.Directory.CreateDirectory(SelfTestDir)
                _crashes.Unattended = True
                say("version " & Updater.CurrentVersion().ToString() & ", display scale " & Ui.Factor)
                say("dumps: " & _state.Dumps.Count & " - " & String.Join(" | ", _state.Dumps.Take(5).Select(Function(d) d.KindText & ": " & d.Analysis.Title & " [" & d.Path & "]")))
                say("event findings: " & _state.Findings.Count & " - " & String.Join(" | ", _state.Findings.Take(8).Select(Function(f) f.Title & " x" & f.Count)))
                say("reliability records: " & _state.Reliability.Count)
                say("system info: " & _state.SystemInfo.Replace(vbCrLf, " / "))

                ' always test the debugger download too (the runner may already have the Windows SDK debugger)
                If Not IO.File.Exists(IO.Path.Combine(DebuggerTool.DebuggerFolder(), "cdb.exe")) Then
                    Dim dsw = System.Diagnostics.Stopwatch.StartNew()
                    Try
                        Dim got As String = Await DebuggerTool.DownloadAsync(Sub(t, p)
                                                                             End Sub, Threading.CancellationToken.None)
                        Dim files = IO.Directory.GetFiles(DebuggerTool.DebuggerFolder(), "*", IO.SearchOption.AllDirectories)
                        say("debugger download: OK in " & CInt(dsw.Elapsed.TotalSeconds) & " s, " & files.Length & " files, " &
                            Fmt.Bytes(files.Sum(Function(f) New IO.FileInfo(f).Length)) & ", Microsoft-signed: " & Signature.IsMicrosoftSigned(got))
                    Catch ex As Exception
                        say("debugger download FAILED: " & ex.Message)
                    End Try
                End If

                Dim first = _state.Dumps.FirstOrDefault()
                If first IsNot Nothing Then
                    _crashes.SelectDump(first.Path)
                    Dim sw = System.Diagnostics.Stopwatch.StartNew()
                    Dim ok As Boolean = Await _crashes.AnalyzeForTestAsync(first)
                    say("analysis of " & first.FileName & ": " & If(ok, "OK", "FAILED") & " in " & CInt(sw.Elapsed.TotalSeconds) & " s, debugger " & DebuggerTool.FindCdb())
                    If first.Analysis IsNot Nothing Then
                        say("  title: " & first.Analysis.Title)
                        say("  summary: " & first.Analysis.Summary)
                        say("  verdict: " & Explainer.VerdictText(first.Analysis.Verdict))
                        say("  raw output: " & first.Analysis.RawOutput.Length & " chars")
                        IO.File.WriteAllText(IO.Path.Combine(SelfTestDir, "debugger-output.txt"), first.Analysis.RawOutput)
                    End If
                End If

                Dim names = {"1-crashes", "2-event-logs", "3-timeline"}
                For i As Integer = 0 To 2
                    _nav.SelectedIndex = i
                    Await Task.Delay(1500)
                    Snap(Me, IO.Path.Combine(SelfTestDir, names(i) & ".png"))
                    ' the lower part of the detail panes
                    If i = 0 Then
                        _crashes.ScrollDetailToEnd()
                        Await Task.Delay(800)
                        Snap(Me, IO.Path.Combine(SelfTestDir, "1b-crash-details.png"))
                    ElseIf i = 1 Then
                        _events.ScrollDetailToEnd()
                        Await Task.Delay(800)
                        Snap(Me, IO.Path.Combine(SelfTestDir, "2b-event-details.png"))
                    End If
                Next

                ' the search box: a word from the test crash, a word from the test events, and one that matches nothing
                For Each q In {"powershell", "disk", "zzznotfound"}
                    _search.Text = q
                    ApplySearch()
                    say("search '" & q & "': " & _crashes.MatchCount & " crash(es), " & _events.MatchCount & " event kind(s)")
                Next
                _search.Text = "powershell"
                ApplySearch()
                _nav.SelectedIndex = 0
                Await Task.Delay(1200)
                Snap(Me, IO.Path.Combine(SelfTestDir, "4-search-crashes.png"))
                _search.Text = "disk"
                ApplySearch()
                _nav.SelectedIndex = 1
                Await Task.Delay(1200)
                Snap(Me, IO.Path.Combine(SelfTestDir, "4b-search-events.png"))
                _search.Text = "zzznotfound"
                ApplySearch()
                _nav.SelectedIndex = 0
                Await Task.Delay(800)
                Snap(Me, IO.Path.Combine(SelfTestDir, "4c-search-nothing.png"))
                _search.Text = ""
                ApplySearch()
                _nav.SelectedIndex = 0

                If first IsNot Nothing Then
                    Using dlg As New AiDialog(_state, first, Function() _crashes.EventsBefore(first))
                        dlg.Show(Me)
                        Await Task.Delay(1200)
                        Snap(dlg, IO.Path.Combine(SelfTestDir, "5-ask-ai.png"))
                        dlg.Close()
                    End Using
                    Dim fnd = _state.Findings.FirstOrDefault()
                    If fnd IsNot Nothing Then
                        Using dlg2 As New AiDialog(_state, fnd, Function() _events.EventsAround(fnd))
                            dlg2.Show(Me)
                            Await Task.Delay(1200)
                            Snap(dlg2, IO.Path.Combine(SelfTestDir, "6-event-ask-ai.png"))
                            dlg2.Close()
                        End Using
                        say("dumps for '" & fnd.Title & "': " & Timeline.DumpsFor(fnd, _state.Dumps).Count)
                    End If
                    Dim d = first
                    Dim zip As String = IO.Path.Combine(SelfTestDir, "ai-package.zip")
                    Dim pkg = Await Task.Run(Function() AiPackager.Build(d, False, True, _crashes.EventsBefore(d), _state.Findings, _state.SystemInfo, zip))
                    say("AI package: " & New IO.FileInfo(zip).Length & " bytes")
                End If

                Dim reasons As List(Of String) = Nothing
                Dim v = _state.Overall(reasons)
                IO.File.WriteAllText(IO.Path.Combine(SelfTestDir, "report.html"),
                                     HtmlReport.Build(Updater.CurrentVersion().ToString(), _state.SystemInfo, _state.Dumps, _state.Findings, v, reasons))
                say("overall: " & Explainer.VerdictText(v) & " - " & String.Join(" | ", reasons))
                say("done")
            Catch ex As Exception
                say("ERROR: " & ex.ToString())
            End Try
            Try
                IO.File.WriteAllLines(IO.Path.Combine(SelfTestDir, "selftest.txt"), lines)
            Catch
            End Try
        End Function

        Private Shared Sub Snap(f As Form, path As String)
            Try
                Using bmp As New Bitmap(f.Width, f.Height)
                    f.DrawToBitmap(bmp, New Rectangle(0, 0, f.Width, f.Height))
                    bmp.Save(path, Imaging.ImageFormat.Png)
                End Using
            Catch ex As Exception
                Log.Write("Screenshot failed", ex)
            End Try
        End Sub

        ' ---------------- report ----------------

        Private Async Sub ExportReport(sender As Object, e As EventArgs)
            Using sfd As New SaveFileDialog With {.Filter = "Web page (*.html)|*.html", .Title = "Export a CrashScope report",
                                                   .FileName = "CrashScope report " & DateTime.Now.ToString("yyyy-MM-dd") & ".html",
                                                   .InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)}
                If sfd.ShowDialog(Me) <> DialogResult.OK Then Return
                Try
                    If _state.SystemInfo = "" Then Await _state.LoadSystemInfoAsync()
                    Dim reasons As List(Of String) = Nothing
                    Dim v = _state.Overall(reasons)
                    Dim html As String = HtmlReport.Build(Updater.CurrentVersion().ToString(), _state.SystemInfo, _state.Dumps, _state.Findings, v, reasons)
                    File.WriteAllText(sfd.FileName, html, New System.Text.UTF8Encoding(False))
                    SetStatus("Report saved: " & sfd.FileName)
                    System.Diagnostics.Process.Start(New System.Diagnostics.ProcessStartInfo(sfd.FileName) With {.UseShellExecute = True})
                Catch ex As Exception
                    Log.Write("Export failed", ex)
                    MessageBox.Show(Me, "The report could not be saved: " & ex.Message, "CrashScope", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                End Try
            End Using
        End Sub

        ' ---------------- updates ----------------

        Private Async Function CheckUpdatesAsync(manual As Boolean) As Task
            Try
                If manual Then SetStatus("Checking for updates...")
                Dim info = Await Updater.GetLatestAsync()
                If info IsNot Nothing AndAlso UpdateLogic.IsNewer(info.Version, Updater.CurrentVersion()) Then
                    _update = info
                    _bannerText.Text = "CrashScope " & info.Version.ToString() & " is available (you have " & Updater.CurrentVersion().ToString() & ")."
                    _banner.Visible = True
                    If manual Then SetStatus("An update is available")
                ElseIf manual Then
                    SetStatus("CrashScope is up to date")
                    MessageBox.Show(Me, "You have the newest version (" & Updater.CurrentVersion().ToString() & ").", "CrashScope", MessageBoxButtons.OK, MessageBoxIcon.Information)
                End If
            Catch ex As Exception
                Log.Write("Update check failed", ex)
                If manual Then
                    SetStatus("Update check failed")
                    MessageBox.Show(Me, "Could not check for updates: " & ex.Message, "CrashScope", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                End If
            End Try
        End Function

        Private Async Function InstallUpdateAsync() As Task
            If _update Is Nothing Then Return
            Try
                SetStatus("Downloading the update...")
                Dim exe As String = Await Updater.DownloadAsync(_update, Sub(p) SetStatus("Downloading the update... " & p & "%"))
                If MessageBox.Show(Me, "The update is downloaded and checked. CrashScope will close and start again.", "CrashScope",
                                   MessageBoxButtons.OKCancel, MessageBoxIcon.Information) <> DialogResult.OK Then Return
                Updater.ApplyAndRestart(exe)
                Close()
            Catch ex As Exception
                Log.Write("Update failed", ex)
                SetStatus("Update failed")
                If MessageBox.Show(Me, "The update could not be installed: " & ex.Message & vbCrLf & vbCrLf & "Open the releases page to download it yourself?",
                                   "CrashScope", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) = DialogResult.Yes Then FixRunner.OpenUrl(Updater.ReleasesPage)
            End Try
        End Function

        Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
            Try
                _crashes.CancelWork()
            Catch
            End Try
            MyBase.OnFormClosing(e)
        End Sub
    End Class
End Namespace
