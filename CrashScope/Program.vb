Option Strict On

Imports System.Runtime.InteropServices
Imports System.Threading
Imports System.Windows.Forms

' every DllImport of this program looks only in the Windows system folder
<Assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)>

Namespace CrashScope
    Public Module Program

        <STAThread>
        Public Sub Main(args As String())
            Dim createdNew As Boolean = False
            Using mtx As New Mutex(True, "Global\CrashScope_SingleInstance", createdNew)
                If Not createdNew Then
                    MessageBox.Show("CrashScope is already running.", "CrashScope", MessageBoxButtons.OK, MessageBoxIcon.Information)
                    Return
                End If
                Try
                    IO.Directory.SetCurrentDirectory(IO.Path.GetDirectoryName(Environment.ProcessPath))
                Catch
                End Try
                Application.SetHighDpiMode(HighDpiMode.SystemAware)
                Application.EnableVisualStyles()
                Application.SetCompatibleTextRenderingDefault(False)
                AddHandler Application.ThreadException, Sub(s, e)
                                                            Log.Write("Unhandled error", e.Exception)
                                                            MessageBox.Show("Something went wrong: " & e.Exception.Message & vbCrLf & vbCrLf & "Details are in " & IO.Path.Combine(AppSettings.DataFolder(), "app.log"),
                                                                            "CrashScope", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                                                        End Sub
                UiTheme.SetMode(CType(AppSettings.Load().Theme, ThemeMode))
                ' --theme dark|light (used by the self-test to check both looks)
                Dim t As Integer = Array.FindIndex(args, Function(a) a.Equals("--theme", StringComparison.OrdinalIgnoreCase))
                If t >= 0 AndAlso t + 1 < args.Length Then UiTheme.SetMode(If(args(t + 1).Equals("dark", StringComparison.OrdinalIgnoreCase), ThemeMode.Dark, ThemeMode.Light))
                Dim form As New MainForm()
                ' --selftest <folder>: used by the CI screenshot workflow
                Dim i As Integer = Array.FindIndex(args, Function(a) a.Equals("--selftest", StringComparison.OrdinalIgnoreCase))
                If i >= 0 AndAlso i + 1 < args.Length Then form.SelfTestDir = IO.Path.GetFullPath(args(i + 1))
                Application.Run(form)
            End Using
        End Sub
    End Module
End Namespace
