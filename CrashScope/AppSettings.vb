Option Strict On

Imports System.IO
Imports System.Text.Json

Namespace CrashScope

    ''' <summary>Settings, saved in %AppData%\CrashScope\settings.json.</summary>
    Public Class AppSettings
        Public Property Theme As Integer = 0                 ' 0 follow Windows, 1 light, 2 dark
        Public Property EventDays As Integer = 30            ' how far back the event log is read
        Public Property MinutesBeforeCrash As Integer = 10
        Public Property CheckForUpdates As Boolean = True
        Public Property AnonymizeAi As Boolean = True
        Public Property LiveMode As Integer = 0              ' 0 disk (like Resource Monitor), 1 all file access
        Public Property LiveByProcess As Boolean = False
        Public Property LiveHideMicrosoft As Boolean = False

        Public Shared Function DataFolder() As String
            Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CrashScope")
        End Function

        Private Shared Function FilePath() As String
            Return Path.Combine(DataFolder(), "settings.json")
        End Function

        Public Shared Function Load() As AppSettings
            Try
                If File.Exists(FilePath()) Then
                    Dim s = JsonSerializer.Deserialize(Of AppSettings)(File.ReadAllText(FilePath()))
                    If s IsNot Nothing Then
                        s.EventDays = Math.Max(1, Math.Min(365, s.EventDays))
                        s.MinutesBeforeCrash = Math.Max(1, Math.Min(120, s.MinutesBeforeCrash))
                        Return s
                    End If
                End If
            Catch ex As Exception
                Log.Write("Could not read settings", ex)
            End Try
            Return New AppSettings()
        End Function

        Public Sub Save()
            Try
                Directory.CreateDirectory(DataFolder())
                File.WriteAllText(FilePath(), JsonSerializer.Serialize(Me, New JsonSerializerOptions With {.WriteIndented = True}))
            Catch ex As Exception
                Log.Write("Could not save settings", ex)
            End Try
        End Sub
    End Class
End Namespace
