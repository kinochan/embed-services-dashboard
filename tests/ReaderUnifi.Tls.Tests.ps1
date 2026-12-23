param(
    [Parameter(Mandatory = $true)][string]$Origin,
    [Parameter(Mandatory = $true)][string]$Fingerprint
)
$ErrorActionPreference = 'Stop'
$file = Join-Path (Split-Path $PSScriptRoot -Parent) 'EMBED_Services_Dashboard.ps1'
$tokens = $null; $errors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($file, [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw ($errors | Out-String) }
$assignment = $ast.Find({ param($n) $n -is [System.Management.Automation.Language.AssignmentStatementAst] -and $n.Left.Extent.Text -eq '$script:ReaderUnifiScript' }, $true)
$worker = & ([scriptblock]::Create($assignment.Right.Extent.Text))
$originalCallback = [Net.ServicePointManager]::ServerCertificateValidationCallback
$result = & $worker $Origin 'test-key' '' @('192.0.2.1') $Fingerprint
if ($result.Results.Count -ne 1 -or $result.Results[0].Ap -ne 'Test AP') { throw 'Pinned connection did not return the expected reader and AP.' }
$wrong = if ($Fingerprint[0] -eq '0') { '1' + $Fingerprint.Substring(1) } else { '0' + $Fingerprint.Substring(1) }
foreach ($test in @(@('test-key', $wrong), @('test-key', ''), @('redirect', $Fingerprint))) {
    $failed = $false
    try { & $worker $Origin $test[0] '' @('192.0.2.1') $test[1] | Out-Null } catch { $failed = $true }
    if (-not $failed) { throw 'Incorrect or missing pin, or a redirect, was accepted.' }
}
$result = & $worker $Origin 'test-key' '' @('192.0.2.1') '' $true
if ($result.Results.Count -ne 1 -or $result.Results[0].Ap -ne 'Test AP') { throw 'Opt-in unverified connection failed.' }
foreach ($test in @(@('redirect', ''), @('test-key', $Fingerprint))) {
    $failed = $false
    try { & $worker $Origin $test[0] '' @('192.0.2.1') $test[1] $true | Out-Null } catch { $failed = $true }
    if (-not $failed) { throw 'Unverified redirects or simultaneous pinning must be rejected.' }
}
$failed = $false
try { & $worker $Origin 'test-key' '' @('192.0.2.1') '' | Out-Null } catch { $failed = $true }
if (-not $failed) { throw 'Unverified mode leaked into the next connection.' }
if ([Net.ServicePointManager]::ServerCertificateValidationCallback -ne $originalCallback) { throw 'Global TLS validation was changed.' }
'Reader UniFi TLS tests passed'
