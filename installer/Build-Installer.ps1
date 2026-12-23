$ErrorActionPreference = 'Stop'

$project = Join-Path $PSScriptRoot '..\src\EmbedDashboard\EmbedDashboard.csproj'
$installer = Join-Path $PSScriptRoot 'EmbedDashboard.Installer.wixproj'
$output = Join-Path $PSScriptRoot 'bin\Release'
$staging = Join-Path ([System.IO.Path]::GetTempPath()) "embed-dashboard-publish-$([guid]::NewGuid().ToString('N'))"

$version = (& dotnet msbuild $project -nologo -getProperty:Version | Out-String).Trim()
if ($LASTEXITCODE -ne 0 -or $version -notmatch '^\d+\.\d+\.\d+$') {
    throw "Could not determine a three-part application version: $version"
}

New-Item -ItemType Directory -Path $staging -ErrorAction Stop | Out-Null
try {
    & dotnet publish $project -c Release -r win-x64 --self-contained true -o $staging
    if ($LASTEXITCODE -ne 0) { throw 'Application publish failed.' }

    & dotnet build $installer -c Release --no-incremental "-p:AppVersion=$version" "-p:PublishDir=$staging"
    if ($LASTEXITCODE -ne 0) { throw 'MSI build failed.' }

    $msi = Join-Path $output "EMBED-Dashboard-$version-x64.msi"
    if (-not (Test-Path -LiteralPath $msi -PathType Leaf)) { throw "MSI not found: $msi" }
    Write-Host "Installer created: $msi"
}
finally {
    Remove-Item -LiteralPath $staging -Recurse -Force
}
