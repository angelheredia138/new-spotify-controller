<#
.SYNOPSIS
    Publishes the Discord agent and registers it to start at logon.

.DESCRIPTION
    1. Publishes a self-contained single-file build to %LOCALAPPDATA%\DiscordAgent\bin.
    2. Copies appsettings.Local.json (client secret, Pi URL, agent token) next to it.
    3. Runs --authorize if there is no stored Discord grant yet (approve the dialog in Discord).
    4. Registers a Scheduled Task that starts the agent at logon, as you, restarting on failure.

    Deliberately NOT a Windows Service: services run as LocalSystem in session 0, and
    Discord's IPC pipe belongs to your interactive session. A service cannot open it.

    Run from a normal (non-elevated) PowerShell, as the Windows user who runs Discord.

.PARAMETER Uninstall
    Stops the agent, removes the Scheduled Task and the published binaries. The stored
    grant and logs in %LOCALAPPDATA%\DiscordAgent are kept unless -Purge is also given.

.PARAMETER Purge
    With -Uninstall, also deletes the stored grant, key ring and logs.

.EXAMPLE
    .\install-agent.ps1
.EXAMPLE
    .\install-agent.ps1 -Uninstall -Purge
#>
[CmdletBinding()]
param(
    [switch]$Uninstall,
    [switch]$Purge
)

$ErrorActionPreference = 'Stop'

$TaskName   = 'DiscordAgent'
$DataDir    = Join-Path $env:LOCALAPPDATA 'DiscordAgent'
$BinDir     = Join-Path $DataDir 'bin'
$Exe        = Join-Path $BinDir 'DiscordAgent.exe'
$ProjectDir = Join-Path $PSScriptRoot '..\src\DiscordAgent' | Resolve-Path
$LocalConfig = Join-Path $ProjectDir 'appsettings.Local.json'

function Stop-Agent {
    Stop-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
    Get-Process -Name DiscordAgent -ErrorAction SilentlyContinue | Stop-Process -Force
    # The exe stays locked until the process has fully exited; publishing over it before
    # then fails with "being used by another process".
    Get-Process -Name DiscordAgent -ErrorAction SilentlyContinue | Wait-Process -Timeout 15 -ErrorAction SilentlyContinue
}

if ($Uninstall) {
    Stop-Agent
    Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false -ErrorAction SilentlyContinue
    if (Test-Path $BinDir) { Remove-Item -Recurse -Force $BinDir }
    if ($Purge -and (Test-Path $DataDir)) { Remove-Item -Recurse -Force $DataDir }
    Write-Host "Discord agent uninstalled$(if ($Purge) { ' and purged' })."
    return
}

if (-not (Test-Path $LocalConfig)) {
    throw "Missing $LocalConfig. Create it with Discord:ClientId, Discord:ClientSecret, Pi:Url and Pi:AgentToken (see appsettings.json)."
}

Write-Host '==> Stopping any running agent'
Stop-Agent

Write-Host "==> Publishing to $BinDir"
# Retried: right after the agent exits, its exe can stay locked for a few seconds
# (an antivirus scan, seen 2026-12-02), and the publish fails to overwrite it.
for ($attempt = 1; $attempt -le 3; $attempt++) {
    dotnet publish $ProjectDir -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -o $BinDir --nologo -v quiet
    if ($LASTEXITCODE -eq 0) { break }
    if ($attempt -lt 3) {
        Write-Host "==> Publish failed (the exe may still be locked); retrying in 5 s"
        Start-Sleep -Seconds 5
    }
}
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }

Copy-Item $LocalConfig (Join-Path $BinDir 'appsettings.Local.json') -Force

if (-not (Test-Path (Join-Path $DataDir 'token.dat'))) {
    Write-Host '==> No stored Discord grant: authorizing. Approve the dialog in Discord.'
    # Piping forces PowerShell to wait for the windowless exe and shows its output.
    & $Exe --authorize | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Authorization failed (exit code $LASTEXITCODE)." }
}

Write-Host "==> Registering Scheduled Task '$TaskName'"
$action    = New-ScheduledTaskAction -Execute $Exe -WorkingDirectory $BinDir
$trigger   = New-ScheduledTaskTrigger -AtLogOn -User "$env:USERDOMAIN\$env:USERNAME"
$principal = New-ScheduledTaskPrincipal -UserId "$env:USERDOMAIN\$env:USERNAME" -LogonType Interactive -RunLevel Limited
$settings  = New-ScheduledTaskSettingsSet `
    -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
    -ExecutionTimeLimit ([TimeSpan]::Zero) `
    -RestartCount 999 -RestartInterval (New-TimeSpan -Minutes 1) `
    -MultipleInstances IgnoreNew -StartWhenAvailable

Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger -Principal $principal `
    -Settings $settings -Description 'Relays Discord call control to the Spotify controller Pi.' -Force | Out-Null

Start-ScheduledTask -TaskName $TaskName
Start-Sleep -Seconds 3

$running = Get-Process -Name DiscordAgent -ErrorAction SilentlyContinue
if ($running) {
    Write-Host "==> Agent running (pid $($running.Id)). Logs: $(Join-Path $DataDir 'logs')"
} else {
    Write-Warning "The task was registered but the agent is not running. Check $(Join-Path $DataDir 'logs')."
}
