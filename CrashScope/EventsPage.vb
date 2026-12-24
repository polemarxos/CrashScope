Option Strict Off

Imports System.Collections.Generic
Imports System.Drawing
Imports System.Linq
Imports System.Windows.Forms

Namespace CrashScope

    ''' <summary>The Event logs page: crash-related Windows events, grouped, explained, with fixes.</summary>
    Public Class EventsPage
        Inherits UserControl

        Private ReadOnly _state As AppState
        Private ReadOnly _list As BufferedListView
        Private ReadOnly _detail As FlowLayoutPanel
        Private ReadOnly _days As ComboBox
        Private ReadOnly _lbl As Label
        Private ReadOnly _paras As New List(Of Label)
        Private _current As EventFinding
        Private _occ As ListView
        Private ReadOnly _around As New Dictionary(Of String, List(Of LogEvent))

        ''' <summary>Asks the main window to show (and if needed analyze) a crash dump.</summary>
        Public Event OpenDump(path As String, analyze As Boolean)
        Private _msg As TextBox
        Private ReadOnly _dayValues As Integer() = {7, 30, 90, 365}

        Public Sub New(state As AppState)
            _state = state
            Dock = DockStyle.Fill
            BackColor = UiTheme.PageBg

            Dim tb = Ui.Toolbar()
            Dim lDays = Ui.Lbl("Show the last", Ui.FontBody)
            lDays.Margin = Ui.DpxPad(0, 7, 6, 0)
            _days = New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = Ui.Dpx(110), .Font = Ui.FontBody, .Margin = Ui.DpxPad(0, 3, 10, 0)}
            _days.Items.AddRange({"7 days", "30 days", "90 days", "365 days"})
            Dim idx As Integer = Array.IndexOf(_dayValues, _state.Settings.EventDays)
            _days.SelectedIndex = If(idx >= 0, idx, 1)
            Dim bRefresh = Ui.Btn("Refresh", ButtonKind.Neutral)
            Dim bViewer = Ui.Btn("Open Event Viewer", ButtonKind.Neutral)
            _lbl = Ui.Lbl("Reading the event logs...", Ui.FontBody, "muted")
            _lbl.Margin = Ui.DpxPad(8, 8, 0, 0)
            tb.Controls.AddRange({lDays, _days, bRefresh, bViewer, _lbl})
            AddHandler _days.SelectedIndexChanged, Async Sub()
                                                       _state.Settings.EventDays = _dayValues(_days.SelectedIndex)
                                                       _state.Settings.Save()
                                                       Await ReloadAsync()
                                                   End Sub
            AddHandler bRefresh.Click, Async Sub() Await ReloadAsync()
            AddHandler bViewer.Click, Sub() FixRunner.Run(FindForm(), Explainer.Fix(FixAction.EventViewer))

            _list = Ui.List("Severity|75", "What|250", "Times|55", "Last seen|130", "Category|100")
            AddHandler _list.SelectedIndexChanged, AddressOf OnSelect

            _detail = Ui.Stack()
            AddHandler _detail.Resize, Sub()
                                           Dim w = ParaWidth()
                                           For Each l In _paras
                                               l.MaximumSize = New Size(w, Ui.Dpx(0))
                                           Next
                                           If _occ IsNot Nothing Then _occ.Width = w
                                           If _msg IsNot Nothing Then _msg.Width = w
                                       End Sub

            Dim split = Ui.Split()
            split.Panel1.Controls.Add(_list)
            split.Panel2.Controls.Add(_detail)
            AddHandler Me.Load, Sub()
                                    Try
                                        split.SplitterDistance = CInt(Width * 0.5)
                                    Catch
                                    End Try
                                End Sub
            Controls.Add(split)
            Controls.Add(tb)

            AddHandler _state.EventsChanged, Sub() FillList()
        End Sub

        Public Async Function ReloadAsync() As Threading.Tasks.Task
            _lbl.Text = "Reading the event logs..."
            Ui.Status(Me, "Reading the event logs...")
            Await _state.LoadEventsAsync()
            Ui.Status(Me, "Event logs read")
        End Function

        Private _query As String = ""

        ''' <summary>Shows only the events that match the search box (empty = all).</summary>
        Public Sub SetSearch(query As String)
            _query = If(query, "").Trim()
            If _state.EventsLoaded Then FillList()
        End Sub

        Public ReadOnly Property MatchCount As Integer
            Get
                Return _state.Findings.Where(Function(f) Search.Matches(f, _query)).Count()
            End Get
        End Property

        Private Sub FillList()
            Dim shown = _state.Findings.Where(Function(f) Search.Matches(f, _query)).ToList()
            _list.BeginUpdate()
            _list.Items.Clear()
            For Each f In shown
                Dim it As New ListViewItem({f.Severity.ToString(), f.Title, f.Count.ToString(), f.LastSeen.ToString("yyyy-MM-dd HH:mm"), f.Category}) With {.Tag = f}
                it.ForeColor = Ui.SeverityColor(f.Severity)
                it.UseItemStyleForSubItems = False
                For i As Integer = 1 To it.SubItems.Count - 1
                    it.SubItems(i).ForeColor = UiTheme.TextPrimary
                Next
                _list.Items.Add(it)
            Next
            _list.EndUpdate()
            Dim n As Integer = _state.Findings.Count
            _lbl.Text = If(n = 0, "Nothing crash-related in the last " & _state.Settings.EventDays & " days", n & " kind(s) of problem, " &
                           _state.Findings.Sum(Function(f) f.Count) & " event(s) in the last " & _state.Settings.EventDays & " days")
            If _query <> "" AndAlso n > 0 Then _lbl.Text = shown.Count & " of " & n & " kind(s) of problem match """ & _query & """ (last " & _state.Settings.EventDays & " days)"
            If n > 0 AndAlso shown.Count = 0 Then
                _current = Nothing
                _occ = Nothing
                _msg = Nothing
                Ui.ClearPanel(_detail)
                _paras.Clear()
                Dim nl = Ui.Para("No event matches """ & _query & """." & vbCrLf & vbCrLf &
                                 "The search looks in the title, the explanation and the full text of every event. Every word you type must appear. To search further back, choose more days above.",
                                 ParaWidth(), Ui.FontBody, "muted")
                _paras.Add(nl)
                _detail.Controls.Add(nl)
                UiTheme.Apply(_detail)
                Return
            End If
            If n > 0 Then
                _list.Items(0).Selected = True
            Else
                _current = Nothing
                _occ = Nothing
                _msg = Nothing
                Ui.ClearPanel(_detail)
                _paras.Clear()
                Dim l = Ui.Para("No crash-related events were found. That's good news: no unexpected restarts, hardware errors, disk errors or app crashes were logged.", ParaWidth(), Ui.FontBody, "muted")
                _paras.Add(l)
                _detail.Controls.Add(l)
                UiTheme.Apply(_detail)
            End If
        End Sub

        ''' <summary>For the self-test: show the bottom of the detail pane.</summary>
        Public Sub ScrollDetailToEnd()
            If _detail.Controls.Count > 0 Then _detail.ScrollControlIntoView(_detail.Controls(_detail.Controls.Count - 1))
        End Sub

        Private Sub OpenAi(f As EventFinding)
            Using dlg As New AiDialog(_state, f, Function() EventsAround(f))
                dlg.ShowDialog(FindForm())
            End Using
        End Sub

        ''' <summary>Warnings and errors from the minutes before the last time this was logged.</summary>
        Public Function EventsAround(f As EventFinding) As List(Of LogEvent)
            Dim evs As List(Of LogEvent) = Nothing
            Dim key As String = f.Key & "|" & f.LastSeen.Ticks
            SyncLock _around
                If _around.TryGetValue(key, evs) Then Return evs
            End SyncLock
            Dim mins As Integer = _state.Settings.MinutesBeforeCrash
            evs = EventReader.ReadBetween(f.LastSeen.AddMinutes(-mins), f.LastSeen.AddMinutes(1), Threading.CancellationToken.None)
            SyncLock _around
                _around(key) = evs
            End SyncLock
            Return evs
        End Function

        Private Function ParaWidth() As Integer
            Return Math.Max(200, _detail.ClientSize.Width - _detail.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 6)
        End Function

        Private Function AddPara(text As String, Optional font As Font = Nothing, Optional role As String = Nothing) As Label
            Dim l = Ui.Para(text, ParaWidth(), font, role)
            _paras.Add(l)
            _detail.Controls.Add(l)
            Return l
        End Function

        Private Sub Section(title As String)
            Dim l = Ui.Lbl(title, Ui.FontSection)
            l.Margin = Ui.DpxPad(0, 12, 0, 4)
            _detail.Controls.Add(l)
        End Sub

        Private Sub OnSelect(sender As Object, e As EventArgs)
            If _list.SelectedItems.Count = 0 Then Return
            Dim f = DirectCast(_list.SelectedItems(0).Tag, EventFinding)
            If f Is _current Then Return
            _current = f
            _detail.SuspendLayout()
            Ui.ClearPanel(_detail)
            _paras.Clear()

            AddPara(f.Title, Ui.FontTitle)
            AddPara(f.Category & "  " & ChrW(&H2022) & "  " & f.Count & " time(s)  " & ChrW(&H2022) & "  first " & f.FirstSeen.ToString("yyyy-MM-dd HH:mm") &
                    ", last " & f.LastSeen.ToString("yyyy-MM-dd HH:mm"), Ui.FontBody, "muted")
            If f.IsHardware Then
                _detail.Controls.Add(Ui.Pill("Points to hardware", UiTheme.Red))
            ElseIf f.Category = "Power" Then
                _detail.Controls.Add(Ui.Pill("Could be either", UiTheme.Warn))
            Else
                _detail.Controls.Add(Ui.Pill("Software / settings", UiTheme.Accent))
            End If

            ' the same actions as on the Crashes page
            Dim actions As New FlowLayoutPanel With {.AutoSize = True, .WrapContents = True, .Margin = Ui.DpxPad(0, 2, 0, 4), .Tag = "card"}
            Dim related = Timeline.DumpsFor(f, _state.Dumps)
            If related.Count > 0 Then
                Dim newest = related(0)
                Dim analyzed As Boolean = newest.Analysis IsNot Nothing AndAlso newest.Analysis.RawOutput <> ""
                Dim bDump = Ui.Btn(If(analyzed, "Open the crash dump", "Analyze the crash dump"), If(analyzed, ButtonKind.Neutral, ButtonKind.Primary))
                AddHandler bDump.Click, Sub() RaiseEvent OpenDump(newest.Path, Not analyzed)
                actions.Controls.Add(bDump)
            End If
            Dim bAi = Ui.Btn("Ask AI...", ButtonKind.Success)
            AddHandler bAi.Click, Sub() OpenAi(f)
            actions.Controls.Add(bAi)
            _detail.Controls.Add(actions)
            If related.Count > 0 Then
                AddPara(If(related.Count = 1, "A crash dump from " & related(0).Created.ToString("yyyy-MM-dd HH:mm") & " belongs to this.",
                           related.Count & " crash dumps belong to this; the button opens the newest (" & related(0).Created.ToString("yyyy-MM-dd HH:mm") & ")."),
                        Ui.FontSmall, "muted")
            End If

            Section("What it means")
            AddPara(f.Explanation)
            Section("What to do")
            Dim n As Integer = 1
            Dim lines As New List(Of String)
            For Each s In f.Steps
                lines.Add(n & ". " & s)
                n += 1
            Next
            AddPara(String.Join(vbCrLf & vbCrLf, lines))
            If f.Fixes.Count > 0 Then
                Dim fixes As New FlowLayoutPanel With {.AutoSize = True, .WrapContents = True, .Margin = Ui.DpxPad(0, 4, 0, 4), .Tag = "card",
                                                       .MaximumSize = New Size(ParaWidth(), Ui.Dpx(0))}
                For Each fx In f.Fixes.Where(Function(x) x.Action <> FixAction.None)
                    Dim b = Ui.Btn(fx.Label, ButtonKind.Neutral)
                    b.Margin = Ui.DpxPad(0, 0, 8, 8)
                    Dim fix = fx
                    AddHandler b.Click, Sub() FixRunner.Run(FindForm(), fix)
                    fixes.Controls.Add(b)
                Next
                _detail.Controls.Add(fixes)
            End If

            Section("When it happened")
            Dim occ = Ui.List("Time|135", "Source|220", "Event|360")
            occ.Dock = DockStyle.None
            occ.Size = New Size(ParaWidth(), Ui.Dpx(170))
            For Each ev In f.Events.Take(500)
                occ.Items.Add(New ListViewItem({ev.Time.ToString("yyyy-MM-dd HH:mm:ss"), ev.LogName & " / " & ev.Provider & " / " & ev.EventId, Timeline.FirstLine(ev.Message)}) With {.Tag = ev})
            Next
            _detail.Controls.Add(occ)
            Dim msg As New TextBox With {.Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical, .Font = Ui.FontSmall,
                                         .Size = New Size(ParaWidth(), Ui.Dpx(120)), .BorderStyle = BorderStyle.FixedSingle, .Margin = Ui.DpxPad(0, 6, 0, 0)}
            _detail.Controls.Add(msg)
            AddHandler occ.SelectedIndexChanged, Sub()
                                                     If occ.SelectedItems.Count > 0 Then msg.Text = DirectCast(occ.SelectedItems(0).Tag, LogEvent).Message
                                                 End Sub
            If occ.Items.Count > 0 Then occ.Items(0).Selected = True
            _occ = occ
            _msg = msg
            _detail.ResumeLayout()
            UiTheme.Apply(_detail)
            _detail.AutoScrollPosition = New Point(0, 0)
        End Sub
    End Class
End Namespace
