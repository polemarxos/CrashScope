Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.IO
Imports System.IO.Compression
Imports System.Text

Namespace CrashScope

    ''' <summary>Makes the ZIP for an AI chat: the prompt, CrashScope's findings, the events, system info and (optionally) the dump.</summary>
    Public Module AiPackager

        Public Class Package
            Public Property ZipPath As String = ""
            Public Property Prompt As String = ""
        End Class

        ''' <summary>The ZIP for a group of events (Event logs page).</summary>
        Public Function BuildForFinding(f As EventFinding, anonymize As Boolean, eventsAround As IEnumerable(Of LogEvent),
                                        findings As IEnumerable(Of EventFinding), systemInfo As String, zipPath As String) As Package
            Dim anon As Anonymizer = If(anonymize, New Anonymizer(Environment.UserName, Environment.MachineName, Environment.UserDomainName), Nothing)
            Dim clean = Function(s As String) If(anon Is Nothing, If(s, ""), anon.Apply(s))
            Dim prompt As String = clean(AiPrompt.EventPrompt(f, systemInfo))
            Dim files As New List(Of KeyValuePair(Of String, String)) From {
                New KeyValuePair(Of String, String)("prompt.txt", prompt),
                New KeyValuePair(Of String, String)("finding.txt", clean(AiPrompt.FindingSummary(f))),
                New KeyValuePair(Of String, String)("occurrences.txt", clean(AiPrompt.EventsText(f.Events.Take(200), "Every time this was logged (newest first)"))),
                New KeyValuePair(Of String, String)("events-around-last.txt", clean(AiPrompt.EventsText(eventsAround, "Warnings and errors from the minutes before " & f.LastSeen.ToString("yyyy-MM-dd HH:mm")))),
                New KeyValuePair(Of String, String)("event-findings.txt", clean(AiPrompt.FindingsText(findings))),
                New KeyValuePair(Of String, String)("system-info.txt", clean(systemInfo))
            }
            WriteZip(zipPath, files)
            Return New Package With {.ZipPath = zipPath, .Prompt = prompt}
        End Function

        Private Sub WriteZip(zipPath As String, files As List(Of KeyValuePair(Of String, String)))
            If File.Exists(zipPath) Then File.Delete(zipPath)
            Using zip = ZipFile.Open(zipPath, ZipArchiveMode.Create)
                For Each f In files
                    Dim entry = zip.CreateEntry(f.Key, CompressionLevel.Optimal)
                    Using w As New StreamWriter(entry.Open(), New UTF8Encoding(False))
                        w.Write(f.Value)
                    End Using
                Next
            End Using
        End Sub

        Public Function Build(d As DumpFile, includeDump As Boolean, anonymize As Boolean, eventsBefore As IEnumerable(Of LogEvent),
                              findings As IEnumerable(Of EventFinding), systemInfo As String, zipPath As String) As Package
            Dim anon As Anonymizer = If(anonymize, New Anonymizer(Environment.UserName, Environment.MachineName, Environment.UserDomainName), Nothing)
            Dim clean = Function(s As String) If(anon Is Nothing, If(s, ""), anon.Apply(s))

            Dim prompt As String = clean(AiPrompt.Prompt(d, includeDump, systemInfo))
            Dim files As New List(Of KeyValuePair(Of String, String)) From {
                New KeyValuePair(Of String, String)("prompt.txt", prompt),
                New KeyValuePair(Of String, String)("crash-summary.txt", clean(AiPrompt.CrashSummary(d))),
                New KeyValuePair(Of String, String)("events-before-crash.txt", clean(AiPrompt.EventsText(eventsBefore, "Warnings and errors from the minutes before the crash (" & d.Created.ToString("yyyy-MM-dd HH:mm") & ")"))),
                New KeyValuePair(Of String, String)("event-findings.txt", clean(AiPrompt.FindingsText(findings))),
                New KeyValuePair(Of String, String)("system-info.txt", clean(systemInfo))
            }
            If d.Analysis IsNot Nothing AndAlso d.Analysis.RawOutput <> "" Then
                files.Insert(2, New KeyValuePair(Of String, String)("debugger-analysis.txt", clean(d.Analysis.RawOutput)))
            End If

            If File.Exists(zipPath) Then File.Delete(zipPath)
            Using zip = ZipFile.Open(zipPath, ZipArchiveMode.Create)
                For Each f In files
                    Dim entry = zip.CreateEntry(f.Key, CompressionLevel.Optimal)
                    Using w As New StreamWriter(entry.Open(), New UTF8Encoding(False))
                        w.Write(f.Value)
                    End Using
                Next
                If includeDump AndAlso File.Exists(d.Path) Then
                    ' MEMORY.DMP can be locked by nothing but still be large; copy with sharing so Windows can keep using it
                    Dim entry = zip.CreateEntry(d.FileName, CompressionLevel.Optimal)
                    Using src As New FileStream(d.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete), dst = entry.Open()
                        src.CopyTo(dst)
                    End Using
                End If
            End Using
            Return New Package With {.ZipPath = zipPath, .Prompt = prompt}
        End Function
    End Module
End Namespace
