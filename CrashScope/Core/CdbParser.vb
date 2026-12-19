Option Strict On

Imports System.Collections.Generic
Imports System.Text.RegularExpressions

Namespace CrashScope

    ''' <summary>Reads the text that "cdb -z dump -c "!analyze -v"" prints and picks out the important fields.</summary>
    Public Module CdbParser

        Private ReadOnly KeyLine As New Regex("^([A-Z][A-Z0-9_]{2,}):\s*(.*)$", RegexOptions.Compiled)
        Private ReadOnly BugCheckLine As New Regex("BugCheck\s+([0-9A-Fa-f]+),\s*\{([^}]*)\}", RegexOptions.Compiled)
        Private ReadOnly CausedBy As New Regex("Probably caused by\s*:\s*(\S+)", RegexOptions.Compiled Or RegexOptions.IgnoreCase)
        Private ReadOnly ExcLine As New Regex("ExceptionCode:\s*([0-9A-Fa-f]{8})", RegexOptions.Compiled)
        Private ReadOnly NameHeader As New Regex("^([A-Z][A-Z0-9_]{4,})\s+\(([0-9A-Fa-f]+)\)\s*$", RegexOptions.Compiled)

        Public Function Fields(output As String) As Dictionary(Of String, String)
            Dim d As New Dictionary(Of String, String)(StringComparer.Ordinal)
            If output Is Nothing Then Return d
            For Each raw In output.Split({vbLf}, StringSplitOptions.None)
                Dim line As String = raw.TrimEnd(ChrW(13), " "c)
                Dim m = KeyLine.Match(line)
                If m.Success Then
                    Dim key As String = m.Groups(1).Value
                    Dim v As String = m.Groups(2).Value.Trim()
                    If v <> "" AndAlso Not d.ContainsKey(key) Then d(key) = v
                End If
            Next
            Return d
        End Function

        Public Function Parse(output As String) As CrashAnalysis
            Dim a As New CrashAnalysis With {.RawOutput = If(output, ""), .AnalyzedAt = DateTime.Now}
            Dim f = Fields(output)
            Dim v As String = Nothing

            If f.TryGetValue("BUGCHECK_CODE", v) Then a.BugCheckCode = BugCheckDb.NormalizeBugCheck(BugCheckDb.ParseCode(v))
            For i As Integer = 1 To 4
                If f.TryGetValue("BUGCHECK_P" & i, v) Then a.BugCheckArgs.Add(v.Replace("`", ""))
            Next
            Dim bc = BugCheckLine.Match(a.RawOutput)
            If bc.Success Then
                If a.BugCheckCode = 0UI Then a.BugCheckCode = BugCheckDb.NormalizeBugCheck(BugCheckDb.ParseCode(bc.Groups(1).Value))
                If a.BugCheckArgs.Count = 0 Then
                    For Each p In bc.Groups(2).Value.Split(","c)
                        a.BugCheckArgs.Add(p.Trim().Replace("`", ""))
                    Next
                End If
            End If

            ' the analysis starts with a header like "DPC_WATCHDOG_VIOLATION (133)"
            If a.BugCheckCode <> 0UI Then
                For Each raw In a.RawOutput.Split({vbLf}, StringSplitOptions.None)
                    Dim m = NameHeader.Match(raw.TrimEnd(ChrW(13), " "c))
                    If m.Success AndAlso BugCheckDb.NormalizeBugCheck(BugCheckDb.ParseCode(m.Groups(2).Value)) = a.BugCheckCode Then
                        a.BugCheckName = m.Groups(1).Value
                        Exit For
                    End If
                Next
                If a.BugCheckName = "" AndAlso f.TryGetValue("BUGCHECK_STR", v) AndAlso Not v.StartsWith("0x", StringComparison.OrdinalIgnoreCase) Then a.BugCheckName = v
            End If

            ' the exception record's code is what actually ended the program; EXCEPTION_CODE_STR can be the .NET
            ' exception inside it (e.g. 80131506 inside a fail-fast 80131623), so the record wins
            Dim em = ExcLine.Match(a.RawOutput)
            If em.Success Then a.ExceptionCode = BugCheckDb.ParseCode(em.Groups(1).Value)
            If a.ExceptionCode = 0UI AndAlso f.TryGetValue("EXCEPTION_CODE_STR", v) Then a.ExceptionCode = BugCheckDb.ParseCode(v)
            ' kernel crashes also print an exception code - only keep it for app crashes
            If a.BugCheckCode <> 0UI Then a.ExceptionCode = 0UI

            If f.TryGetValue("MODULE_NAME", v) Then a.ModuleName = v
            If f.TryGetValue("IMAGE_NAME", v) Then a.ImageName = v
            If f.TryGetValue("PROCESS_NAME", v) Then a.ProcessName = v
            If f.TryGetValue("SYMBOL_NAME", v) Then a.SymbolName = v
            If f.TryGetValue("FAILURE_BUCKET_ID", v) Then a.FailureBucket = v
            If f.TryGetValue("OSBUILD", v) Then a.OsBuild = v
            If a.OsBuild = "" AndAlso f.TryGetValue("OS_VERSION", v) Then a.OsBuild = v

            Dim cb = CausedBy.Match(a.RawOutput)
            If cb.Success Then a.ProbablyCausedBy = cb.Groups(1).Value.Trim()

            ' without matching symbols the debugger renames modules, e.g. "ntdll.wrong.symbols.dll"
            a.ImageName = CleanName(a.ImageName)
            a.ModuleName = CleanName(a.ModuleName)
            a.ProcessName = CleanName(a.ProcessName)
            a.ProbablyCausedBy = CleanName(a.ProbablyCausedBy)
            ' "Unknown_Image" / "Unknown_Module" are the debugger saying it doesn't know
            If a.ImageName.StartsWith("Unknown", StringComparison.OrdinalIgnoreCase) Then a.ImageName = ""
            If a.ModuleName.StartsWith("Unknown", StringComparison.OrdinalIgnoreCase) Then a.ModuleName = ""
            Return a
        End Function

        Public Function CleanName(n As String) As String
            If String.IsNullOrEmpty(n) Then Return If(n, "")
            Return n.Replace(".wrong.symbols", "").Replace("_wrong_symbols", "")
        End Function

        ''' <summary>
        ''' Fills in what the debugger output lacks from the dump header (read directly from the file), and prefers the
        ''' header's program: the debugger can name a dll as the "process" when symbols are missing.
        ''' </summary>
        Public Sub MergeHeader(a As CrashAnalysis, h As CrashAnalysis, isKernel As Boolean, fileHint As String)
            If h IsNot Nothing Then
                If a.BugCheckCode = 0UI AndAlso h.BugCheckCode <> 0UI Then
                    a.BugCheckCode = h.BugCheckCode
                    If a.BugCheckArgs.Count = 0 Then a.BugCheckArgs.AddRange(h.BugCheckArgs)
                End If
                If Not isKernel Then
                    If a.ExceptionCode = 0UI Then a.ExceptionCode = h.ExceptionCode
                    If h.ProcessName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) AndAlso
                       Not a.ProcessName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) Then a.ProcessName = h.ProcessName
                    If a.ProcessName = "" Then a.ProcessName = h.ProcessName
                    If a.ProcessPath = "" Then a.ProcessPath = h.ProcessPath
                    If a.ImageName = "" AndAlso a.ProbablyCausedBy = "" Then a.ImageName = h.ImageName
                    If a.ModulePath = "" AndAlso h.ModulePath <> "" AndAlso
                       IO.Path.GetFileName(h.ModulePath.Replace("\", "/")).Equals(a.Culprit, StringComparison.OrdinalIgnoreCase) Then a.ModulePath = h.ModulePath
                End If
            End If
            If Not isKernel AndAlso Not a.ProcessName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) AndAlso
               If(fileHint, "").EndsWith(".exe", StringComparison.OrdinalIgnoreCase) Then a.ProcessName = fileHint
        End Sub

        ''' <summary>True when the output says symbols could not be loaded for the kernel (analysis will be weaker).</summary>
        Public Function SymbolsMissing(output As String) As Boolean
            If output Is Nothing Then Return False
            Return output.Contains("Kernel symbols are WRONG") OrElse output.Contains(".wrong.symbols") OrElse output.Contains("Symbols can not be loaded") OrElse
                   output.Contains("Your debugger is not using the correct symbols")
        End Function
    End Module
End Namespace
