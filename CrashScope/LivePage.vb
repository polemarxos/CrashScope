Option Strict Off

Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Windows.Forms

Namespace CrashScope

    ''' <summary>The Live activity page: which program reads and writes which file right now, like Resource Monitor's Disk tab.</summary>
    Public Class LivePage
        Inherits UserControl

        Private ReadOnly _state As AppState
        Private ReadOnly _agg As New IoAggregator()
        Private ReadOnly _monitor As DiskMonitor
        Private ReadOnly _list As BufferedListView
        Private ReadOnly _btnStart As Button
        Private ReadOnly _btnPause As Button
        Private ReadOnly _btnRecord As Button
        Private ReadOnly _mode As ComboBox
        Private ReadOnly _group As CheckBox
        Private ReadOnly _hideMs As CheckBox
        Private ReadOnly _menu As New ContextMenuStrip()
        Private ReadOnly _filter As TextBox
        Private ReadOnly _lbl As Label
        Private ReadOnly _timer As New Timer With {.Interval = 1000}
        Private _rows As New List(Of IoRow)
        Private _paused As Boolean
        Private _sortCol As Integer = 4
        Private _sortAsc As Boolean = False
        Private _rec As StreamWriter
        Private _recPath As String = ""
        Private _recLines As Long
        Private _lastEvents As Long

        Private Const RedLimit As Double = 10.0 * 1024 * 1024     ' writing more than 10 MB/s
        Private Const AmberLimit As Double = 1.0 * 1024 * 1024    ' writing more than 1 MB/s

        Public Sub New(state As AppState)
            _state = state
            _monitor = New DiskMonitor(_agg)
            Dock = DockStyle.Fill
            BackColor = UiTheme.PageBg

            Dim tb = Ui.Toolbar()
            _btnStart = Ui.Btn("Start", ButtonKind.Success, 80)
            _mode = New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = Ui.Dpx(235), .Font = Ui.FontBody, .Margin = Ui.DpxPad(0, 3, 10, 0)}
            _mode.Items.AddRange({"Disk activity (like Resource Monitor)", "All file reads and writes (also cached)"})
            _mode.SelectedIndex = Math.Max(0, Math.Min(1, _state.Settings.LiveMode))
            _group = New CheckBox With {.Text = "Group by program", .AutoSize = True, .Font = Ui.FontBody, .Margin = Ui.DpxPad(0, 7, 12, 0),
                                        .Checked = _state.Settings.LiveByProcess}
            Dim lf = Ui.Lbl("Filter", Ui.FontBody)
            lf.Margin = Ui.DpxPad(0, 7, 6, 0)
            _filter = New TextBox With {.Width = Ui.Dpx(150), .Font = Ui.FontBody, .Margin = Ui.DpxPad(0, 4, 10, 0), .PlaceholderText = "program, file or PID"}
            _btnPause = Ui.Btn("Pause", ButtonKind.Neutral, 80)
            _btnRecord = Ui.Btn("Record...", ButtonKind.Neutral, 125)
            Dim bClear = Ui.Btn("Clear", ButtonKind.Neutral)
            tb.Controls.AddRange({_btnStart, _mode, _group, lf, _filter, _btnPause, _btnRecord, bClear})

            Dim info As New FlowLayoutPanel With {.Dock = DockStyle.Top, .Height = Ui.Dpx(30), .Padding = Ui.DpxPad(14, 4, 14, 0), .WrapContents = False, .Tag = "card"}
            _lbl = Ui.Lbl("Press Start to watch which programs read and write which files.", Ui.FontBody, "muted")
            _lbl.Margin = Ui.DpxPad(0, 2, 24, 0)
            Dim legend = Ui.Lbl("Red: writing over 10 MB/s   Amber: over 1 MB/s   Rates are the average of the last " & IoAggregator.WindowSeconds & " seconds.", Ui.FontSmall, "muted")
            legend.Margin = Ui.DpxPad(0, 4, 0, 0)
            _hideMs = New CheckBox With {.Text = "Hide Windows and Microsoft programs", .AutoSize = True, .Font = Ui.FontBody, .Margin = Ui.DpxPad(0, 1, 24, 0),
                                         .Checked = _state.Settings.LiveHideMicrosoft}
            info.Controls.AddRange({_hideMs, _lbl, legend})
            AddHandler _hideMs.CheckedChanged, Sub()
                                                   _state.Settings.LiveHideMicrosoft = _hideMs.Checked
                                                   _state.Settings.Save()
                                                   Tick()
                                               End Sub

            _list = Ui.List("Program|170", "PID|60", "File|390", "Read/s|85", "Write/s|85", "Total read|90", "Total written|95", "Response|75", "Last|70", "Publisher|170", "Program path|340")
            _list.ShowItemToolTips = True
            _list.ContextMenuStrip = _menu
            BuildMenu()
            _list.VirtualMode = True
            _list.VirtualListSize = 0
            AddHandler _list.RetrieveVirtualItem, AddressOf OnRetrieve
            AddHandler _list.ColumnClick, AddressOf OnColumnClick
            _list.SortColumn = _sortCol
            _list.SortAscending = _sortAsc

            Controls.Add(_list)
            Controls.Add(info)
            Controls.Add(tb)

            AddHandler _btnStart.Click, AddressOf ToggleStart
            AddHandler _btnPause.Click, Sub()
                                            _paused = Not _paused
                                            _btnPause.Text = If(_paused, "Resume", "Pause")
                                            If Not _paused Then Tick()
                                        End Sub
            AddHandler _btnRecord.Click, AddressOf ToggleRecord
            AddHandler bClear.Click, Sub()
                                         _agg.Clear()
                                         Tick()
                                     End Sub
            AddHandler _mode.SelectedIndexChanged, Sub()
                                                       _state.Settings.LiveMode = _mode.SelectedIndex
                                                       _state.Settings.Save()
                                                       If _monitor.IsRunning Then
                                                           _monitor.Stop()
                                                           _agg.Clear()
                                                           StartMonitor()
                                                       End If
                                                   End Sub
            AddHandler _group.CheckedChanged, Sub()
                                                  _state.Settings.LiveByProcess = _group.Checked
                                                  _state.Settings.Save()
                                                  Tick()
                                              End Sub
            AddHandler _filter.TextChanged, Sub() Tick()
            AddHandler _timer.Tick, Sub() Tick()
        End Sub

        Private Sub ToggleStart(sender As Object, e As EventArgs)
            If _monitor.IsRunning Then
                _monitor.Stop()
                _timer.Stop()
                StopRecording()
                _btnStart.Text = "Start"
                UiTheme.StyleButton(_btnStart, ButtonKind.Success)
                _lbl.Text = "Stopped."
            Else
                StartMonitor()
            End If
        End Sub

        Private Sub StartMonitor()
            If _monitor.Start(CType(_mode.SelectedIndex, DiskMonitor.Modes)) Then
                _btnStart.Text = "Stop"
                UiTheme.StyleButton(_btnStart, ButtonKind.Danger)
                _lastEvents = 0
                _timer.Start()
                _lbl.Text = "Watching..."
            Else
                MessageBox.Show(FindForm(), "Live activity could not start: " & _monitor.LastError & vbCrLf & vbCrLf &
                                "It needs administrator rights and Windows' kernel tracing. Another tracing tool may be using all kernel sessions; close it and try again.",
                                "CrashScope", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End If
        End Sub

        Private Sub Tick()
            If _rec IsNot Nothing Then
                Try
                    For Each line In _agg.TakeRecordingLines(DateTime.Now)
                        _rec.WriteLine(line)
                        _recLines += 1
                    Next
                    _rec.Flush()
                Catch ex As Exception
                    Log.Write("Writing the recording failed", ex)
                    StopRecording()
                    MessageBox.Show(FindForm(), "The recording stopped: " & ex.Message, "CrashScope", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                End Try
            End If
            If _monitor.IsRunning Then
                Dim evs As Long = _monitor.EventCount
                Dim rate As Long = evs - _lastEvents
                _lastEvents = evs
                _lbl.Text = If(_paused, "Paused (still collecting)", "Watching") & "  " & ChrW(&H2022) & "  " & rate.ToString("N0") & " operations/s  " & ChrW(&H2022) & "  " &
                            _agg.Count.ToString("N0") & " files" & If(_rec IsNot Nothing, "  " & ChrW(&H2022) & "  recording (" & _recLines.ToString("N0") & " lines)", "")
                If _monitor.LastError <> "" Then _lbl.Text = "Stopped: " & _monitor.LastError
            End If
            If _paused Then Return
            _rows = _agg.Snapshot(DateTime.UtcNow.Ticks, _group.Checked, _filter.Text)
            If _hideMs.Checked Then
                Dim progs = _monitor.Programs
                _rows = _rows.Where(Function(r) Not progs.IsMicrosoft(r.Pid, r.Process)).ToList()
            End If
            SortRows()
            _list.BeginUpdate()
            _list.VirtualListSize = _rows.Count
            _list.EndUpdate()
            _list.Invalidate()
        End Sub

        Private Sub SortRows()
            Dim key As Func(Of IoRow, IComparable)
            Select Case _sortCol
                Case 0 : key = Function(r) r.Process
                Case 1 : key = Function(r) r.Pid
                Case 2 : key = Function(r) r.File
                Case 3 : key = Function(r) r.ReadPerSec
                Case 4 : key = Function(r) r.WritePerSec + r.ReadPerSec * 0.0001
                Case 5 : key = Function(r) r.TotalRead
                Case 6 : key = Function(r) r.TotalWrite
                Case 7 : key = Function(r) r.AvgResponseMs
                Case 9 : key = Function(r) _monitor.Programs.PublisherOf(_monitor.Programs.PathOf(r.Pid))
                Case 10 : key = Function(r) _monitor.Programs.PathOf(r.Pid)
                Case Else : key = Function(r) r.LastSeen
            End Select
            _rows = If(_sortAsc, _rows.OrderBy(key).ToList(), _rows.OrderByDescending(key).ToList())
        End Sub

        Private Sub OnColumnClick(sender As Object, e As ColumnClickEventArgs)
            If e.Column = _sortCol Then
                _sortAsc = Not _sortAsc
            Else
                _sortCol = e.Column
                _sortAsc = e.Column <= 2 OrElse e.Column >= 9
            End If
            _list.SortColumn = _sortCol
            _list.SortAscending = _sortAsc
            SortRows()
            _list.Invalidate()
        End Sub

        Private Sub OnRetrieve(sender As Object, e As RetrieveVirtualItemEventArgs)
            If e.ItemIndex < 0 OrElse e.ItemIndex >= _rows.Count Then
                e.Item = New ListViewItem({"", "", "", "", "", "", "", "", "", "", ""})
                Return
            End If
            Dim r = _rows(e.ItemIndex)
            Dim path As String = _monitor.Programs.PathOf(r.Pid)
            Dim pub As String = If(r.Pid = 4 OrElse r.Pid = 0, "Windows", _monitor.Programs.PublisherOf(path))
            If pub = "" AndAlso path <> "" Then pub = "checking..."
            Dim file As String = If(_group.Checked, r.File, ProgramRules.DisplayFile(r.File))
            Dim it As New ListViewItem({ProgramRules.DisplayName(r.Process, r.Pid), r.Pid.ToString(), file, IoAggregator.FormatRate(r.ReadPerSec), IoAggregator.FormatRate(r.WritePerSec),
                                        IoAggregator.FormatBytes(r.TotalRead), IoAggregator.FormatBytes(r.TotalWrite),
                                        If(r.AvgResponseMs >= 0, r.AvgResponseMs.ToString("0.0") & " ms", ""), r.LastSeen.ToString("HH:mm:ss"),
                                        pub, If(path <> "", path, If(r.Pid = 4, "Windows kernel", "(not known - the program had already closed)"))})
            it.ToolTipText = If(path <> "", path, ProgramRules.DisplayName(r.Process, r.Pid)) & If(_group.Checked, "", vbCrLf & file) &
                             If(r.Pid = 4, vbCrLf & "Windows itself. It also writes data that other programs saved earlier (delayed writes), so" & vbCrLf &
                                           "the program that really wrote it shows up in the 'All file reads and writes' mode.", "")
            If r.WritePerSec >= RedLimit Then
                it.ForeColor = UiTheme.Red
                it.Font = Ui.FontBold
            ElseIf r.WritePerSec >= AmberLimit Then
                it.ForeColor = UiTheme.Warn
            End If
            e.Item = it
        End Sub

        ' ---------------- right-click menu ----------------

        Private Function SelectedRow() As IoRow
            If _list.SelectedIndices.Count = 0 Then Return Nothing
            Dim i As Integer = _list.SelectedIndices(0)
            Return If(i >= 0 AndAlso i < _rows.Count, _rows(i), Nothing)
        End Function

        Private Shared Function RealFile(r As IoRow) As String
            ' only real paths, not "(disk 2, no file name)" or "3 file(s)"
            If r Is Nothing OrElse r.File.StartsWith("(") OrElse Not r.File.Contains("") Then Return ""
            Return r.File
        End Function

        Private Sub BuildMenu()
            Dim openLoc = _menu.Items.Add("Open file location")
            Dim props = _menu.Items.Add("Properties")
            Dim copyPath = _menu.Items.Add("Copy program path")
            _menu.Items.Add(New ToolStripSeparator())
            Dim openFileFolder = _menu.Items.Add("Open the folder of this file")
            Dim copyFile = _menu.Items.Add("Copy file path")
            _menu.Items.Add(New ToolStripSeparator())
            Dim search = _menu.Items.Add("Search the web for this program")

            AddHandler _menu.Opening, Sub(s, e)
                                          Dim r = SelectedRow()
                                          If r Is Nothing Then
                                              e.Cancel = True
                                              Return
                                          End If
                                          Dim path As String = _monitor.Programs.PathOf(r.Pid)
                                          Dim exists As Boolean = path <> "" AndAlso IO.File.Exists(path)
                                          openLoc.Enabled = exists
                                          props.Enabled = exists
                                          copyPath.Enabled = path <> ""
                                          Dim f As String = RealFile(r)
                                          openFileFolder.Enabled = f <> "" AndAlso IO.Directory.Exists(IO.Path.GetDirectoryName(f))
                                          copyFile.Enabled = f <> ""
                                          search.Text = "Search the web for " & ProgramRules.DisplayName(r.Process, r.Pid)
                                      End Sub
            AddHandler openLoc.Click, Sub() FixRunner.ShowInExplorer(_monitor.Programs.PathOf(SelectedRowPid()))
            AddHandler props.Click, Sub() FixRunner.ShowProperties(FindForm(), _monitor.Programs.PathOf(SelectedRowPid()))
            AddHandler copyPath.Click, Sub() CopyText(_monitor.Programs.PathOf(SelectedRowPid()))
            AddHandler openFileFolder.Click, Sub()
                                                 Dim f As String = RealFile(SelectedRow())
                                                 If f = "" Then Return
                                                 If IO.File.Exists(f) Then
                                                     FixRunner.ShowInExplorer(f)
                                                 Else
                                                     FixRunner.OpenFolder(IO.Path.GetDirectoryName(f))
                                                 End If
                                             End Sub
            AddHandler copyFile.Click, Sub() CopyText(RealFile(SelectedRow()))
            AddHandler search.Click, Sub()
                                         Dim r = SelectedRow()
                                         If r Is Nothing Then Return
                                         Dim name As String = If(r.Pid = 4, "Windows System process PID 4 disk activity", r.Process)
                                         FixRunner.OpenUrl("https://www.bing.com/search?q=" & Uri.EscapeDataString(name & " process"))
                                     End Sub
        End Sub

        Private Function SelectedRowPid() As Integer
            Dim r = SelectedRow()
            Return If(r Is Nothing, -1, r.Pid)
        End Function

        Private Sub CopyText(t As String)
            If String.IsNullOrEmpty(t) Then Return
            Try
                Clipboard.SetText(t)
                Ui.Status(Me, "Copied: " & t)
            Catch
            End Try
        End Sub

        Private Sub ToggleRecord(sender As Object, e As EventArgs)
            If _rec IsNot Nothing Then
                Dim path As String = _recPath
                StopRecording()
                If MessageBox.Show(FindForm(), "Recording saved to:" & vbCrLf & path & vbCrLf & vbCrLf & "Show it in its folder?", "CrashScope",
                                   MessageBoxButtons.YesNo, MessageBoxIcon.Information) = DialogResult.Yes Then FixRunner.ShowInExplorer(path)
                Return
            End If
            Using sfd As New SaveFileDialog With {.Filter = "CSV file (*.csv)|*.csv", .FileName = "CrashScope activity " & DateTime.Now.ToString("yyyy-MM-dd HHmm") & ".csv",
                                                   .Title = "Record live activity to a file"}
                If sfd.ShowDialog(FindForm()) <> DialogResult.OK Then Return
                Try
                    _rec = New StreamWriter(sfd.FileName, False, New UTF8Encoding(True))
                    _rec.WriteLine(IoAggregator.RecordingHeader)
                    _recPath = sfd.FileName
                    _recLines = 0
                    _agg.StartRecordingFromNow()
                    _btnRecord.Text = "Stop recording"
                    UiTheme.StyleButton(_btnRecord, ButtonKind.Danger)
                    If Not _monitor.IsRunning Then StartMonitor()
                Catch ex As Exception
                    _rec = Nothing
                    MessageBox.Show(FindForm(), "Could not create the file: " & ex.Message, "CrashScope", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                End Try
            End Using
        End Sub

        Private Sub StopRecording()
            If _rec Is Nothing Then Return
            Try
                For Each line In _agg.TakeRecordingLines(DateTime.Now)
                    _rec.WriteLine(line)
                Next
                _rec.Dispose()
            Catch
            End Try
            _rec = Nothing
            _btnRecord.Text = "Record..."
            UiTheme.StyleButton(_btnRecord, ButtonKind.Neutral)
        End Sub

        ''' <summary>For the self-test: start watching and report how many rows there are.</summary>
        Public Function StartForTest() As String
            If Not _monitor.IsRunning Then StartMonitorQuiet()
            Return If(_monitor.IsRunning, "running", "not running: " & _monitor.LastError)
        End Function

        Public Sub SetGroupForTest(grouped As Boolean)
            _group.Checked = grouped
        End Sub

        Public Sub SetHideForTest(hide As Boolean)
            _hideMs.Checked = hide
        End Sub

        ''' <summary>For the self-test: path and publisher of the programs on the list.</summary>
        Public Function TestPrograms() As String
            Dim seen As New HashSet(Of Integer)
            Dim parts As New List(Of String)
            For Each r In _agg.Snapshot(DateTime.UtcNow.Ticks, True, "")
                If Not seen.Add(r.Pid) Then Continue For
                Dim p As String = _monitor.Programs.PathOf(r.Pid)
                parts.Add(ProgramRules.DisplayName(r.Process, r.Pid) & " = " & If(p = "", "?", p) & " [" & _monitor.Programs.PublisherOf(p) & "]" &
                          If(_monitor.Programs.IsMicrosoft(r.Pid, r.Process), " MS", ""))
            Next
            Return String.Join(" | ", parts.Take(15))
        End Function

        Public Function TestSummary() As String
            Return "events=" & _monitor.EventCount & ", rows=" & _rows.Count & If(_monitor.LastError <> "", ", error=" & _monitor.LastError, "")
        End Function

        Private Sub StartMonitorQuiet()
            If _monitor.Start(CType(_mode.SelectedIndex, DiskMonitor.Modes)) Then
                _btnStart.Text = "Stop"
                UiTheme.StyleButton(_btnStart, ButtonKind.Danger)
                _lastEvents = 0
                _timer.Start()
            End If
        End Sub

        Public Sub Shutdown()
            _timer.Stop()
            StopRecording()
            _monitor.Dispose()
        End Sub
    End Class
End Namespace
