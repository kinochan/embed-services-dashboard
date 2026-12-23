param(
    [Parameter(Mandatory = $true)][string]$Origin,
    [Parameter(Mandatory = $true)][string]$Fingerprint
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$file = Join-Path (Split-Path $PSScriptRoot -Parent) 'EMBED_Services_Dashboard.ps1'
$tokens = $null; $errors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($file, [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw ($errors | Out-String) }
$assignment = $ast.Find({ param($n) $n -is [System.Management.Automation.Language.AssignmentStatementAst] -and $n.Left.Extent.Text -eq '$script:ReaderUnifiDetectScript' }, $true)
$worker = & ([scriptblock]::Create($assignment.Right.Extent.Text))
$callback = [Net.ServicePointManager]::ServerCertificateValidationCallback
$certificate = & $worker 'Certificate' $Origin @()
if ($certificate.Origin -ne $Origin -or $certificate.Certificate.Fingerprint -ne $Fingerprint) { throw 'Incorrect detected fingerprint or origin.' }
$port = ([uri]$Origin).Port
$local = & $worker 'Local' '' @($port, 1)
if ($local.Candidates.Count -ne 1 -or $local.Candidates[0].Origin -ne "https://127.0.0.1:$port") { throw 'Local listener discovery failed.' }
if ($local.Failures.Count -ne 1) { throw 'Unavailable listener was not reported.' }
if ([Net.ServicePointManager]::ServerCertificateValidationCallback -ne $callback) { throw 'Global TLS validation changed.' }
'UniFi discovery tests passed'
