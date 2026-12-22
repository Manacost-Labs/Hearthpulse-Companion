<#
Installs a previous release's setup, upgrades it with the new one, starts the app and uninstalls it, the way a player's
PC goes through it. For a throwaway Windows machine (the "Upgrade from the previous release" job of a trial release run):
it writes to the current user's install folder and registry, so it refuses to run outside GitHub Actions.

  check_install.ps1 -Previous <setup.exe> -Setup <setup.exe> -Manifest <Hearthpulse-Files-V-win-x64.json> -Shots <folder>
#>
param(
    [Parameter(Mandatory)][string]$Previous,
    [Parameter(Mandatory)][string]$Setup,
    [Parameter(Mandatory)][string]$Manifest,
    [Parameter(Mandatory)][string]$Shots,
    [int]$Starts = 5
)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Only for a throwaway CI machine: this installs and removes Hearthpulse.' }

Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class Shell
{
    public delegate bool Visit(IntPtr window, IntPtr state);
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct IconId { public uint Size; public IntPtr Window; public uint Id; public Guid Guid; }
    [DllImport("user32.dll")] public static extern bool EnumWindows(Visit visit, IntPtr state);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr window, StringBuilder text, int size);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
    [DllImport("shell32.dll")] public static extern int Shell_NotifyIconGetRect(ref IconId id, out Rect rect);

    /// Windows of a process: "handle|visible|width|height|title".
    public static string[] Windows(int process)
    {
        var found = new System.Collections.Generic.List<string>();
        EnumWindows((window, _) =>
        {
            uint owner; GetWindowThreadProcessId(window, out owner);
            if (owner == process)
            {
                Rect r; GetWindowRect(window, out r);
                var text = new StringBuilder(200); GetWindowText(window, text, 200);
                found.Add((long)window + "|" + IsWindowVisible(window) + "|" + (r.R - r.L) + "|" + (r.B - r.T) + "|" + text);
            }
            return true;
        }, IntPtr.Zero);
        return found.ToArray();
    }

    public static int TrayIcon(IntPtr window)
    {
        var id = new IconId { Window = window, Id = 1 };
        id.Size = (uint)Marshal.SizeOf(typeof(IconId));
        Rect r; return Shell_NotifyIconGetRect(ref id, out r);
    }
}
'@

$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Hearthpulse'
New-Item -ItemType Directory -Force $Shots | Out-Null

function Get-AppWindow([int]$Process) {
    [Shell]::Windows($Process) | ForEach-Object {
        $handle, $visible, $width, $height, $title = $_ -split '\|', 5
        [pscustomobject]@{ Handle = [IntPtr][long]$handle; Visible = $visible -eq 'True'; Width = [int]$width; Height = [int]$height; Title = $title }
    }
}

function Wait-Until([scriptblock]$Condition, [int]$Seconds, [string]$What) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while (-not (& $Condition)) {
        if ($watch.Elapsed.TotalSeconds -gt $Seconds) { throw "$What did not happen in $Seconds s" }
        Start-Sleep -Milliseconds 20
    }
}

function Save-Screen([string]$Name) {
    $area = [Windows.Forms.SystemInformation]::VirtualScreen
    $image = [Drawing.Bitmap]::new($area.Width, $area.Height)
    $graphics = [Drawing.Graphics]::FromImage($image)
    $graphics.CopyFromScreen($area.Location, [Drawing.Point]::Empty, $area.Size)
    $image.Save((Join-Path $Shots "$Name.png"))
    $graphics.Dispose(); $image.Dispose()
}

function Install([string]$File) {
    $run = Start-Process $File '/S' -PassThru -Wait
    if ($run.ExitCode -ne 0) { throw "$File ended with $($run.ExitCode)" }
    $script:folder = (Get-ItemProperty $key).InstallLocation
    Write-Host "Installed $((Get-ItemProperty $key).DisplayVersion) into $folder"
}

# Milliseconds from the start of the process to its main window, the median of the starts after the first (cold) one.
function Measure-Start([string]$Name) {
    $times = foreach ($i in 0..$Starts) {
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $app = Start-Process (Join-Path $folder 'Hearthpulse.exe') -PassThru
        Wait-Until { $app.HasExited -or (Get-AppWindow $app.Id | Where-Object { $_.Visible -and $_.Width -gt 400 -and $_.Height -gt 300 }) } 90 'The main window'
        if ($app.HasExited) { throw "The app ended with $($app.ExitCode) before its window" }
        $watch.ElapsedMilliseconds
        if ($i -eq $Starts) { Start-Sleep 6; Save-Screen $Name }
        Stop-Process $app -Force; $app.WaitForExit()
    }
    $rest = @($times | Select-Object -Skip 1 | Sort-Object)
    Write-Host "$Name, ms to the main window: first $($times[0]), then $($rest -join ', '); median $($rest[[int][Math]::Floor($rest.Count / 2)])"
}

Install $Previous
$old = Get-ChildItem $folder -Recurse -File | ForEach-Object { [IO.Path]::GetRelativePath($folder, $_.FullName).Replace('\', '/') }
Measure-Start 'previous'

Install $Setup
$files = (Get-Content $Manifest -Raw | ConvertFrom-Json).files
$names = [Collections.Generic.HashSet[string]]::new([string[]]$files.path, [StringComparer]::OrdinalIgnoreCase)
foreach ($file in $files) {
    $path = Join-Path $folder $file.path
    if (-not (Test-Path -LiteralPath $path) -or (Get-FileHash -LiteralPath $path).Hash -ne $file.sha256) { throw "$($file.path) is not what the setup carries" }
}
$now = Get-ChildItem $folder -Recurse -File | ForEach-Object { [IO.Path]::GetRelativePath($folder, $_.FullName).Replace('\', '/') }
$extra = @($now | Where-Object { -not $names.Contains($_) })
Write-Host "After the upgrade: $($now.Count) files (before $($old.Count)), $((Get-ChildItem $folder -Recurse -File | Measure-Object Length -Sum).Sum) bytes; not in the manifest: $($extra -join ', ')"
$left = @($extra | Where-Object { $_ -notmatch '^uninstall' })
if ($left) { throw "The upgrade left files of the previous version: $($left -join ', ')" }
Measure-Start 'upgraded'

$app = Start-Process (Join-Path $folder 'Hearthpulse.exe') -PassThru
Wait-Until { Get-AppWindow $app.Id | Where-Object Title -EQ 'Hearthpulse tray' } 90 'The tray window'
$tray = (Get-AppWindow $app.Id | Where-Object Title -EQ 'Hearthpulse tray').Handle
Wait-Until { [Shell]::TrayIcon($tray) -ge 0 } 30 'The icon in the notification area'
Write-Host 'The icon is in the notification area'
Start-Sleep 6
$before = @(Get-AppWindow $app.Id | Where-Object Visible).Handle
if (-not [Shell]::PostMessage($tray, 0x0400 + 1024, [IntPtr]1, [IntPtr]0x0205)) { throw 'The click did not reach the tray window' } # a right click
Start-Sleep 1
Save-Screen 'tray-menu'
Get-AppWindow $app.Id | Format-Table | Out-String | Write-Host
Wait-Until { Get-AppWindow $app.Id | Where-Object { $_.Visible -and $_.Width -gt 60 -and $_.Handle -notin $before } } 10 'The tray menu'
Write-Host 'A right click opens the menu'
Stop-Process $app -Force; $app.WaitForExit()

$log = Join-Path $env:APPDATA 'Hearthpulse\hearthpulse.log'
$missing = Select-String -Path $log -Pattern 'FileNotFoundException|DllNotFoundException|TypeLoadException|FileLoadException'
if ($missing) { throw "The app missed a file: $($missing[0].Line)" }

$uninstaller = Get-ChildItem $folder -Filter 'uninstall*.exe' | Select-Object -First 1
Start-Process $uninstaller.FullName '/S' -Wait
# The uninstaller goes on from a copy in the temp folder.
Wait-Until { -not (Test-Path $folder) -and -not (Test-Path $key) } 60 'The removal of the app folder'
Write-Host 'Uninstalled: the folder and the registry key are gone'
