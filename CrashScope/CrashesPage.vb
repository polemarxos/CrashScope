Option Strict Off

Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

Namespace CrashScope

    ''' <summary>The Crashes page: every dump found, and for the selected one what happened, why, and what to do.</summary>
    Public Class CrashesPage
        Inherits UserControl

        Private ReadOnly _state As AppState
        Private ReadOnly _list As BufferedListView
        Private ReadOnly _detail As FlowLayoutPanel
        Private ReadOnly _overallBox As FlowLayoutPanel
        Private ReadOnly _lblCount As Label
        Private ReadOnly _btnAnalyzeAll As Button
        Private ReadOnly _paras As New List(Of Label)
        Private ReadOnly _before As New Dictionary(Of String, List(Of LogEvent))(StringComparer.OrdinalIgnoreCase)
        Private _output As TextBox
        Private _evList As ListView
        Private _evText As TextBox
        Private _progress As Label
        Private _current As DumpFile
        Private _busy As Boolean
        Private _cts As CancellationTokenSource
        Private ReadOnly _tip As New ToolTip()

        ''' <summary>Self-test mode: no questions or message boxes; problems go to the log instead.</summary>
        Public Property Unattended As Boolean

        Private Function Ask(text As String, buttons As MessageBoxButtons, icon As MessageBoxIcon) As DialogResult
            If Unattended Then
                Log.Write("(self-test, answered yes) " & text.Replace(vbCrLf, " "))
                Return If(buttons = MessageBoxButtons.YesNo, DialogResult.Yes, DialogResult.OK)
            End If
            Return MessageBox.Show(FindForm(), text, "CrashScope", buttons, icon)
        End Function

        Private Sub Tell(text As String, icon As MessageBoxIcon)
            If Unattended Then
                Log.Write("(self-test) " & text.Replace(vbCrLf, " "))
                Return
            End If
            MessageBox.Show(FindForm(), text, "CrashScope", MessageBoxButtons.OK, icon)
        End Sub

        ''' <summary>For the self-test: analyze one dump and say whether it worked.</summary>
        Public Function AnalyzeForTestAsync(d As DumpFile) As Task(Of Boolean)
            Return AnalyzeAsync(d, True)
        End Function

        Public Sub New(state As AppState)
            _state = state
            Dock = DockStyle.Fill
            BackColor = UiTheme.PageBg

            Dim tb = Ui.Toolbar()
            Dim bRefresh = Ui.Btn("Refresh", ButtonKind.Neutral)
            Dim bOpen = Ui.Btn("Open dump file...", ButtonKind.Neutral)
            _btnAnalyzeAll = Ui.Btn("Analyze all", ButtonKind.Primary)
            Dim bOlder = Ui.Btn("Tick older than 30 days", ButtonKind.Neutral)
            Dim bDelete = Ui.Btn("Delete ticked...", ButtonKind.DangerOutline)
            _lblCount = Ui.Lbl("", Ui.FontBody, "muted")
            _lblCount.Margin = Ui.DpxPad(8, 8, 0, 0)
            tb.Controls.AddRange({bRefresh, bOpen, _btnAnalyzeAll, bOlder, bDelete, _lblCount})
            AddHandler bRefresh.Click, Async Sub() Await RefreshAsync()
            AddHandler bOpen.Click, AddressOf OpenDump
            AddHandler _btnAnalyzeAll.Click, Async Sub() Await AnalyzeAllAsync()
            AddHandler bOlder.Click, AddressOf TickOlder
            AddHandler bDelete.Click, AddressOf DeleteTicked

            _overallBox = New FlowLayoutPanel With {.Dock = DockStyle.Top, .Height = Ui.Dpx(46), .Padding = Ui.DpxPad(14, 8, 14, 4), .WrapContents = False, .Tag = "card"}

            _list = Ui.List("When|150", "What happened|290", "Blamed file|150", "Type|110", "Size|75")
            _list.CheckBoxes = True
            AddHandler _list.SelectedIndexChanged, AddressOf OnSelect

            _detail = Ui.Stack()
            AddHandler _detail.Resize, Sub() FitParas()

            Dim split = Ui.Split()
            split.Panel1.Controls.Add(_list)
            split.Panel2.Controls.Add(_detail)
            AddHandler Me.Load, Sub()
                                    Try
                                        split.SplitterDistance = CInt(Width * 0.52)
                                    Catch
                                    End Try
                                End Sub

            Controls.Add(split)
            Controls.Add(_overallBox)
            Controls.Add(tb)

            AddHandler _state.DumpsChanged, Sub() FillList()
            AddHandler _state.EventsChanged, Sub() UpdateOverall()
            ShowEmpty("Looking for crash dumps...")
        End Sub

        ' ---------------- list ----------------

        Private _query As String = ""

        ''' <summary>Shows only the crashes that match the search box (empty = all).</summary>
        Public Sub SetSearch(query As String)
            _query = If(query, "").Trim()
            FillList()
        End Sub

        Public ReadOnly Property MatchCount As Integer
            Get
                Return _state.Dumps.Where(Function(d) Search.Matches(d, _query)).Count()
            End Get
        End Property

        Private Sub FillList()
            Dim keep As String = If(_current IsNot Nothing, _current.Path, "")
            Dim shown = _state.Dumps.Where(Function(d) Search.Matches(d, _query)).ToList()
            _list.BeginUpdate()
            _list.Items.Clear()
            For Each d In shown
                _list.Items.Add(MakeRow(d))
            Next
            _list.EndUpdate()
            Dim n As Integer = _state.Dumps.Count
            UpdateCount()
            UpdateOverall()
            If n > 0 AndAlso shown.Count = 0 Then
                ShowEmpty("No crash matches """ & _query & """." & vbCrLf & vbCrLf &
                          "The search looks in everything about a crash: the program, the blamed file, the error, the explanation and the debugger's output. Every word you type must appear.")
                Return
            End If
            If n = 0 Then
                ShowEmpty("No crash dumps were found." & vbCrLf & vbCrLf &
                          "Windows only keeps dumps when 'Write debugging information' is on (System > About > Advanced system settings > Startup and Recovery). " &
                          "If the PC restarted without a blue screen, look at the Event logs page.")
                Return
            End If
            Dim sel As ListViewItem = Nothing
            For Each it As ListViewItem In _list.Items
                If DirectCast(it.Tag, DumpFile).Path.Equals(keep, StringComparison.OrdinalIgnoreCase) Then sel = it
            Next
            If sel Is Nothing Then sel = _list.Items(0)
            sel.Selected = True
            sel.EnsureVisible()
        End Sub

        Private Function MakeRow(d As DumpFile) As ListViewItem
            Dim a = d.Analysis
            Dim what As String = If(a IsNot Nothing AndAlso a.Title <> "", a.Title, d.KindText)
            Dim blamed As String = If(a IsNot Nothing, a.Culprit, "")
            If blamed = "" AndAlso d.Kind = DumpKind.LiveKernel Then blamed = d.Hint
            Dim it As New ListViewItem({d.Created.ToString("yyyy-MM-dd HH:mm"), what, blamed, d.ShortKind, Fmt.Bytes(d.Size)}) With {.Tag = d, .UseItemStyleForSubItems = False}
            ' blue screens get a red type column
            If d.Kind = DumpKind.KernelMini OrElse d.Kind = DumpKind.KernelFull Then it.SubItems(3).ForeColor = UiTheme.Red
            Return it
        End Function

        Private Sub UpdateRow(d As DumpFile)
            For Each it As ListViewItem In _list.Items
                If it.Tag Is d Then
                    Dim fresh = MakeRow(d)
                    For i As Integer = 0 To fresh.SubItems.Count - 1
                        it.SubItems(i).Text = fresh.SubItems(i).Text
                    Next
                End If
            Next
        End Sub

        Private Sub UpdateCount()
            Dim n As Integer = _state.Dumps.Count
            Dim notAnalyzed As Integer = _state.Dumps.Where(Function(d) d.Analysis Is Nothing OrElse d.Analysis.RawOutput = "").Count()
            _lblCount.Text = If(n = 0, "No crash dumps found", n & " dump(s)" & If(notAnalyzed > 0, ", " & notAnalyzed & " not analyzed yet", ", all analyzed"))
            If _query <> "" AndAlso n > 0 Then _lblCount.Text = MatchCount & " of " & n & " dump(s) match """ & _query & """"
        End Sub

        Private Sub UpdateOverall()
            Ui.ClearPanel(_overallBox)
            If Not _state.DumpsLoaded Then Return
            Dim reasons As List(Of String) = Nothing
            Dim v = _state.Overall(reasons)
            _overallBox.Controls.Add(Ui.Lbl("Overall:", Ui.FontBold))
            _overallBox.Controls(0).Margin = Ui.DpxPad(0, 6, 8, 0)
            Dim pill = Ui.Pill(Explainer.VerdictText(v), Ui.VerdictColor(v))
            pill.Margin = Ui.DpxPad(0, 2, 10, 0)
            _overallBox.Controls.Add(pill)
            Dim text As String = String.Join("  " & ChrW(&H2022) & "  ", reasons)
            If Not _state.EventsLoaded Then text &= "  (still reading the event logs...)"
            Dim l = Ui.Lbl(text, Ui.FontBody, "muted")
            l.Margin = Ui.DpxPad(0, 6, 0, 0)
            l.AutoEllipsis = True
            l.AutoSize = False
            l.Width = Math.Max(200, _overallBox.ClientSize.Width - 360)
            l.Height = Ui.Dpx(22)
            _overallBox.Controls.Add(l)
            _tip.SetToolTip(l, String.Join(vbCrLf, reasons))
            UiTheme.Apply(_overallBox)
        End Sub

        Public Async Function RefreshAsync() As Task
            Ui.Status(Me, "Looking for crash dumps...")
            Await _state.LoadDumpsAsync()
            Ui.Status(Me, _state.Dumps.Count & " crash dump(s) found")
        End Function

        ''' <summary>Shows a dump and analyzes it when asked (from the Event logs page).</summary>
        Public Async Function OpenDumpAsync(path As String, analyze As Boolean) As Task
            SelectDump(path)
            Dim d = _state.Dumps.FirstOrDefault(Function(x) x.Path.Equals(path, StringComparison.OrdinalIgnoreCase))
            If d IsNot Nothing AndAlso analyze Then Await AnalyzeAsync(d, True)
        End Function

        Public Sub SelectDump(path As String)
            For Each it As ListViewItem In _list.Items
                If DirectCast(it.Tag, DumpFile).Path.Equals(path, StringComparison.OrdinalIgnoreCase) Then
                    _list.SelectedItems.Clear()
                    it.Selected = True
                    it.EnsureVisible()
                    _list.Focus()
                End If
            Next
        End Sub

        Private Sub OnSelect(sender As Object, e As EventArgs)
            If _list.SelectedItems.Count = 0 Then Return
            Dim d = DirectCast(_list.SelectedItems(0).Tag, DumpFile)
            If d Is _current AndAlso _detail.Controls.Count > 0 Then Return
            ShowDetail(d)
        End Sub

        ' ---------------- detail ----------------

        Private Sub ShowEmpty(text As String)
            _current = Nothing
            _detail.SuspendLayout()
            Ui.ClearPanel(_detail)
            _paras.Clear()
            _output = Nothing
            _evList = Nothing
            _evText = Nothing
            AddPara(text, Ui.FontBody, "muted")
            _detail.ResumeLayout()
            UiTheme.Apply(_detail)
        End Sub

        Private Function AddPara(text As String, Optional font As Font = Nothing, Optional role As String = Nothing) As Label
            Dim l = Ui.Para(text, ParaWidth(), font, role)
            _paras.Add(l)
            _detail.Controls.Add(l)
            Return l
        End Function

        Private Function ParaWidth() As Integer
            Return Math.Max(200, _detail.ClientSize.Width - _detail.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 6)
        End Function

        Private Sub FitParas()
            Dim w = ParaWidth()
            For Each l In _paras
                l.MaximumSize = New Size(w, Ui.Dpx(0))
            Next
            If _output IsNot Nothing Then _output.Width = w
            If _evList IsNot Nothing Then _evList.Width = w
            If _evText IsNot Nothing Then _evText.Width = w
        End Sub

        Private Sub Section(title As String)
            Dim l = Ui.Lbl(title, Ui.FontSection)
            l.Margin = Ui.DpxPad(0, 12, 0, 4)
            _detail.Controls.Add(l)
        End Sub

        Private Sub ShowDetail(d As DumpFile)
            _current = d
            Dim a = d.Analysis
            _detail.SuspendLayout()
            Ui.ClearPanel(_detail)
            _paras.Clear()
            _output = Nothing

            AddPara(If(a.Title <> "", a.Title, d.KindText), Ui.FontTitle)
            AddPara(d.KindText & "  " & ChrW(&H2022) & "  " & d.Created.ToString("dddd yyyy-MM-dd HH:mm") & "  " & ChrW(&H2022) & "  " & Fmt.Bytes(d.Size), Ui.FontBody, "muted")
            _detail.Controls.Add(Ui.Pill(Explainer.VerdictText(a.Verdict), Ui.VerdictColor(a.Verdict)))

            If a.Summary <> "" Then AddPara(a.Summary, Ui.FontBold)

            ' facts
            Dim facts As New List(Of String)
            If a.HasBugCheck Then facts.Add("Stop code: " & a.BugCheckName & " (" & BugCheckDb.Hex(a.BugCheckCode) & ")")
            If a.ExceptionCode <> 0UI Then facts.Add("Error: " & a.ExceptionName & " (" & BugCheckDb.Hex(a.ExceptionCode) & ")")
            If a.ProcessName <> "" Then facts.Add("Program: " & a.ProcessName)
            If a.ProcessPath <> "" Then facts.Add("Program path: " & a.ProcessPath)
            If a.Culprit <> "" Then facts.Add("Blamed file: " & a.Culprit & If(a.DriverDescription <> "", " - " & a.DriverDescription & " (" & a.DriverVendor & ")", ""))
            If a.ModulePath <> "" AndAlso Not a.ModulePath.Equals(a.ProcessPath, StringComparison.OrdinalIgnoreCase) Then facts.Add("Blamed file path: " & a.ModulePath)
            If a.FailureBucket <> "" Then facts.Add("Failure bucket: " & a.FailureBucket)
            facts.Add("File: " & d.Path)
            AddPara(String.Join(vbCrLf, facts), Ui.FontBody)

            Dim actions As New FlowLayoutPanel With {.AutoSize = True, .WrapContents = True, .Margin = Ui.DpxPad(0, 6, 0, 4), .Tag = "card"}
            Dim analyzed As Boolean = a.RawOutput <> ""
            Dim bAnalyze = Ui.Btn(If(analyzed, "Analyze again", "Analyze with the debugger"), If(analyzed, ButtonKind.Neutral, ButtonKind.Primary))
            Dim bAi = Ui.Btn("Ask AI...", ButtonKind.Success)
            Dim bShow = Ui.Btn("Show in folder", ButtonKind.Neutral)
            actions.Controls.AddRange({bAnalyze, bAi, bShow})
            AddHandler bAnalyze.Click, Async Sub() Await AnalyzeAsync(d, True)
            AddHandler bAi.Click, Sub() OpenAi(d)
            AddHandler bShow.Click, Sub() FixRunner.ShowInExplorer(d.Path)
            _detail.Controls.Add(actions)
            If Not analyzed Then
                AddPara(If(d.IsKernel,
                           "Only the dump header was read so far. The debugger finds the driver that caused the crash (the first time it downloads Microsoft's debugger and symbols into the tools folder).",
                           "Only the dump header was read so far. The debugger shows exactly where the program crashed."), Ui.FontSmall, "muted")
            End If
            _progress = Ui.Lbl("", Ui.FontBold)
            _progress.Visible = False
            _detail.Controls.Add(_progress)

            Section("What happened")
            AddPara(If(a.Explanation <> "", a.Explanation, "No explanation available yet."))

            If a.VerdictReasons.Count > 0 Then
                Section("Hardware or software?")
                AddPara(String.Join(vbCrLf, a.VerdictReasons.Select(Function(r) ChrW(&H2022) & " " & r)))
            End If

            Section("What to do")
            Dim n As Integer = 1
            AddPara(String.Join(vbCrLf & vbCrLf, a.Steps.Select(Function(s)
                                                                   Dim t = n & ". " & s
                                                                   n += 1
                                                                   Return t
                                                               End Function)))
            If a.Fixes.Count > 0 Then
                Dim fixes As New FlowLayoutPanel With {.AutoSize = True, .WrapContents = True, .Margin = Ui.DpxPad(0, 4, 0, 4), .Tag = "card",
                                                       .MaximumSize = New Size(ParaWidth(), Ui.Dpx(0))}
                For Each fx In a.Fixes
                    Dim b = Ui.Btn(fx.Label, ButtonKind.Neutral)
                    b.Margin = Ui.DpxPad(0, 0, 8, 8)
                    Dim f = fx
                    AddHandler b.Click, Sub() FixRunner.Run(FindForm(), f)
                    fixes.Controls.Add(b)
                Next
                _detail.Controls.Add(fixes)
            End If

            Section("Events in the " & _state.Settings.MinutesBeforeCrash & " minutes before the crash")
            Dim evList = Ui.List("Time|80", "Level|70", "Source|190", "Event|420")
            evList.Dock = DockStyle.None
            evList.Size = New Size(ParaWidth(), Ui.Dpx(180))
            evList.Margin = Ui.DpxPad(0, 0, 0, 6)
            _detail.Controls.Add(evList)
            Dim evText As New TextBox With {.Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical, .Font = Ui.FontSmall,
                                            .Size = New Size(ParaWidth(), Ui.Dpx(70)), .BorderStyle = BorderStyle.FixedSingle}
            _detail.Controls.Add(evText)
            AddHandler evList.SelectedIndexChanged, Sub()
                                                        If evList.SelectedItems.Count > 0 Then evText.Text = DirectCast(evList.SelectedItems(0).Tag, LogEvent).Message
                                                    End Sub
            _evList = evList
            _evText = evText
            LoadBefore(d, evList)

            If analyzed Then
                Section("Debugger output")
                _output = New TextBox With {.Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Both, .WordWrap = False, .Font = Ui.FontMono,
                                            .Size = New Size(ParaWidth(), Ui.Dpx(260)), .Text = AnalysisFirst(a.RawOutput).Replace(vbLf, vbCrLf).Replace(vbCr & vbCrLf, vbCrLf),
                                            .BorderStyle = BorderStyle.FixedSingle}
                _detail.Controls.Add(_output)
            End If

            _detail.ResumeLayout()
            UiTheme.Apply(_detail)
            _detail.AutoScrollPosition = New Point(0, 0)
        End Sub

        ''' <summary>The analysis part of the debugger output first, its start-up messages after it.</summary>
        Private Shared Function AnalysisFirst(raw As String) As String
            Dim at As Integer = raw.IndexOf("Bugcheck Analysis", StringComparison.Ordinal)
            If at < 0 Then at = raw.IndexOf("Exception Analysis", StringComparison.Ordinal)
            If at <= 0 Then Return raw
            ' back to the start of the line of stars above the title
            Dim lineStart As Integer = raw.LastIndexOf(vbLf, at)
            If lineStart > 0 Then
                Dim prev As Integer = raw.LastIndexOf(vbLf, lineStart - 1)
                If prev >= 0 AndAlso raw.Substring(prev + 1, Math.Min(5, lineStart - prev - 1)).StartsWith("*") Then lineStart = prev
            End If
            If lineStart < 0 Then lineStart = 0
            Return raw.Substring(lineStart).TrimStart(ChrW(10), ChrW(13)) & vbLf & vbLf &
                   "===== Debugger start-up messages =====" & vbLf & raw.Substring(0, lineStart)
        End Function

        Private Async Sub LoadBefore(d As DumpFile, target As ListView)
            Dim evs As List(Of LogEvent) = Nothing
            If Not _before.TryGetValue(d.Path, evs) Then
                target.Items.Add(New ListViewItem({"", "", "Reading the event logs...", ""}))
                Dim mins As Integer = _state.Settings.MinutesBeforeCrash
                evs = Await Task.Run(Function() EventReader.ReadBetween(d.Created.AddMinutes(-mins), d.Created.AddMinutes(1), CancellationToken.None))
                _before(d.Path) = evs
            End If
            If target.IsDisposed Then Return
            target.BeginUpdate()
            target.Items.Clear()
            For Each e In evs
                Dim it As New ListViewItem({e.Time.ToString("HH:mm:ss"), e.LevelText, e.Provider & " " & e.EventId, Timeline.FirstLine(e.Message)}) With {.Tag = e}
                If e.Level <= 2 Then it.ForeColor = UiTheme.Red
                target.Items.Add(it)
            Next
            If evs.Count = 0 Then target.Items.Add(New ListViewItem({"", "", "No warnings or errors in that time.", ""}))
            target.EndUpdate()
            If evs.Count > 0 Then target.Items(0).Selected = True
        End Sub

        Public Function EventsBefore(d As DumpFile) As List(Of LogEvent)
            Dim evs As List(Of LogEvent) = Nothing
            If _before.TryGetValue(d.Path, evs) Then Return evs
            Dim mins As Integer = _state.Settings.MinutesBeforeCrash
            evs = EventReader.ReadBetween(d.Created.AddMinutes(-mins), d.Created.AddMinutes(1), CancellationToken.None)
            _before(d.Path) = evs
            Return evs
        End Function

        ' ---------------- analysis ----------------

        Private Async Function EnsureDebuggerAsync() As Task(Of String)
            Dim cdb As String = DebuggerTool.FindCdb()
            If cdb <> "" Then Return cdb
            If Ask("To analyze dumps, CrashScope needs Microsoft's debugger (cdb.exe from WinDbg)." & vbCrLf & vbCrLf &
                   "It is downloaded once from Microsoft (about 150 MB on disk) into:" & vbCrLf & DebuggerTool.DebuggerFolder() & vbCrLf & vbCrLf &
                   "Nothing is installed in Windows. Download it now?", MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then
                Return ""
            End If
            Try
                ShowProgress("Getting the debugger...")
                Dim form = FindForm()
                cdb = Await Task.Run(Function() DebuggerTool.DownloadAsync(
                    Sub(text, pct) form.BeginInvoke(Sub()
                                                        ShowProgress(text)
                                                        Ui.Status(Me, text)
                                                    End Sub), CancellationToken.None))
                Ui.Status(Me, "Debugger ready")
                Return cdb
            Catch ex As Exception
                Log.Write("Getting the debugger failed", ex)
                ShowProgress("")
                Tell("The debugger could not be downloaded: " & ex.Message & vbCrLf & vbCrLf &
                     "You can also install WinDbg from the Microsoft Store or 'Debugging Tools for Windows' from the Windows SDK; CrashScope will use it.",
                     MessageBoxIcon.Warning)
                Return ""
            End Try
        End Function

        Private Sub ShowProgress(text As String)
            If _progress Is Nothing OrElse _progress.IsDisposed Then Return
            _progress.Text = text
            _progress.Visible = text <> ""
        End Sub

        Private Async Function AnalyzeAsync(d As DumpFile, showResult As Boolean) As Task(Of Boolean)
            If _busy Then
                Tell("An analysis is already running.", MessageBoxIcon.Information)
                Return False
            End If
            _busy = True
            Try
                Dim cdb As String = Await EnsureDebuggerAsync()
                If cdb = "" Then Return False
                _cts = New CancellationTokenSource()
                Dim form = FindForm()
                Dim lines As Integer = 0
                Dim msg As String = "Analyzing " & d.FileName & If(d.IsKernel, " (the first analysis downloads symbols and can take a few minutes)...", "...")
                ShowProgress(msg)
                Ui.Status(Me, msg)
                Dim text As String = Await Task.Run(Function() CdbRunner.AnalyzeAsync(d, cdb,
                    Sub(line)
                        lines += 1
                        If lines Mod 25 = 0 Then form.BeginInvoke(Sub() ShowProgress(msg & "  (" & lines & " lines)"))
                    End Sub, _cts.Token))

                Dim a = CdbParser.Parse(text)
                ' keep what the header already told us if the debugger output lacks it
                Dim header As CrashAnalysis = Nothing
                Try
                    header = DumpHeader.ToAnalysis(DumpHeader.Read(d.Path))
                Catch
                End Try
                CdbParser.MergeHeader(a, header, d.IsKernel, d.Hint)
                d.Analysis = a
                Explainer.Explain(d, a)
                If d.Kind = DumpKind.LiveKernel AndAlso d.Hint <> "" Then a.Explanation = DumpLocations.LiveKernelReason(d.Hint) & " " & a.Explanation
                UpdateRow(d)
                UpdateCount()
                UpdateOverall()
                Ui.Status(Me, "Analyzed " & d.FileName)
                If showResult AndAlso _current Is d Then ShowDetail(d)
                Return True
            Catch ex As OperationCanceledException
                Ui.Status(Me, "Analysis stopped")
                Return False
            Catch ex As Exception
                Log.Write("Analysis failed for " & d.Path, ex)
                ShowProgress("")
                Tell("The analysis failed: " & ex.Message, MessageBoxIcon.Warning)
                Return False
            Finally
                _busy = False
                ShowProgress("")
            End Try
        End Function

        Private Async Function AnalyzeAllAsync() As Task
            Dim todo = _state.Dumps.Where(Function(d) d.Analysis Is Nothing OrElse d.Analysis.RawOutput = "").ToList()
            If todo.Count = 0 Then
                MessageBox.Show(FindForm(), "All dumps are analyzed already.", "CrashScope", MessageBoxButtons.OK, MessageBoxIcon.Information)
                Return
            End If
            Dim big = todo.Where(Function(d) d.Kind = DumpKind.KernelFull).ToList()
            If big.Count > 0 AndAlso MessageBox.Show(FindForm(), "This includes the full memory dump (" & Fmt.Bytes(big(0).Size) & "), which takes longer. Analyze everything?",
                                                     "CrashScope", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) <> DialogResult.OK Then
                todo = todo.Except(big).ToList()
            End If
            _btnAnalyzeAll.Enabled = False
            Try
                Dim i As Integer = 0
                For Each d In todo
                    i += 1
                    Ui.Status(Me, "Analyzing " & i & " of " & todo.Count & "...")
                    If _current IsNot d Then SelectDump(d.Path)
                    If Not Await AnalyzeAsync(d, True) Then Exit For
                Next
                UpdateCount()
            Finally
                _btnAnalyzeAll.Enabled = True
            End Try
        End Function

        ''' <summary>For the self-test: show the bottom of the detail pane.</summary>
        Public Sub ScrollDetailToEnd()
            If _detail.Controls.Count > 0 Then _detail.ScrollControlIntoView(_detail.Controls(_detail.Controls.Count - 1))
        End Sub

        Public Sub CancelWork()
            Try
                If _cts IsNot Nothing Then _cts.Cancel()
            Catch
            End Try
        End Sub

        ' ---------------- AI, open, delete ----------------

        Private Sub OpenAi(d As DumpFile)
            Using dlg As New AiDialog(_state, d, Function() EventsBefore(d))
                dlg.ShowDialog(FindForm())
            End Using
        End Sub

        Private Sub OpenDump(sender As Object, e As EventArgs)
            Using ofd As New OpenFileDialog With {.Filter = "Crash dumps (*.dmp;*.mdmp;*.hdmp)|*.dmp;*.mdmp;*.hdmp|All files (*.*)|*.*", .Title = "Open a crash dump"}
                If ofd.ShowDialog(FindForm()) <> DialogResult.OK Then Return
                Dim d = DumpScanner.Load(ofd.FileName)
                If d Is Nothing Then
                    MessageBox.Show(FindForm(), "This file could not be read as a crash dump.", "CrashScope", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                    Return
                End If
                Dim existing = _state.Dumps.FirstOrDefault(Function(x) x.Path.Equals(d.Path, StringComparison.OrdinalIgnoreCase))
                If existing Is Nothing Then
                    _state.Dumps.Insert(0, d)
                    _state.NotifyDumpsChanged()
                End If
                SelectDump(d.Path)
            End Using
        End Sub

        Private Sub TickOlder(sender As Object, e As EventArgs)
            Dim limit As DateTime = DateTime.Now.AddDays(-30)
            For Each it As ListViewItem In _list.Items
                it.Checked = DirectCast(it.Tag, DumpFile).Created < limit
            Next
        End Sub

        Private Sub DeleteTicked(sender As Object, e As EventArgs)
            Dim ticked = _list.CheckedItems.Cast(Of ListViewItem)().Select(Function(it) DirectCast(it.Tag, DumpFile)).ToList()
            If ticked.Count = 0 Then
                MessageBox.Show(FindForm(), "Tick the dumps you want to delete first (the boxes in front of the rows).", "CrashScope", MessageBoxButtons.OK, MessageBoxIcon.Information)
                Return
            End If
            Dim total As Long = ticked.Sum(Function(x) x.Size)
            If MessageBox.Show(FindForm(), "Move " & ticked.Count & " dump file(s) (" & Fmt.Bytes(total) & ") to the Recycle Bin?" & vbCrLf & vbCrLf &
                               "You can restore them from the Recycle Bin. Once they are gone, these crashes can't be analyzed anymore.",
                               "CrashScope", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) <> DialogResult.OK Then Return
            Dim failed As New List(Of String)
            For Each d In ticked
                Try
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(d.Path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                                                                       Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin)
                    CdbRunner.ForgetCache(d)
                    _state.Dumps.Remove(d)
                Catch ex As Exception
                    Log.Write("Could not delete " & d.Path, ex)
                    failed.Add(d.FileName & ": " & ex.Message)
                End Try
            Next
            If _current IsNot Nothing AndAlso Not _state.Dumps.Contains(_current) Then _current = Nothing
            _state.NotifyDumpsChanged()
            If failed.Count > 0 Then
                MessageBox.Show(FindForm(), "Some files could not be deleted:" & vbCrLf & vbCrLf & String.Join(vbCrLf, failed), "CrashScope", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Else
                Ui.Status(Me, ticked.Count & " dump file(s) moved to the Recycle Bin")
            End If
        End Sub
    End Class
End Namespace
