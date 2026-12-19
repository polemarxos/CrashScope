Option Strict On

Imports System.Diagnostics
Imports System.IO
Imports System.Windows.Forms

Namespace CrashScope

    ''' <summary>Runs or opens what a fix button stands for. Repairs and tests are confirmed first.</summary>
    Public Module FixRunner

        Private Function Sys32(file As String) As String
            Return Path.Combine(Environment.SystemDirectory, file)
        End Function

        Private Sub Shell(target As String, Optional args As String = "")
            Dim psi As New ProcessStartInfo(target) With {.UseShellExecute = True}
            If args <> "" Then psi.Arguments = args
            Process.Start(psi)
        End Sub

        ''' <summary>A console window that runs a command and stays open so the result can be read.</summary>
        Private Sub Console(title As String, command As String)
            Dim psi As New ProcessStartInfo(Sys32("cmd.exe"), "/k ""title " & title & " & " & command & """") With {
                .UseShellExecute = False, .WorkingDirectory = Environment.SystemDirectory}
            Process.Start(psi)
        End Sub

        Private Function Confirm(owner As IWin32Window, text As String) As Boolean
            Return MessageBox.Show(owner, text, "CrashScope", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) = DialogResult.OK
        End Function

        Public Sub Run(owner As IWin32Window, fix As FixButton)
            Try
                Select Case fix.Action
                    Case FixAction.Sfc
                        If Confirm(owner, "This opens a window that runs System File Checker (sfc /scannow). It checks all Windows system files and repairs damaged ones." &
                                   vbCrLf & vbCrLf & "It takes 10-30 minutes. You can keep using the PC. Start it now?") Then
                            Console("System File Checker", Sys32("sfc.exe") & " /scannow")
                        End If
                    Case FixAction.Dism
                        If Confirm(owner, "This opens a window that runs DISM /Online /Cleanup-Image /RestoreHealth. It repairs the Windows image that SFC uses, downloading good copies from Windows Update." &
                                   vbCrLf & vbCrLf & "It takes 10-30 minutes and needs the internet. Run SFC again afterwards. Start it now?") Then
                            Console("DISM repair", Sys32("dism.exe") & " /Online /Cleanup-Image /RestoreHealth")
                        End If
                    Case FixAction.CheckDisk
                        Dim drive As String = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd("\"c)
                        If Confirm(owner, "This opens a window that runs chkdsk " & drive & " /scan. It checks the file system on " & drive & " while Windows keeps running, and tells you if a repair at restart is needed." &
                                   vbCrLf & vbCrLf & "Also check the drive's health (SMART) with the drive maker's tool. Start the check now?") Then
                            Console("Check disk " & drive, Sys32("chkdsk.exe") & " " & drive & " /scan")
                        End If
                    Case FixAction.MemoryTest
                        If Confirm(owner, "This opens Windows Memory Diagnostic. It tests the RAM after a restart (you choose when to restart in the next window). Save your work first." &
                                   vbCrLf & vbCrLf & "For a more thorough test, MemTest86 from a USB stick finds more errors. Open Windows Memory Diagnostic?") Then
                            Shell(Sys32("mdsched.exe"))
                        End If
                    Case FixAction.WindowsUpdate : Shell("ms-settings:windowsupdate")
                    Case FixAction.OptionalUpdates : Shell("ms-settings:windowsupdate-optionalupdates")
                    Case FixAction.DeviceManager : Shell(Sys32("mmc.exe"), "devmgmt.msc")
                    Case FixAction.PowerOptions : Shell(Sys32("control.exe"), "powercfg.cpl")
                    Case FixAction.ReliabilityMonitor : Shell(Sys32("perfmon.exe"), "/rel")
                    Case FixAction.EventViewer : Shell(Sys32("mmc.exe"), "eventvwr.msc")
                    Case FixAction.StartupRecovery : Shell(Sys32("SystemPropertiesAdvanced.exe"))
                    Case FixAction.StorageSettings : Shell("ms-settings:storagesense")
                    Case FixAction.AppsSettings : Shell("ms-settings:appsfeatures")
                    Case FixAction.DriverDownload, FixAction.OpenUrl
                        If fix.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) Then Shell(fix.Url)
                End Select
            Catch ex As Exception
                Log.Write("Fix action " & fix.Action.ToString() & " failed", ex)
                MessageBox.Show(owner, "Could not start this: " & ex.Message, "CrashScope", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End Try
        End Sub

        Public Sub OpenUrl(url As String)
            Try
                If url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) Then Shell(url)
            Catch ex As Exception
                Log.Write("Could not open " & url, ex)
            End Try
        End Sub

        <Runtime.InteropServices.DllImport("shell32.dll", CharSet:=Runtime.InteropServices.CharSet.Unicode)>
        Private Function SHObjectProperties(hwnd As IntPtr, type As Integer, name As String, page As String) As Boolean
        End Function

        ''' <summary>The Explorer "Properties" window of a file (details, digital signatures...).</summary>
        Public Sub ShowProperties(owner As IWin32Window, file As String)
            If String.IsNullOrEmpty(file) OrElse Not IO.File.Exists(file) Then Return
            Try
                SHObjectProperties(If(owner Is Nothing, IntPtr.Zero, owner.Handle), 2, file, Nothing)   ' 2 = SHOP_FILEPATH
            Catch ex As Exception
                Log.Write("Could not show properties of " & file, ex)
            End Try
        End Sub

        Public Sub OpenFolder(folder As String)
            Try
                If IO.Directory.Exists(folder) Then Process.Start(New ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), """" & folder & """") With {.UseShellExecute = False})
            Catch ex As Exception
                Log.Write("Could not open " & folder, ex)
            End Try
        End Sub

        Public Sub ShowInExplorer(file As String)
            Try
                Process.Start(New ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "/select,""" & file & """") With {.UseShellExecute = False})
            Catch ex As Exception
                Log.Write("Could not show " & file, ex)
            End Try
        End Sub
    End Module
End Namespace
