$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$file = Join-Path (Split-Path $PSScriptRoot -Parent) 'EMBED_Services_Dashboard.ps1'
$tokens = $null; $errors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($file, [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw ($errors | Out-String) }
foreach ($name in @('Test-Skipped', 'Update-ServiceRecovery', 'Start-ServiceSafe', 'Stop-ServiceSafe')) {
    $function = $ast.Find({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $name }, $true)
    if (-not $function) { throw "Missing function $name" }
    . ([scriptblock]::Create($function.Extent.Text))
}
$assignment = $ast.Find({ param($n) $n -is [System.Management.Automation.Language.AssignmentStatementAst] -and $n.Left.Extent.Text -eq '$script:ServiceRecoveryWorker' }, $true)
$worker = & ([scriptblock]::Create($assignment.Right.Extent.Text))
function Assert($condition, [string]$message) { if (-not $condition) { throw $message } }
$script:ServiceRecovery = @{}
$script:ServiceRecoveryJobs = @{}
$script:RecoverySuppressed = @{}
$script:DisabledServices = @{}
$script:AutoOff = @{}
$script:ExpectedStops = @{}
$script:history = @()
$script:attempts = 0
function Add-HistoryEntry { param($ServiceName, $Group, $OldStatus, $NewStatus, $Note) $script:history += $NewStatus }
function Start-ServiceRecovery {
    param($Def, $State, [datetime]$Now)
    $script:attempts++
    $State.Attempts++
    $State.NextAttempt = $Now.AddSeconds(60)
}
$def = [ordered]@{ Name = 'example'; Display = 'Example'; Group = 'Core' }
$now = [datetime]'2026-01-01T12:00:00'
Update-ServiceRecovery $def '' 'Stopped' $now
Assert ($script:attempts -eq 0) 'A service already stopped at startup must not start'
Update-ServiceRecovery $def 'Running' 'StopPending' $now
Assert ($script:attempts -eq 0) 'StopPending must not be started'
Update-ServiceRecovery $def 'StopPending' 'Stopped' $now
Assert ($script:attempts -eq 1) 'Unexpected stop should start recovery'
Update-ServiceRecovery $def 'Stopped' 'Stopped' $now.AddSeconds(59)
Assert ($script:attempts -eq 1) 'Retry occurred before 60 seconds'
$script:ServiceRecoveryJobs['example'] = @{}
Update-ServiceRecovery $def 'Stopped' 'Stopped' $now.AddSeconds(60)
Assert ($script:attempts -eq 1) 'An in-flight attempt must prevent overlapping starts'
$script:ServiceRecoveryJobs.Remove('example')
Update-ServiceRecovery $def 'Stopped' 'Stopped' $now.AddSeconds(60)
Update-ServiceRecovery $def 'Stopped' 'Stopped' $now.AddSeconds(120)
Update-ServiceRecovery $def 'Stopped' 'Stopped' $now.AddSeconds(180)
Update-ServiceRecovery $def 'Stopped' 'Stopped' $now.AddSeconds(240)
Assert ($script:attempts -eq 3) 'Recovery must stop after three attempts'
Assert (@($script:history | Where-Object { $_ -eq 'Auto recovery exhausted' }).Count -eq 1) 'Exhaustion should be recorded once'
Update-ServiceRecovery $def 'Stopped' 'Running' $now.AddSeconds(241)
Update-ServiceRecovery $def 'Running' 'Stopped' $now.AddSeconds(270)
Assert ($script:attempts -eq 3) 'A short-lived recovery must not reset the attempt limit'
Update-ServiceRecovery $def 'Stopped' 'Running' $now.AddSeconds(271)
Update-ServiceRecovery $def 'Running' 'Running' $now.AddSeconds(331)
Update-ServiceRecovery $def 'Running' 'Stopped' $now.AddSeconds(332)
Assert ($script:attempts -eq 4) 'A service running for 60 seconds should reset the outage budget'
$script:ServiceRecovery.Clear()
$script:DisabledServices['example'] = $true
Update-ServiceRecovery $def 'Running' 'Stopped' $now
$script:DisabledServices.Clear()
$monitorOnly = [ordered]@{ Name = 'example'; Display = 'Example'; Group = 'Remote'; MonitorOnly = $true }
Update-ServiceRecovery $monitorOnly 'Running' 'Stopped' $now
Assert ($script:attempts -eq 4) 'Unmonitored and monitor-only services must not be started'
$script:RecoverySuppressed['example'] = $true
Update-ServiceRecovery $def 'Running' 'Stopped' $now
Assert ($script:attempts -eq 4) 'An intentional dashboard stop must not be restarted'
Update-ServiceRecovery $def 'Stopped' 'Running' $now
Update-ServiceRecovery $def 'Running' 'Stopped' $now.AddSeconds(1)
Assert ($script:attempts -eq 5) 'A service started again should be eligible for a later unexpected stop'
$script:ServiceRecovery.Clear()
Update-ServiceRecovery $def 'Running' 'Error' $now
Update-ServiceRecovery $def 'Error' 'Stopped' $now.AddSeconds(1)
Assert ($script:attempts -eq 6) 'A query error must not hide a subsequent stopped state'

$script:serviceStatus = 'Running'
$script:serviceStartType = 'Automatic'
$script:startCalls = 0
function Get-Service {
    param($Name, $ErrorAction)
    $service = [PSCustomObject]@{ Status = $script:serviceStatus; StartType = $script:serviceStartType }
    $service | Add-Member ScriptMethod Start { $script:startCalls++; $script:serviceStatus = 'Running' }
    $service | Add-Member ScriptMethod WaitForStatus { param($status, $timeout) if ($timeout.TotalSeconds -ne 30) { throw 'Incorrect timeout' } }
    $service | Add-Member ScriptMethod Refresh { $this.Status = $script:serviceStatus }
    return $service
}
function Stop-Service { param($Name, $ErrorAction) $script:serviceStatus = 'Stopped' }
function Start-Service { param($Name, $ErrorAction) $script:startCalls++; $script:serviceStatus = 'Running' }
$script:ServiceRecovery['example'] = @{}
Assert ((Stop-ServiceSafe 'example') -eq 'Stopped' -and $script:RecoverySuppressed.ContainsKey('example') -and -not $script:ServiceRecovery.ContainsKey('example')) 'Manual stop should suppress pending recovery'
Assert ((Start-ServiceSafe 'example') -eq 'Started' -and -not $script:RecoverySuppressed.ContainsKey('example')) 'Manual start should re-enable recovery'
$script:serviceStatus = 'Stopped'; $script:startCalls = 0
Assert ((& $worker 'example') -eq 'Started' -and $script:startCalls -eq 1) 'Worker should start a stopped service'
Assert ((& $worker 'example') -eq 'Already running' -and $script:startCalls -eq 1) 'Worker must re-check before starting'
$script:serviceStatus = 'Stopped'; $script:serviceStartType = 'Disabled'
$failed = $false
try { & $worker 'example' | Out-Null } catch { $failed = $true }
Assert ($failed -and $script:startCalls -eq 1) 'Worker must reject disabled services'
$script:serviceStatus = 'StartPending'; $script:serviceStartType = 'Automatic'; $failed = $false
try { & $worker 'example' | Out-Null } catch { $failed = $true }
Assert ($failed -and $script:startCalls -eq 1) 'Worker must not start a service in a pending state'

foreach ($name in @('Start-ServiceRecovery', 'Complete-ServiceRecovery')) {
    $function = $ast.Find({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $name }, $true)
    . ([scriptblock]::Create($function.Extent.Text))
}
$state = [PSCustomObject]@{ Attempts = 0; NextAttempt = $now }
$script:history = @()
$script:ServiceRecoveryWorker = { param($name) 'Started' }
Start-ServiceRecovery $def $state $now
$job = $script:ServiceRecoveryJobs['example']
Assert ($null -ne $job -and $job.Handle.AsyncWaitHandle.WaitOne(5000)) 'Recovery worker did not finish'
Complete-ServiceRecovery 'example'
Assert (-not $script:ServiceRecoveryJobs.ContainsKey('example') -and $script:history -contains 'Auto start complete') 'Successful asynchronous recovery should be logged and cleaned up'
$script:ServiceRecoveryWorker = { param($name) throw 'Simulated start failure' }
Start-ServiceRecovery $def $state $now.AddSeconds(60)
$job = $script:ServiceRecoveryJobs['example']
Assert ($null -ne $job -and $job.Handle.AsyncWaitHandle.WaitOne(5000)) 'Failing recovery worker did not finish'
Complete-ServiceRecovery 'example'
Assert (-not $script:ServiceRecoveryJobs.ContainsKey('example') -and $script:history -contains 'Auto start failed') 'Asynchronous failures should be logged and cleaned up'
'Service recovery tests passed'
