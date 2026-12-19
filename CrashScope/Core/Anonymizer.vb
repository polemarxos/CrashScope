Option Strict On

Imports System.Collections.Generic
Imports System.Linq
Imports System.Text.RegularExpressions

Namespace CrashScope

    ''' <summary>Replaces the user name, PC name and similar identifying words in text before it is shared with an AI.</summary>
    Public Class Anonymizer
        Private ReadOnly _rules As New List(Of Tuple(Of Regex, String))

        ''' <param name="userName">Windows user name (Environment.UserName)</param>
        ''' <param name="computerName">PC name (Environment.MachineName)</param>
        ''' <param name="extra">other words to hide (domain, full name...)</param>
        Public Sub New(userName As String, computerName As String, ParamArray extra As String())
            ' user profile folders always, whatever the name length: C:\Users\<name>\
            If Not String.IsNullOrWhiteSpace(userName) Then
                _rules.Add(Tuple.Create(New Regex("(\\Users\\)" & Regex.Escape(userName) & "(?=\\|$|\s|"")", RegexOptions.IgnoreCase), "$1<USER>"))
            End If
            Add(userName, "<USER>")
            Add(computerName, "<PC>")
            For Each w In If(extra, Array.Empty(Of String)())
                Add(w, "<HIDDEN>")
            Next
        End Sub

        Private Sub Add(word As String, replacement As String)
            If String.IsNullOrWhiteSpace(word) Then Return
            Dim w As String = word.Trim()
            ' very short names would replace parts of normal words - only their folder paths are hidden then
            If w.Length < 3 Then Return
            _rules.Add(Tuple.Create(New Regex("(?<![A-Za-z0-9])" & Regex.Escape(w) & "(?![A-Za-z0-9])", RegexOptions.IgnoreCase), replacement))
        End Sub

        Public Function Apply(text As String) As String
            If String.IsNullOrEmpty(text) Then Return If(text, "")
            Dim t As String = text
            For Each r In _rules
                t = r.Item1.Replace(t, r.Item2)
            Next
            Return t
        End Function
    End Class
End Namespace
