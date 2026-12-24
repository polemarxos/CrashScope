Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Text

Namespace CrashScope

    ''' <summary>
    ''' The search box: every word typed must appear somewhere in the crash or event (in any order, upper/lower case
    ''' doesn't matter). "nvidia 0x116", "chrome access violation", "disk 153" or "2026-12-18" all work.
    ''' </summary>
    Public Module Search

        Public Function Words(query As String) As String()
            If String.IsNullOrWhiteSpace(query) Then Return Array.Empty(Of String)()
            Return query.Split({" "c, ChrW(9)}, StringSplitOptions.RemoveEmptyEntries).Select(Function(w) w.Trim(""""c)).Where(Function(w) w <> "").ToArray()
        End Function

        Private Function AllIn(text As String, words As String()) As Boolean
            For Each w In words
                If text.IndexOf(w, StringComparison.OrdinalIgnoreCase) < 0 Then Return False
            Next
            Return True
        End Function

        ''' <summary>Everything about a crash that can be searched (the debugger output too).</summary>
        Public Function TextOf(d As DumpFile) As String
            Dim sb As New StringBuilder()
            sb.Append(d.Path).Append(" "c).Append(d.KindText).Append(" "c).Append(d.ShortKind).Append(" "c).Append(d.Hint).Append(" "c)
            sb.Append(d.Created.ToString("yyyy-MM-dd HH:mm")).Append(" "c)
            Dim a = d.Analysis
            If a IsNot Nothing Then
                For Each s In {a.Title, a.Summary, a.Explanation, a.BugCheckName, a.ExceptionName, a.ProcessName, a.ProcessPath, a.ModuleName,
                               a.ImageName, a.ModulePath, a.ProbablyCausedBy, a.SymbolName, a.FailureBucket, a.DriverVendor, a.DriverDescription,
                               Explainer.VerdictText(a.Verdict)}
                    sb.Append(s).Append(" "c)
                Next
                If a.BugCheckCode <> 0UI Then sb.Append(BugCheckDb.Hex(a.BugCheckCode)).Append(" "c).Append(a.BugCheckCode.ToString("X8")).Append(" "c)
                If a.ExceptionCode <> 0UI Then sb.Append(BugCheckDb.Hex(a.ExceptionCode)).Append(" "c)
                sb.Append(String.Join(" ", a.Steps)).Append(" "c)
                sb.Append(a.RawOutput)
            End If
            Return sb.ToString()
        End Function

        ''' <summary>Everything about a group of events that can be searched (every event's full text too).</summary>
        Public Function TextOf(f As EventFinding) As String
            Dim sb As New StringBuilder()
            sb.Append(f.Title).Append(" "c).Append(f.Category).Append(" "c).Append(f.Severity.ToString()).Append(" "c).Append(f.Explanation).Append(" "c)
            sb.Append(String.Join(" ", f.Steps)).Append(" "c)
            For Each e In f.Events
                sb.Append(e.LogName).Append(" "c).Append(e.Provider).Append(" "c).Append(e.EventId).Append(" "c).Append(e.LevelText).Append(" "c)
                sb.Append(e.Time.ToString("yyyy-MM-dd HH:mm")).Append(" "c).Append(e.Message).Append(" "c)
            Next
            Return sb.ToString()
        End Function

        Public Function TextOf(i As TimelineItem) As String
            Return i.Title & " " & i.Detail & " " & i.Source & " " & i.KindText & " " & i.Time.ToString("yyyy-MM-dd HH:mm")
        End Function

        Public Function Matches(d As DumpFile, query As String) As Boolean
            Dim w = Words(query)
            Return w.Length = 0 OrElse AllIn(TextOf(d), w)
        End Function

        Public Function Matches(f As EventFinding, query As String) As Boolean
            Dim w = Words(query)
            Return w.Length = 0 OrElse AllIn(TextOf(f), w)
        End Function

        Public Function Matches(i As TimelineItem, query As String) As Boolean
            Dim w = Words(query)
            Return w.Length = 0 OrElse AllIn(TextOf(i), w)
        End Function
    End Module
End Namespace
