Option Strict On

Imports System.Collections.Generic
Imports System.Threading
Imports System.Threading.Tasks

Namespace CrashScope

    ''' <summary>Everything CrashScope has loaded, shared by the pages. Changed events are raised on the UI thread.</summary>
    Public Class AppState
        Public Property Settings As AppSettings = AppSettings.Load()
        Public Property Dumps As New List(Of DumpFile)
        Public Property KeyEvents As New List(Of LogEvent)
        Public Property Findings As New List(Of EventFinding)
        Public Property Reliability As New List(Of ReliabilityRecord)
        Public Property SystemInfo As String = ""
        Public Property DumpsLoaded As Boolean
        Public Property EventsLoaded As Boolean

        Public Event DumpsChanged As EventHandler
        Public Event EventsChanged As EventHandler
        Public Event ReliabilityChanged As EventHandler

        Public Async Function LoadDumpsAsync() As Task
            Dim list = Await Task.Run(Function() DumpScanner.Scan())
            Dumps = list
            DumpsLoaded = True
            RaiseEvent DumpsChanged(Me, EventArgs.Empty)
        End Function

        Public Async Function LoadEventsAsync() As Task
            Dim days As Integer = Settings.EventDays
            Dim evs = Await Task.Run(Function() EventReader.ReadKeyEvents(days, CancellationToken.None))
            KeyEvents = evs
            Findings = EventKnowledge.Analyze(evs)
            EventsLoaded = True
            RaiseEvent EventsChanged(Me, EventArgs.Empty)
        End Function

        Public Async Function LoadReliabilityAsync() As Task
            Dim days As Integer = Settings.EventDays
            Reliability = Await Task.Run(Function()
                                             Dim r = SystemQueries.ReadReliability(days)
                                             If r.Count = 0 Then r = EventReader.ReadInstalls(days, CancellationToken.None)
                                             Return r
                                         End Function)
            RaiseEvent ReliabilityChanged(Me, EventArgs.Empty)
        End Function

        Public Async Function LoadSystemInfoAsync() As Task
            SystemInfo = Await Task.Run(Function() SystemQueries.Describe())
        End Function

        ''' <summary>Tells the pages that one dump's analysis changed.</summary>
        Public Sub NotifyDumpsChanged()
            RaiseEvent DumpsChanged(Me, EventArgs.Empty)
        End Sub

        Public Function Overall(ByRef reasons As List(Of String)) As Verdict
            Return Explainer.Overall(Dumps, Findings, reasons)
        End Function
    End Class
End Namespace
