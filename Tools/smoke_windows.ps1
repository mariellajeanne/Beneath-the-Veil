param([ValidateRange(5, 60)][int]$Seconds = 30)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$executable = (Resolve-Path (Join-Path $project 'Builds/WindowsRelease/BeneathTheVeil.exe')).Path
$releaseDirectory = Split-Path $executable
New-Item -ItemType Directory -Path (Join-Path $project 'Logs') -Force | Out-Null
$log = Join-Path $project ('Logs/WindowsReleaseSmoke_{0}.log' -f (Get-Date -Format 'yyyyMMdd_HHmmss_fff'))
$player = $null
$playerStartedAt = $null
$clientSize = $null
$ownedHandlers = @{}

if (-not ('BtvSmoke.NativeWindows' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
namespace BtvSmoke
{
    public static class NativeWindows
    {
        private delegate bool WindowCallback(IntPtr window, IntPtr state);
        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr state);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out Rect rect);
        public static string ClientSize(int processId)
        {
            int width = 0, height = 0;
            EnumWindows(delegate(IntPtr window, IntPtr state)
            {
                uint owner; Rect rect;
                GetWindowThreadProcessId(window, out owner);
                if (owner == processId && GetClientRect(window, out rect))
                {
                    int w = rect.Right - rect.Left, h = rect.Bottom - rect.Top;
                    if ((long)w * h > (long)width * height) { width = w; height = h; }
                }
                return true;
            }, IntPtr.Zero);
            return width > 0 && height > 0 ? width + "x" + height : null;
        }
    }
}
"@
}

function Close-OwnedProcess([int]$ProcessId, [string]$ExpectedPath, [datetime]$StartedAt) {
    $process = Get-Process -Id $ProcessId -ErrorAction SilentlyContinue
    if ($null -eq $process) { return }
    if ($process.Path -ne $ExpectedPath -or $process.StartTime -ne $StartedAt) {
        throw "Process identity changed for PID $ProcessId; refusing to close an unrelated process."
    }
    if (-not $process.CloseMainWindow() -or -not $process.WaitForExit(3000)) {
        Stop-Process -Id $ProcessId -Force
        if (-not $process.WaitForExit(5000)) { throw "Owned process $ProcessId did not exit." }
    }
}

try {
    $arguments = @('-batchmode', '-screen-width', '1280', '-screen-height', '720',
        '-screen-fullscreen', '0', '-logFile', ('"' + $log + '"'))
    $player = Start-Process -FilePath $executable -ArgumentList $arguments -WorkingDirectory $releaseDirectory -WindowStyle Hidden -PassThru
    $playerStartedAt = $player.StartTime
    Write-Output "Smoke player PID: $($player.Id). Fresh log: $log"
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt $Seconds) {
        $player.Refresh()
        if ($player.HasExited) { throw "Player exited early with code $($player.ExitCode). See $log" }
        $measuredSize = [BtvSmoke.NativeWindows]::ClientSize($player.Id)
        if ($measuredSize) { $clientSize = $measuredSize }
        Start-Sleep -Milliseconds 250
    }
}
finally {
    # Record exact child identities before closing the parent, even when startup fails.
    try {
        if ($null -ne $player) {
            $handlerPath = Join-Path $releaseDirectory 'UnityCrashHandler64.exe'
            foreach ($handler in (Get-CimInstance Win32_Process -Filter "Name = 'UnityCrashHandler64.exe'")) {
                if ($handler.ParentProcessId -eq $player.Id -and $handler.ExecutablePath -eq $handlerPath -and
                    $handler.CreationDate -ge $playerStartedAt) {
                    $process = Get-Process -Id $handler.ProcessId -ErrorAction SilentlyContinue
                    if ($process) { $ownedHandlers[$handler.ProcessId] = $process.StartTime }
                }
            }
        }
    }
    finally {
        try {
            if ($null -ne $player -and $null -ne $playerStartedAt) {
                Close-OwnedProcess $player.Id $executable $playerStartedAt
            }
        }
        finally {
            foreach ($handlerId in @($ownedHandlers.Keys)) {
                Close-OwnedProcess $handlerId (Join-Path $releaseDirectory 'UnityCrashHandler64.exe') $ownedHandlers[$handlerId]
            }
        }
    }
}

if (-not (Test-Path -LiteralPath $log)) { throw 'The player produced no startup log.' }
if (-not $clientSize) { throw "Could not measure the player's actual client dimensions. See $log" }
$errors = Select-String -LiteralPath $log -Pattern '\w+Exception:|Shader error|Fallback shader used|Failed to load assembly|Missing script'
if ($errors) {
    $errors | ForEach-Object { Write-Output $_.Line }
    throw "Startup smoke test found runtime/script/shader errors. See $log"
}
Write-Output "PASS: $Seconds-second startup smoke; actual client $clientSize; no matching runtime/script/shader errors. Owned player and crash handler closed. Log: $log"
