Option Strict Off

Imports System.Collections.Generic
Imports System.Linq
Imports System.Windows.Forms

Namespace CrashScope

    ''' <summary>The Timeline page: crashes, hardware/disk errors, restarts, installs and updates on one list.</summary>
    Public Class TimelinePage
        Inherits UserControl

        Private ReadOnly _state As AppState
        Private ReadOnly _list As BufferedListView
        Private ReadOnly _filter As ComboBox
        Private ReadOnly _lbl As Label
        Private _items As New List(Of TimelineItem)

        Public Event OpenDump(path As String)

        Public Sub New(state As AppState)
            _state = state
            Dock = DockStyle.Fill
            BackColor = UiTheme.PageBg

            Dim tb = Ui.Toolbar()
            Dim lShow = Ui.Lbl("Show", Ui.FontBody)
            lShow.Margin = Ui.DpxPad(0, 7, 6, 0)
            _filter = New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = Ui.Dpx(230), .Font = Ui.FontBody, .Margin = Ui.DpxPad(0, 3, 10, 0)}
            _filter.Items.AddRange({"Everything", "Crashes and restarts", "Hardware and disk errors", "Installs and updates"})
            _filter.SelectedIndex = 0
            _lbl = Ui.Lbl("", Ui.FontBody, "muted")
            _lbl.Margin = Ui.DpxPad(8, 8, 0, 0)
            Dim hint = Ui.Lbl("Tip: crashes that start right after an install or update often come from it. Double-click a crash to open it.", Ui.FontSmall, "muted")
            hint.Margin = Ui.DpxPad(16, 9, 0, 0)
            tb.Controls.AddRange({lShow, _filter, _lbl, hint})
            AddHandler _filter.SelectedIndexChanged, Sub() Fill()

            _list = Ui.List("When|140", "Kind|160", "What|330", "Details|520")
            AddHandler _list.DoubleClick, AddressOf OnOpen

            Controls.Add(_list)
            Controls.Add(tb)

            AddHandler _state.DumpsChanged, Sub() Rebuild()
            AddHandler _state.EventsChanged, Sub() Rebuild()
            AddHandler _state.ReliabilityChanged, Sub() Rebuild()
        End Sub

        Private Sub Rebuild()
            _items = Timeline.Build(_state.Dumps, _state.Findings, _state.Reliability)
            Fill()
        End Sub

        Private _query As String = ""

        Public Sub SetSearch(query As String)
            _query = If(query, "").Trim()
            Fill()
        End Sub

        Private Function Wanted(i As TimelineItem) As Boolean
            If Not Search.Matches(i, _query) Then Return False
            Select Case _filter.SelectedIndex
                Case 1 : Return i.Kind = TimelineKind.BlueScreen OrElse i.Kind = TimelineKind.AppCrash OrElse i.Kind = TimelineKind.DriverHang OrElse i.Kind = TimelineKind.UnexpectedShutdown
                Case 2 : Return i.Kind = TimelineKind.HardwareError OrElse i.Kind = TimelineKind.DiskError
                Case 3 : Return i.Kind = TimelineKind.Install OrElse i.Kind = TimelineKind.Update
                Case Else : Return True
            End Select
        End Function

        Private Sub Fill()
            Dim shown = _items.Where(AddressOf Wanted).Take(3000).ToList()
            _list.BeginUpdate()
            _list.Items.Clear()
            Dim lastDay As Date = Date.MinValue
            For Each i In shown
                Dim it As New ListViewItem({i.Time.ToString("yyyy-MM-dd HH:mm"), i.KindText, i.Title, i.Detail}) With {.Tag = i, .ToolTipText = i.Source}
                Select Case i.Kind
                    Case TimelineKind.BlueScreen, TimelineKind.HardwareError, TimelineKind.UnexpectedShutdown : it.ForeColor = UiTheme.Red
                    Case TimelineKind.DiskError, TimelineKind.DriverHang : it.ForeColor = UiTheme.Warn
                    Case TimelineKind.Install, TimelineKind.Update : it.ForeColor = UiTheme.Accent
                End Select
                _list.Items.Add(it)
            Next
            _list.EndUpdate()
            _list.ShowItemToolTips = True
            _lbl.Text = shown.Count & " entr" & If(shown.Count = 1, "y", "ies")
        End Sub

        Private Sub OnOpen(sender As Object, e As EventArgs)
            If _list.SelectedItems.Count = 0 Then Return
            Dim i = DirectCast(_list.SelectedItems(0).Tag, TimelineItem)
            If i.Source <> "" AndAlso _state.Dumps.Any(Function(d) d.Path.Equals(i.Source, StringComparison.OrdinalIgnoreCase)) Then RaiseEvent OpenDump(i.Source)
        End Sub
    End Class
End Namespace
