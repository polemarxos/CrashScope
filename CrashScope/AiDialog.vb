Option Strict Off

Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Threading.Tasks
Imports System.Windows.Forms

Namespace CrashScope

    ''' <summary>Makes a ZIP and a prompt for an AI chat, and explains the online vs. offline (LocalMind) choice.</summary>
    Public Class AiDialog
        Inherits Form

        Private ReadOnly _state As AppState
        Private ReadOnly _dump As DumpFile               ' a crash, or
        Private ReadOnly _finding As EventFinding        ' a group of events from the Event logs page
        Private ReadOnly _getEvents As Func(Of List(Of LogEvent))
        Private ReadOnly _includeDump As CheckBox
        Private ReadOnly _anon As CheckBox
        Private ReadOnly _prompt As TextBox
        Private ReadOnly _btnZip As Button
        Private ReadOnly _status As Label

        Public Sub New(state As AppState, d As DumpFile, getEvents As Func(Of List(Of LogEvent)))
            Me.New(state, d, Nothing, getEvents)
        End Sub

        ''' <summary>For events: getEvents gives the warnings and errors from the minutes before the last occurrence.</summary>
        Public Sub New(state As AppState, f As EventFinding, getEvents As Func(Of List(Of LogEvent)))
            Me.New(state, Nothing, f, getEvents)
        End Sub

        Private Sub New(state As AppState, d As DumpFile, f As EventFinding, getEvents As Func(Of List(Of LogEvent)))
            _state = state
            _dump = d
            _finding = f
            _getEvents = getEvents
            Text = If(d IsNot Nothing, "Ask an AI about this crash", "Ask an AI about this event")
            Icon = UiTheme.AppIcon()
            StartPosition = FormStartPosition.CenterParent
            Size = Ui.DpxSize(780, 760)
            MinimumSize = Ui.DpxSize(640, 560)
            Font = Ui.FontBody
            ShowInTaskbar = False
            MinimizeBox = False

            Dim stack = Ui.Stack()
            Dim w As Integer = Ui.Dpx(700)
            Dim paras As New List(Of Label)
            Dim add = Function(c As Control) As Control
                          stack.Controls.Add(c)
                          If TypeOf c Is Label AndAlso CType(c, Label).MaximumSize.Width > 0 Then paras.Add(CType(c, Label))
                          Return c
                      End Function

            add(Ui.Para(Text, w, Ui.FontTitle))
            If d IsNot Nothing Then
                add(Ui.Para("CrashScope puts everything an AI needs into one ZIP file: its findings, the debugger output, the Windows events from before the crash, " &
                            "and a short description of your PC. It also writes a prompt for you to paste into the chat.", w))
            Else
                add(Ui.Para("CrashScope puts everything an AI needs into one ZIP file: what it found (" & f.Title & "), every time it was logged with the full text, " &
                            "the other warnings and errors from before the last time, and a short description of your PC. It also writes a prompt for you to paste into the chat.", w))
            End If
            If d IsNot Nothing AndAlso (d.Analysis Is Nothing OrElse d.Analysis.RawOutput = "") Then
                add(Ui.Para("Tip: this crash has not been analyzed with the debugger yet. Close this window and press 'Analyze with the debugger' first - the AI's answer will be much better.", w, Ui.FontBold, "warn"))
            End If

            Dim isBig As Boolean = d IsNot Nothing AndAlso d.Size > 200L * 1024 * 1024
            _includeDump = New CheckBox With {.Text = "Include the dump file itself (" & If(d IsNot Nothing, IoAggregator.FormatBytes(d.Size), "") & ")", .AutoSize = True,
                                              .Checked = d IsNot Nothing AndAlso Not isBig, .Margin = Ui.DpxPad(0, 8, 0, 2)}
            If d IsNot Nothing Then
                add(_includeDump)
                add(Ui.Para(If(isBig, "This dump is large; most AI chats won't accept it. The text files are usually enough.",
                               "Online AIs that can run code may read it. Local AIs can't read .dmp files - they use the text files."), w, Ui.FontSmall, "muted"))
            End If
            _anon = New CheckBox With {.Text = "Hide my user name and PC name in the text files", .AutoSize = True, .Checked = _state.Settings.AnonymizeAi,
                                       .Margin = Ui.DpxPad(0, 8, 0, 2)}
            add(_anon)
            If d IsNot Nothing Then add(Ui.Para("The dump file itself is a snapshot of memory and can still contain personal data (file names, parts of documents). Leave it out if that matters to you.", w, Ui.FontSmall, "muted"))

            Dim row As New FlowLayoutPanel With {.AutoSize = True, .WrapContents = False, .Margin = Ui.DpxPad(0, 10, 0, 6), .Tag = "card"}
            _btnZip = Ui.Btn("Create ZIP...", ButtonKind.Primary)
            Dim bCopy = Ui.Btn("Copy prompt", ButtonKind.Neutral)
            row.Controls.AddRange({_btnZip, bCopy})
            add(row)
            _status = Ui.Lbl("", Ui.FontBold)
            add(_status)

            add(Ui.Lbl("Prompt", Ui.FontSection))
            _prompt = New TextBox With {.Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical, .Size = New Size(w, Ui.Dpx(170)), .Font = Ui.FontSmall,
                                        .BorderStyle = BorderStyle.FixedSingle}
            add(_prompt)

            Dim which = Ui.Lbl("Which AI should I use?", Ui.FontSection)
            which.Margin = Ui.DpxPad(0, 14, 0, 4)
            add(which)
            add(Ui.Para(ChrW(&H2022) & " Online AI (ChatGPT, Claude, Gemini, Copilot): the strongest models and the best answers; most can open the ZIP. " &
                        "What's in the ZIP is sent to that company.", w))
            add(Ui.Para(ChrW(&H2022) & " Offline AI on this PC: private - nothing leaves your computer. We recommend LocalMind, a free app that runs AI models " &
                        "on your own PC (a graphics card with 8 GB or more works best). Paste the prompt and the text files from the ZIP into its chat.", w))
            Dim link As New LinkLabel With {.Text = "Get LocalMind (github.com/polemarxos/LocalMind)", .AutoSize = True, .Margin = Ui.DpxPad(12, 2, 0, 10)}
            AddHandler link.LinkClicked, Sub() FixRunner.OpenUrl(AiPrompt.LocalMindUrl)
            add(link)

            Dim bottom As New FlowLayoutPanel With {.Dock = DockStyle.Bottom, .Height = Ui.Dpx(52), .FlowDirection = FlowDirection.RightToLeft, .Padding = Ui.DpxPad(14, 10, 14, 8), .Tag = "card"}
            Dim bClose = Ui.Btn("Close", ButtonKind.Neutral, 100)
            bClose.DialogResult = DialogResult.Cancel
            bottom.Controls.Add(bClose)
            CancelButton = bClose

            Controls.Add(stack)
            Controls.Add(bottom)

            AddHandler stack.Resize, Sub()
                                         Dim ww = Math.Max(300, stack.ClientSize.Width - stack.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 6)
                                         For Each l In paras
                                             l.MaximumSize = New Size(ww, 0)
                                         Next
                                         _prompt.Width = ww
                                     End Sub
            AddHandler _includeDump.CheckedChanged, Sub() UpdatePreview()
            AddHandler _anon.CheckedChanged, Sub()
                                                 _state.Settings.AnonymizeAi = _anon.Checked
                                                 _state.Settings.Save()
                                                 UpdatePreview()
                                             End Sub
            AddHandler bCopy.Click, Sub()
                                        Try
                                            Clipboard.SetText(_prompt.Text)
                                            _status.Text = "Prompt copied. Paste it into the AI chat and attach the ZIP."
                                        Catch ex As Exception
                                            _status.Text = "Could not copy: " & ex.Message
                                        End Try
                                    End Sub
            AddHandler _btnZip.Click, AddressOf CreateZip

            UpdatePreview()
            UiTheme.Apply(Me)
        End Sub

        Private Sub UpdatePreview()
            Dim p As String = If(_dump IsNot Nothing, AiPrompt.Prompt(_dump, _includeDump.Checked, _state.SystemInfo), AiPrompt.EventPrompt(_finding, _state.SystemInfo))
            If _anon.Checked Then p = New Anonymizer(Environment.UserName, Environment.MachineName, Environment.UserDomainName).Apply(p)
            _prompt.Text = p.Replace(vbLf, vbCrLf).Replace(vbCr & vbCrLf, vbCrLf)
        End Sub

        Private Async Sub CreateZip(sender As Object, e As EventArgs)
            Using sfd As New SaveFileDialog With {.Filter = "ZIP file (*.zip)|*.zip", .Title = "Save the AI package",
                                                   .FileName = "CrashScope " & If(_dump IsNot Nothing, _dump.Created, _finding.LastSeen).ToString("yyyy-MM-dd HHmm") & ".zip",
                                                   .InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)}
                If sfd.ShowDialog(Me) <> DialogResult.OK Then Return
                _btnZip.Enabled = False
                _status.Text = "Making the ZIP..."
                Try
                    Dim includeDump As Boolean = _includeDump.Checked, anon As Boolean = _anon.Checked
                    Dim target As String = sfd.FileName
                    If _state.SystemInfo = "" Then Await _state.LoadSystemInfoAsync()
                    Dim sysInfo As String = _state.SystemInfo
                    Dim findings = _state.Findings
                    Dim getEvents = _getEvents
                    Dim d = _dump, f = _finding
                    Dim pkg = Await Task.Run(Function() If(d IsNot Nothing,
                                                           AiPackager.Build(d, includeDump, anon, getEvents(), findings, sysInfo, target),
                                                           AiPackager.BuildForFinding(f, anon, getEvents(), findings, sysInfo, target)))
                    _prompt.Text = pkg.Prompt.Replace(vbLf, vbCrLf).Replace(vbCr & vbCrLf, vbCrLf)
                    Try
                        Clipboard.SetText(pkg.Prompt)
                    Catch
                    End Try
                    _status.Text = "Saved " & Path.GetFileName(target) & " (" & IoAggregator.FormatBytes(New FileInfo(target).Length) & "). The prompt is copied - paste it into the AI chat and attach the ZIP."
                    FixRunner.ShowInExplorer(target)
                Catch ex As Exception
                    Log.Write("Making the AI package failed", ex)
                    _status.Text = "Could not make the ZIP: " & ex.Message
                Finally
                    _btnZip.Enabled = True
                End Try
            End Using
        End Sub
    End Class
End Namespace
