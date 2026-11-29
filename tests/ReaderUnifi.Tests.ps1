$ErrorActionPreference = 'Stop'
$file = Join-Path (Split-Path $PSScriptRoot -Parent) 'EMBED_Services_Dashboard.ps1'
$tokens = $null; $errors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($file, [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw ($errors | Out-String) }
$xaml = $ast.Find({ param($n) $n -is [System.Management.Automation.Language.AssignmentStatementAst] -and $n.Left.Extent.Text -eq '[xml]$XAML' }, $true)
[xml]$null = $xaml.Right.Expression.Value
$assignment = $ast.Find({ param($n) $n -is [System.Management.Automation.Language.AssignmentStatementAst] -and $n.Left.Extent.Text -eq '$script:ReaderUnifiScript' }, $true)
$worker = & ([scriptblock]::Create($assignment.Right.Extent.Text))
$site = '11111111-1111-1111-1111-111111111111'
$script:fixtureDevice = '22222222-2222-2222-2222-222222222222'
$script:mode = 'normal'
$script:calls = @()
function Invoke-RestMethod {
    param($Uri, $Method, $Headers, [switch]$UseBasicParsing, $TimeoutSec, $MaximumRedirection)
    if ($Method -ne 'Get' -or $MaximumRedirection -ne 0) { throw 'Unsafe request' }
    $script:calls += $Uri
    if ($Uri -match '/sites\?limit=2$') {
        if ($script:mode -eq 'multiple-sites') { return [pscustomobject]@{ totalCount = 2; data = @() } }
        return [pscustomobject]@{ totalCount = 1; data = @([pscustomobject]@{ id = $site }) }
    }
    if ($Uri -like '*/devices/*') { return [pscustomobject]@{ name = 'Arcade AP' } }
    $decoded = [uri]::UnescapeDataString($Uri)
    if ($decoded -notmatch "ipAddress\.eq\('([0-9.]+)'\)") { throw 'Missing IP filter' }
    $ip = $Matches[1]
    if ($script:mode -eq 'bad-filter') { $ip = '192.0.2.99' }
    if ($script:mode -eq 'duplicate') { return [pscustomobject]@{ totalCount = 2; data = @() } }
    if ($ip -eq '192.0.2.2') { return [pscustomobject]@{ totalCount = 0; data = @() } }
    $client = [pscustomobject]@{ ipAddress = $ip; type = 'WIRELESS'; macAddress = '00:11:22:33:44:55'; uplinkDeviceId = $script:fixtureDevice }
    return [pscustomobject]@{ totalCount = 1; data = @($client) }
}
function Assert($condition, [string]$message) { if (-not $condition) { throw $message } }
$result = & $worker 'https://console.example' 'test-key' '' @('192.0.2.1', '192.0.2.2', '192.0.2.3')
Assert ($result.Results.Count -eq 3) 'Expected one result per reader'
Assert ($result.Results[0].Status -eq 'IP match: WIRELESS' -and $result.Results[0].Ap -eq 'Arcade AP') 'Wireless match missing AP'
Assert ($result.Results[1].Status -eq 'Not found') 'Missing client should not be called offline'
Assert (@($script:calls | Where-Object { $_ -like '*/devices/*' }).Count -eq 1) 'AP lookup should be reused'
$script:mode = 'duplicate'
$result = & $worker 'https://console.example' 'test-key' $site @('192.0.2.1')
Assert ($result.Results[0].Status -eq 'Ambiguous IP') 'Multiple clients should be ambiguous'
foreach ($mode in @('multiple-sites', 'bad-filter')) {
    $script:mode = $mode
    $failed = $false
    try { & $worker 'https://console.example' 'test-key' '' @('192.0.2.1') | Out-Null } catch { $failed = $true }
    Assert $failed "Expected $mode to fail"
}
'Reader UniFi tests passed'
