Imports System.Linq
Imports Xunit

Namespace CrashScope

    Public Class IoAggregatorTests

        Private Shared ReadOnly T0 As Long = New DateTime(2026, 12, 19, 8, 0, 0, DateTimeKind.Utc).Ticks
        Private Shared Function Sec(n As Integer) As Long
            Return T0 + n * TimeSpan.TicksPerSecond
        End Function

        <Fact>
        Public Sub RatesUseTheLastFullSeconds()
            Dim a As New IoAggregator()
            For s As Integer = 0 To 4
                a.Add(100, "app.exe", "C:\data.bin", True, 1000, Sec(s) + 1000, 2.0)
            Next
            a.Add(100, "app.exe", "C:\data.bin", False, 500, Sec(4))
            ' at second 5 the seconds 0-4 are complete: 5000 bytes written in 5 s
            Dim rows = a.Snapshot(Sec(5), False, "")
            Assert.Single(rows)
            Assert.Equal(1000.0, rows(0).WritePerSec)
            Assert.Equal(100.0, rows(0).ReadPerSec)
            Assert.Equal(5000L, rows(0).TotalWrite)
            Assert.Equal(500L, rows(0).TotalRead)
            Assert.Equal(6L, rows(0).Operations)
            Assert.Equal(2.0, rows(0).AvgResponseMs)
            ' long after, the rate drops to 0 but the totals stay
            Dim later = a.Snapshot(Sec(30), False, "")
            Assert.Equal(0.0, later(0).WritePerSec)
            Assert.Equal(5000L, later(0).TotalWrite)
        End Sub

        <Fact>
        Public Sub GroupsByProcessAndFilters()
            Dim a As New IoAggregator()
            a.Add(1, "a.exe", "C:\one.txt", True, 100, Sec(0))
            a.Add(1, "a.exe", "C:\two.txt", True, 300, Sec(0))
            a.Add(2, "b.exe", "D:\three.txt", False, 50, Sec(0))
            Dim byProc = a.Snapshot(Sec(1), True, "")
            Assert.Equal(2, byProc.Count)
            Dim pa = byProc.First(Function(r) r.Pid = 1)
            Assert.Equal(400L, pa.TotalWrite)
            Assert.Equal(2, pa.FileCount)
            Assert.Single(a.Snapshot(Sec(1), False, "three"))
            Assert.Equal(2, a.Snapshot(Sec(1), False, "A.EXE").Count)
            Assert.Single(a.Snapshot(Sec(1), False, "2"))
        End Sub

        <Fact>
        Public Sub ForgetsIdleRows()
            Dim a As New IoAggregator With {.ForgetAfterSeconds = 60}
            a.Add(1, "a.exe", "C:\x", True, 1, Sec(0))
            Assert.Single(a.Snapshot(Sec(59), False, ""))
            Assert.Empty(a.Snapshot(Sec(61), False, ""))
            Assert.Equal(0, a.Count)
        End Sub

        <Fact>
        Public Sub RecordingWritesOnlyNewActivity()
            Dim a As New IoAggregator()
            a.Add(1, "a.exe", "C:\x", True, 100, Sec(0))
            a.StartRecordingFromNow()
            Assert.Empty(a.TakeRecordingLines(DateTime.Now))
            a.Add(1, "a.exe", "C:\x", False, 40, Sec(1))
            a.Add(1, "a.exe", "C:\x", True, 60, Sec(1))
            Dim lines = a.TakeRecordingLines(New DateTime(2026, 12, 19, 9, 0, 0))
            Assert.Single(lines)
            Assert.Equal("2026-12-19 09:00:00,1,a.exe,C:\x,40,60", lines(0))
            Assert.Empty(a.TakeRecordingLines(DateTime.Now))
        End Sub

        <Fact>
        Public Sub CsvQuotesAndDefusesFormulas()
            Assert.Equal("plain", IoAggregator.Csv("plain"))
            Assert.Equal("""a,b""", IoAggregator.Csv("a,b"))
            Assert.Equal("""say """"hi""""""", IoAggregator.Csv("say ""hi"""))
            Assert.Equal("""'=cmd""", IoAggregator.Csv("=cmd"))
        End Sub

        <Fact>
        Public Sub FormatsBytes()
            Assert.Equal("512 B", IoAggregator.FormatBytes(512))
            Assert.Equal("1.00 KB", IoAggregator.FormatBytes(1024))
            Assert.Equal("10.0 MB", IoAggregator.FormatBytes(10L * 1024 * 1024))
            Assert.Equal("", IoAggregator.FormatRate(0))
            Assert.Equal("2.00 KB/s", IoAggregator.FormatRate(2048))
        End Sub
    End Class
End Namespace
