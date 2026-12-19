Option Strict On

Imports System.Collections.Generic
Imports System.Diagnostics.Eventing.Reader
Imports System.Globalization
Imports System.Linq
Imports System.Threading

Namespace CrashScope

    ''' <summary>Reads the Windows event logs (System and Application).</summary>
    Public Module EventReader

        ''' <summary>The crash-related events of the last few days (the IDs in EventKnowledge).</summary>
        Public Function ReadKeyEvents(days As Integer, ct As CancellationToken) As List(Of LogEvent)
            Dim ms As Long = CLng(days) * 24L * 3600L * 1000L
            Dim result As New List(Of LogEvent)
            ' Windows rejects event queries with too many conditions ("The specified query is invalid"), so the IDs are asked for in small groups
            For Each chunk In Chunks(EventKnowledge.SystemIds.Distinct().ToArray(), 8)
                result.AddRange(Query("System", IdFilter(chunk) & " and TimeCreated[timediff(@SystemTime) <= " & ms & "]", 3000, ct))
            Next
            For Each chunk In Chunks(EventKnowledge.ApplicationIds.Distinct().ToArray(), 8)
                result.AddRange(Query("Application", IdFilter(chunk) & " and TimeCreated[timediff(@SystemTime) <= " & ms & "]", 3000, ct))
            Next
            Return result
        End Function

        ''' <summary>
        ''' Installs, removals and Windows updates from the event logs, in the same shape as the reliability history.
        ''' Used when the reliability history can't be read (it is turned off by default on Windows Server).
        ''' </summary>
        Public Function ReadInstalls(days As Integer, ct As CancellationToken) As List(Of ReliabilityRecord)
            Dim ms As Long = CLng(days) * 24L * 3600L * 1000L
            Dim since As String = " and TimeCreated[timediff(@SystemTime) <= " & ms & "]"
            Dim evs As New List(Of LogEvent)
            evs.AddRange(Query("Application", "Provider[@Name='MsiInstaller'] and (EventID=1033 or EventID=1034 or EventID=11707 or EventID=11724)" & since, 1000, ct))
            evs.AddRange(Query("System", "Provider[@Name='Microsoft-Windows-WindowsUpdateClient'] and (EventID=19 or EventID=20)" & since, 1000, ct))
            Return evs.Select(Function(e) New ReliabilityRecord With {
                .Time = e.Time, .SourceName = e.Provider, .EventId = e.EventId, .Message = e.Message,
                .ProductName = If((e.EventId = 1033 OrElse e.EventId = 1034 OrElse e.EventId = 19 OrElse e.EventId = 20) AndAlso e.Properties.Count > 0, e.Properties(0), "")}).ToList()
        End Function

        Public Function Chunks(ids As Integer(), size As Integer) As List(Of Integer())
            Dim l As New List(Of Integer())
            For i As Integer = 0 To ids.Length - 1 Step size
                l.Add(ids.Skip(i).Take(size).ToArray())
            Next
            Return l
        End Function

        ''' <summary>All warnings and errors (any source) between from and until, both logs, newest first.</summary>
        Public Function ReadBetween(from As DateTime, until As DateTime, ct As CancellationToken) As List(Of LogEvent)
            Dim f As String = from.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)
            Dim u As String = until.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)
            Dim cond As String = "(Level=1 or Level=2 or Level=3) and TimeCreated[@SystemTime>='" & f & "' and @SystemTime<='" & u & "']"
            Dim result As New List(Of LogEvent)
            result.AddRange(Query("System", cond, 400, ct))
            result.AddRange(Query("Application", cond, 400, ct))
            Return result.OrderByDescending(Function(e) e.Time).ToList()
        End Function

        Private Function IdFilter(ids As Integer()) As String
            Return "(" & String.Join(" or ", ids.Distinct().Select(Function(i) "EventID=" & i)) & ")"
        End Function

        Private Function Query(logName As String, systemCondition As String, max As Integer, ct As CancellationToken) As List(Of LogEvent)
            Dim list As New List(Of LogEvent)
            Try
                Dim q As New EventLogQuery(logName, PathType.LogName, "*[System[" & systemCondition & "]]") With {.ReverseDirection = True}
                Using reader As New EventLogReader(q)
                    Do While list.Count < max
                        ct.ThrowIfCancellationRequested()
                        Using rec As EventRecord = reader.ReadEvent()
                            If rec Is Nothing Then Exit Do
                            list.Add(Convert(logName, rec))
                        End Using
                    Loop
                End Using
            Catch ex As OperationCanceledException
                Throw
            Catch ex As Exception
                Log.Write("Reading the " & logName & " log failed", ex)
            End Try
            Return list
        End Function

        Private Function Convert(logName As String, rec As EventRecord) As LogEvent
            Dim e As New LogEvent With {.LogName = logName, .Provider = If(rec.ProviderName, ""), .EventId = rec.Id,
                                        .Level = If(rec.Level.HasValue, CInt(rec.Level.Value), 4),
                                        .Time = If(rec.TimeCreated.HasValue, rec.TimeCreated.Value, DateTime.MinValue)}
            Try
                For Each p In rec.Properties
                    e.Properties.Add(If(p.Value Is Nothing, "", p.Value.ToString()))
                Next
            Catch
            End Try
            Try
                e.Message = rec.FormatDescription()
            Catch
            End Try
            If String.IsNullOrWhiteSpace(e.Message) Then e.Message = String.Join(" | ", e.Properties.Where(Function(x) x <> ""))
            Return e
        End Function
    End Module
End Namespace
