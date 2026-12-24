Option Strict On

Imports System.Globalization

Namespace CrashScope

    ''' <summary>Number formatting used across the app.</summary>
    Public Module Fmt

        ''' <summary>512 B, 1.00 KB, 10.0 MB, 120 GB...</summary>
        Public Function Bytes(n As Long) As String
            If n < 1024 Then Return n.ToString(CultureInfo.InvariantCulture) & " B"
            Dim units = New String() {"KB", "MB", "GB", "TB"}
            Dim v As Double = n
            Dim i As Integer = -1
            Do
                v /= 1024.0
                i += 1
            Loop While v >= 1024.0 AndAlso i < units.Length - 1
            Return v.ToString(If(v >= 100, "0", If(v >= 10, "0.0", "0.00")), CultureInfo.InvariantCulture) & " " & units(i)
        End Function
    End Module
End Namespace
