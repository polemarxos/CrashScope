Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Net
Imports System.Text

Namespace CrashScope

    ''' <summary>A self-contained HTML report of all crashes and crash-related events (opens in any browser, prints well).</summary>
    Public Module HtmlReport

        Private Function H(s As String) As String
            Return WebUtility.HtmlEncode(If(s, ""))
        End Function

        Public Function Build(appVersion As String, systemInfo As String, dumps As IEnumerable(Of DumpFile), findings As IEnumerable(Of EventFinding),
                              overall As Verdict, reasons As IEnumerable(Of String)) As String
            Dim sb As New StringBuilder()
            sb.AppendLine("<!DOCTYPE html><html lang=""en""><head><meta charset=""utf-8"">")
            sb.AppendLine("<meta name=""viewport"" content=""width=device-width, initial-scale=1"">")
            sb.AppendLine("<title>CrashScope report " & DateTime.Now.ToString("yyyy-MM-dd") & "</title>")
            sb.AppendLine("<style>")
            sb.AppendLine("body{font-family:'Segoe UI',system-ui,sans-serif;max-width:980px;margin:24px auto;padding:0 16px;color:#1f2937;line-height:1.5}")
            sb.AppendLine("h1{font-size:26px;margin:0}h2{font-size:19px;margin-top:32px;border-bottom:1px solid #e5e7eb;padding-bottom:4px}h3{font-size:16px;margin:0 0 4px}")
            sb.AppendLine(".muted{color:#6b7280}.card{border:1px solid #e5e7eb;border-radius:10px;padding:14px 16px;margin:12px 0}")
            sb.AppendLine(".pill{display:inline-block;padding:2px 10px;border-radius:999px;font-size:12px;font-weight:600}")
            sb.AppendLine(".hw{background:#fee2e2;color:#991b1b}.sw{background:#dbeafe;color:#1e40af}.mx{background:#fef3c7;color:#92400e}.un{background:#f3f4f6;color:#374151}")
            sb.AppendLine("table{border-collapse:collapse;width:100%;font-size:14px}td,th{text-align:left;padding:6px 8px;border-bottom:1px solid #f3f4f6;vertical-align:top}")
            sb.AppendLine("pre{white-space:pre-wrap;background:#f9fafb;border-radius:8px;padding:10px;font-size:12px}ul{margin:6px 0 0 0}")
            sb.AppendLine("@media (prefers-color-scheme:dark){body{background:#111827;color:#e5e7eb}.card{border-color:#374151}td,th{border-color:#1f2937}pre{background:#1f2937}h2{border-color:#374151}}")
            sb.AppendLine("</style></head><body>")
            sb.AppendLine("<h1>CrashScope report</h1>")
            sb.AppendLine("<p class=""muted"">Made " & H(DateTime.Now.ToString("yyyy-MM-dd HH:mm")) & " with CrashScope " & H(appVersion) & "</p>")

            sb.AppendLine("<h2>Overall</h2><div class=""card"">")
            sb.AppendLine("<p>" & VerdictPill(overall) & "</p><ul>")
            For Each r In If(reasons, Enumerable.Empty(Of String)())
                sb.AppendLine("<li>" & H(r) & "</li>")
            Next
            sb.AppendLine("</ul></div>")

            If Not String.IsNullOrWhiteSpace(systemInfo) Then
                sb.AppendLine("<h2>This PC</h2><pre>" & H(systemInfo.Trim()) & "</pre>")
            End If

            Dim dl = If(dumps, Enumerable.Empty(Of DumpFile)()).OrderByDescending(Function(d) d.Created).ToList()
            sb.AppendLine("<h2>Crashes (" & dl.Count & ")</h2>")
            If dl.Count = 0 Then sb.AppendLine("<p class=""muted"">No crash dumps found.</p>")
            For Each d In dl
                Dim a = d.Analysis
                sb.AppendLine("<div class=""card"">")
                sb.AppendLine("<h3>" & H(If(a IsNot Nothing AndAlso a.Title <> "", a.Title, d.KindText)) & "</h3>")
                sb.AppendLine("<p class=""muted"">" & H(d.Created.ToString("yyyy-MM-dd HH:mm")) & " &middot; " & H(d.KindText) & " &middot; " & H(d.Path) & "</p>")
                If a IsNot Nothing Then
                    If a.Summary <> "" Then sb.AppendLine("<p><b>" & H(a.Summary) & "</b></p>")
                    If a.Explanation <> "" Then sb.AppendLine("<p>" & H(a.Explanation) & "</p>")
                    sb.AppendLine("<p>" & VerdictPill(a.Verdict) & "</p>")
                    If a.Steps.Count > 0 Then
                        sb.AppendLine("<b>What to do</b><ul>")
                        For Each s In a.Steps
                            sb.AppendLine("<li>" & H(s) & "</li>")
                        Next
                        sb.AppendLine("</ul>")
                    End If
                    If a.RawOutput = "" Then sb.AppendLine("<p class=""muted"">Not analyzed with the debugger yet (only the dump header was read).</p>")
                End If
                sb.AppendLine("</div>")
            Next

            Dim fl = If(findings, Enumerable.Empty(Of EventFinding)()).ToList()
            sb.AppendLine("<h2>Event log findings (" & fl.Count & ")</h2>")
            If fl.Count = 0 Then
                sb.AppendLine("<p class=""muted"">No crash-related events found.</p>")
            Else
                sb.AppendLine("<table><tr><th>What</th><th>Category</th><th>Count</th><th>Last seen</th></tr>")
                For Each f In fl
                    sb.AppendLine("<tr><td><b>" & H(f.Title) & "</b><br><span class=""muted"">" & H(f.Explanation) & "</span></td><td>" & H(f.Category) &
                                  "</td><td>" & f.Count & "</td><td>" & H(f.LastSeen.ToString("yyyy-MM-dd HH:mm")) & "</td></tr>")
                Next
                sb.AppendLine("</table>")
            End If
            sb.AppendLine("</body></html>")
            Return sb.ToString()
        End Function

        Private Function VerdictPill(v As Verdict) As String
            Dim cls As String = If(v = Verdict.Hardware, "hw", If(v = Verdict.Software, "sw", If(v = Verdict.Mixed, "mx", "un")))
            Return "<span class=""pill " & cls & """>" & H(Explainer.VerdictText(v)) & "</span>"
        End Function
    End Module
End Namespace
