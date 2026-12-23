$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$file = Join-Path (Split-Path $PSScriptRoot -Parent) 'EMBED_Services_Dashboard.ps1'
$tokens = $null; $errors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($file, [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw ($errors | Out-String) }
foreach ($name in @('Initialize-UnifiConfig', 'Set-UnifiApiKey', 'Get-UnifiApiKey', 'Get-ReaderUnifiOrigin')) {
    $definition = $ast.Find({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $name }, $true)
    if (-not $definition) { throw "Missing $name" }
    . ([scriptblock]::Create($definition.Extent.Text))
}
$script:UnifiConfig = @{ ApiKeyEnc = '' }
$script:failSave = $false
function Save-Config {
    param([switch]$ThrowOnError)
    if (-not $ThrowOnError) { throw 'Save must report errors' }
    if ($script:failSave) { throw 'Simulated save failure' }
    $script:savedJson = @{ Unifi = $script:UnifiConfig } | ConvertTo-Json
}
function Assert($condition, [string]$message) { if (-not $condition) { throw $message } }
Initialize-UnifiConfig ([pscustomobject]@{})
Assert ($script:UnifiConfig -is [hashtable] -and $script:UnifiConfig.ApiKeyEnc -eq '') 'Missing UniFi config must preserve the default settings'
Initialize-UnifiConfig ([pscustomobject]@{ Unifi = [pscustomobject]@{ ApiKeyEnc = 'stored-value' } })
Assert ($script:UnifiConfig -is [hashtable] -and $script:UnifiConfig.ApiKeyEnc -eq 'stored-value') 'Existing UniFi config must load into the settings hashtable'
Initialize-UnifiConfig ([pscustomobject]@{ Unifi = [pscustomobject]@{ CertificateOrigin = 'https://127.0.0.1:11143'; CertificateSha256 = 'saved-fingerprint' } })
Assert ($script:UnifiConfig.CertificateOrigin -eq 'https://127.0.0.1:11143' -and $script:UnifiConfig.CertificateSha256 -eq 'saved-fingerprint') 'Saved origin and certificate fingerprint must load together'
$handlerCall = $ast.Find({ param($n) $n -is [System.Management.Automation.Language.InvokeMemberExpressionAst] -and $n.Expression.Extent.Text -eq '$txtRdUnifiUrl' -and $n.Member.Value -eq 'Add_TextChanged' }, $true)
$handler = & ([scriptblock]::Create($handlerCall.Arguments[0].Extent.Text))
$txtRdUnifiUrl = [pscustomobject]@{ Text = 'https://127.0.0.1:11143'; CaretIndex = 0; SelectionStart = 0; SelectionLength = 0 }
$txtRdUnifiUrl | Add-Member ScriptMethod Select { param($start, $length) $this.SelectionStart = $start; $this.SelectionLength = $length }
$txtRdUnifiCert = [pscustomobject]@{ Text = '' }
& $handler
Assert ($txtRdUnifiCert.Text -eq 'saved-fingerprint') 'Saved fingerprint must be restored for its origin'
$txtRdUnifiUrl.Text = 'https://127.0.0.1:8443'
& $handler
Assert (-not $txtRdUnifiCert.Text) 'Saved fingerprint must not follow a different origin'
$txtRdUnifiUrl.Text = ''
$txtRdUnifiUrl.CaretIndex = 0
& $handler
Assert ($txtRdUnifiUrl.Text -eq 'https://' -and $txtRdUnifiUrl.CaretIndex -eq 8) 'Clearing the URL must restore the HTTPS prefix'
$txtRdUnifiUrl.Text = '127.0.0.1:11143'
$txtRdUnifiUrl.CaretIndex = $txtRdUnifiUrl.Text.Length
& $handler
Assert ($txtRdUnifiUrl.Text -eq 'https://127.0.0.1:11143' -and $txtRdUnifiCert.Text -eq 'saved-fingerprint') 'A pasted host must receive the prefix and restore its saved fingerprint'
$txtRdUnifiUrl.Text = 'https://https://127.0.0.1:11143'
$txtRdUnifiUrl.CaretIndex = $txtRdUnifiUrl.Text.Length
& $handler
Assert ($txtRdUnifiUrl.Text -eq 'https://127.0.0.1:11143') 'Pasting a full HTTPS URL after the prefix must not duplicate it'
$previewCall = $ast.Find({ param($n) $n -is [System.Management.Automation.Language.InvokeMemberExpressionAst] -and $n.Expression.Extent.Text -eq '$txtRdUnifiUrl' -and $n.Member.Value -eq 'Add_PreviewTextInput' }, $true)
$preview = & ([scriptblock]::Create($previewCall.Arguments[0].Extent.Text))
$txtRdUnifiUrl.SelectionStart = 0
$txtRdUnifiUrl.SelectionLength = $txtRdUnifiUrl.Text.Length
& $preview
Assert ($txtRdUnifiUrl.SelectionStart -eq 8 -and $txtRdUnifiUrl.SelectionLength -eq $txtRdUnifiUrl.Text.Length - 8) 'Replacing the full URL must retain the prefix'
$keyCall = $ast.Find({ param($n) $n -is [System.Management.Automation.Language.InvokeMemberExpressionAst] -and $n.Expression.Extent.Text -eq '$txtRdUnifiUrl' -and $n.Member.Value -eq 'Add_PreviewKeyDown' }, $true)
$keyHandler = & ([scriptblock]::Create($keyCall.Arguments[0].Extent.Text))
$txtRdUnifiUrl.SelectionStart = 8; $txtRdUnifiUrl.SelectionLength = 0
$event = [pscustomobject]@{ Key = 'Back'; Handled = $false }
$event | ForEach-Object $keyHandler
Assert $event.Handled 'Backspace at the prefix boundary must not remove the prefix'
$script:UnifiConfig.ApiKeyEnc = ''
$key = ConvertTo-SecureString 'first-test-key' -AsPlainText -Force
try { Set-UnifiApiKey $key $false } finally { $key.Dispose() }
Assert ($script:savedJson -notmatch 'first-test-key') 'Saved config must not contain the plaintext key'
$script:UnifiConfig = @{ ApiKeyEnc = [string](ConvertFrom-Json $script:savedJson).Unifi.ApiKeyEnc }
Assert ((Get-UnifiApiKey) -eq 'first-test-key') 'Saved key was not restored'
$old = $script:UnifiConfig.ApiKeyEnc
$key = ConvertTo-SecureString 'replacement-test-key' -AsPlainText -Force
try {
    $script:failSave = $true
    $failed = $false
    try { Set-UnifiApiKey $key $false } catch { $failed = $true }
    Assert ($failed -and $script:UnifiConfig.ApiKeyEnc -eq $old) 'Failed save must retain the previous key'
    $script:failSave = $false
    Set-UnifiApiKey $key $false
} finally { $key.Dispose() }
Assert ((Get-UnifiApiKey) -eq 'replacement-test-key') 'Replacement key was not applied'
Set-UnifiApiKey $null $true
Assert (-not $script:UnifiConfig.ApiKeyEnc) 'Removing the key failed'
$failed = $false
try { Get-UnifiApiKey | Out-Null } catch { $failed = $true }
Assert $failed 'Missing key must be reported'
$script:UnifiConfig.ApiKeyEnc = 'not-an-encrypted-key'
$failed = $false
try { Get-UnifiApiKey | Out-Null } catch { $failed = $true }
Assert $failed 'An unreadable saved key must be reported'
'UniFi API key tests passed'
