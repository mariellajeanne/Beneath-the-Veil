param(
    [ValidateSet('Install','EditMode','PlayMode','Validate','Release')]
    [string]$Action = 'EditMode',
    [string]$Unity = 'C:\Program Files\Unity\Hub\Editor\6000.3.9f1\Editor\Unity.exe'
)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not (Test-Path -LiteralPath $Unity)) { throw "Unity 6000.3.9f1 was not found at $Unity" }
New-Item -ItemType Directory -Path (Join-Path $project 'Logs') -Force | Out-Null
$log = Join-Path $project "Logs/Final_$Action.log"
$arguments = @('-batchmode','-projectPath',('"' + $project + '"'),'-logFile',('"' + $log + '"'))
switch ($Action) {
    'Install' { $arguments += @('-nographics','-executeMethod','BeneathTheVeil.EditorTools.ProductionInstaller.Install') }
    'Validate' { $arguments += @('-nographics','-executeMethod','BeneathTheVeil.EditorTools.BatchCommands.Validate') }
    'Release' { $arguments += @('-executeMethod','BeneathTheVeil.EditorTools.BatchCommands.BuildWindowsRelease') }
    default {
        $arguments += @('-runTests','-testPlatform',$Action,'-testResults',('"' + (Join-Path $project "Logs/Final_$Action.xml") + '"'))
        if ($Action -eq 'EditMode') { $arguments += '-nographics' }
    }
}
Write-Output "Running $Action. Close any editor using this project first."
$process = Start-Process -FilePath $Unity -ArgumentList $arguments -WorkingDirectory $project -WindowStyle Hidden -PassThru
$process.WaitForExit()
Write-Output "Unity exit code: $($process.ExitCode). Log: $log"
exit $process.ExitCode
