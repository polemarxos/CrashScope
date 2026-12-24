Option Strict On


Imports Xunit

Namespace CrashScope

    Public Class SearchTests

        Private Shared Function Dump() As DumpFile
            Return New DumpFile With {
                .Path = "C:\Windows\Minidump\122426-01.dmp", .Kind = DumpKind.KernelMini, .Created = New DateTime(2026, 12, 18, 21, 5, 0), .Size = 2048,
                .Analysis = New CrashAnalysis With {.BugCheckCode = &H116UI, .BugCheckName = "VIDEO_TDR_FAILURE", .ModuleName = "nvlddmkm",
                                                    .ImageName = "nvlddmkm.sys", .DriverVendor = "NVIDIA", .Title = "The graphics driver stopped responding",
                                                    .RawOutput = "FAILURE_BUCKET_ID:  0x116_IMAGE_nvlddmkm.sys"}}
        End Function

        Private Shared Function Finding() As EventFinding
            Dim f As New EventFinding With {.Title = "Disk errors", .Category = "Disk", .Severity = Severity.Warning, .Explanation = "A disk had problems."}
            f.Events.Add(New LogEvent With {.LogName = "System", .Provider = "disk", .EventId = 153, .Level = 3, .Time = New DateTime(2026, 12, 20, 9, 0, 0),
                                            .Message = "The IO operation at logical block address 0x1234 for Disk 1 was retried."})
            Return f
        End Function

        <Fact>
        Public Sub EmptySearchMatchesEverything()
            Assert.True(Search.Matches(Dump(), ""))
            Assert.True(Search.Matches(Finding(), "   "))
            Assert.Empty(Search.Words(Nothing))
        End Sub

        <Fact>
        Public Sub CrashMatchesAnyFieldAnyCase()
            Assert.True(Search.Matches(Dump(), "nvidia"))
            Assert.True(Search.Matches(Dump(), "0x116"))
            Assert.True(Search.Matches(Dump(), "00000116"))
            Assert.True(Search.Matches(Dump(), "video_tdr"))
            Assert.True(Search.Matches(Dump(), "2026-12-18"))
            Assert.True(Search.Matches(Dump(), "FAILURE_BUCKET"))
            Assert.True(Search.Matches(Dump(), "minidump"))
        End Sub

        <Fact>
        Public Sub EveryWordMustAppear()
            Assert.True(Search.Matches(Dump(), "graphics nvidia"))
            Assert.True(Search.Matches(Dump(), "NVIDIA   Graphics"))
            Assert.False(Search.Matches(Dump(), "nvidia chrome"))
            Assert.True(Search.Matches(Dump(), """nvidia"""))
        End Sub

        <Fact>
        Public Sub CrashWithoutAnalysisStillSearchable()
            Dim d As New DumpFile With {.Path = "C:\CrashDumps\chrome.exe.1234.dmp", .Kind = DumpKind.App, .Hint = "chrome.exe"}
            Assert.True(Search.Matches(d, "chrome"))
            Assert.False(Search.Matches(d, "nvidia"))
        End Sub

        <Fact>
        Public Sub EventsMatchTitleAndFullText()
            Assert.True(Search.Matches(Finding(), "disk"))
            Assert.True(Search.Matches(Finding(), "153"))
            Assert.True(Search.Matches(Finding(), "retried block"))
            Assert.True(Search.Matches(Finding(), "warning"))
            Assert.False(Search.Matches(Finding(), "kernel-power"))
        End Sub

        <Fact>
        Public Sub TimelineMatches()
            Dim i As New TimelineItem With {.Time = New DateTime(2026, 12, 1), .Kind = TimelineKind.AppCrash, .Title = "chrome.exe crashed", .Source = "Application Error"}
            Assert.True(Search.Matches(i, "chrome"))
            Assert.False(Search.Matches(i, "steam"))
        End Sub

        <Fact>
        Public Sub BytesFormat()
            Assert.Equal("512 B", Fmt.Bytes(512))
            Assert.Equal("1.00 KB", Fmt.Bytes(1024))
            Assert.Equal("10.0 MB", Fmt.Bytes(10L * 1024 * 1024))
            Assert.Equal("120 GB", Fmt.Bytes(120L * 1024 * 1024 * 1024))
        End Sub
    End Class
End Namespace
