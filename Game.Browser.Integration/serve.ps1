[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug",

    [ValidateRange(1, 65535)]
    [int]$Port = 8090
)

$ErrorActionPreference = "Stop"

$project = Join-Path $PSScriptRoot "Game.Browser.Integration.csproj"

if (-not (Test-Path -LiteralPath $project)) {
    throw "Project not found: $project"
}

Write-Host "`n=== Publishing Browser Integration ===" -ForegroundColor Cyan

& dotnet publish $project -c $Configuration -p:PublishTrimmed=false

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

$site = Join-Path $PSScriptRoot "bin\$Configuration\net8.0\publish\wwwroot"

if (-not (Test-Path -LiteralPath $site -PathType Container)) {
    throw "Published wwwroot not found: $site"
}

$assets = Join-Path $PSScriptRoot "Assets"

$buildTools = Join-Path $PSScriptRoot `
    "..\BuildTools\BuildTools.CLI\BuildTools.CLI.csproj"

Write-Host "`n=== Publishing Browser Assets ===" `
    -ForegroundColor Cyan

& dotnet run --project $buildTools -c $Configuration -- `
    assets publish-browser $assets $site

if ($LASTEXITCODE -ne 0) {
    throw "Browser asset publishing failed with exit code $LASTEXITCODE"
}

$requiredFiles = @(
    "index.html",
    "main.js",
    "_framework/dotnet.js",
    "_framework/dotnet.native.wasm",
    "_content/Engine.Graphics.WebGL/webgl.js",
    "_content/Engine.Hosting.Browser/browser-input.js"
    "asset-catalog.json",
    "Assets/Fonts/DejaVuSans.ttf",
    "Assets/Fonts/LICENSE.txt",
    "Assets/ContentSmoke/start.json",
    "Assets/ContentSmoke/runtime.json",
    "_framework/Engine.Graphics.Fonts.dll",
    "_framework/StbTrueTypeSharp.dll"
)

Write-Host "`n=== Checking published files ===" -ForegroundColor Cyan

$check = foreach ($file in $requiredFiles) {
    [PSCustomObject]@{
        File   = $file
        Exists = Test-Path -LiteralPath (Join-Path $site $file)
    }
}

$check | Format-Table -AutoSize

$missing = @($check | Where-Object { -not $_.Exists })

if ($missing.Count -gt 0) {
    throw "Published site is incomplete. Missing files: $($missing.File -join ', ')"
}

Write-Host "`n=== Starting HTTP server ===" -ForegroundColor Cyan
Write-Host "URL: http://localhost:$Port/"
Write-Host "Root: $site"
Write-Host "Press Ctrl+C to stop the server.`n"

$previousErrorActionPreference = $ErrorActionPreference

try {
    $ErrorActionPreference = "Continue"

    if (Get-Command py -ErrorAction SilentlyContinue) {
        & py -m http.server $Port --directory $site
    }
    elseif (Get-Command python -ErrorAction SilentlyContinue) {
        & python -m http.server $Port --directory $site
    }
    else {
        throw "Python launcher not found. Install Python or add it to PATH."
    }

    if ($LASTEXITCODE -ne 0) {
        throw "HTTP server exited with code $LASTEXITCODE"
    }
}
finally {
    $ErrorActionPreference = $previousErrorActionPreference
}