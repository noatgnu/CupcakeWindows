param(
    [Parameter(Mandatory)][string]$ManualRoot,
    [string]$ManualApp = 'cupcake-windows',
    [string]$Label = ''
)

$ErrorActionPreference = 'Stop'

$screenshots = Join-Path $ManualRoot 'screenshots'
if (-not (Test-Path -LiteralPath $screenshots -PathType Container)) {
    throw "$ManualRoot has no screenshots folder, so it is not a cupcake-manual checkout."
}

$repository = Split-Path $PSScriptRoot -Parent
$output = Join-Path (Resolve-Path -LiteralPath $screenshots).ProviderPath $ManualApp
$previousDirectory = $env:CUPCAKE_SCREENSHOTS_DIR
$previousLabel = $env:CUPCAKE_SCREENSHOTS_LABEL
Push-Location $repository
try {
    dotnet build src/Cupcake.App/Cupcake.App.csproj -c Release -p:Platform=x64
    if ($LASTEXITCODE -ne 0) { throw 'The app did not build.' }

    $env:CUPCAKE_SCREENSHOTS_DIR = $output
    $env:CUPCAKE_SCREENSHOTS_LABEL = $Label
    dotnet test --project tests/Cupcake.App.UITests/Cupcake.App.UITests.csproj -c Release --filter-class Cupcake.App.UITests.ManualScreenshotTests
    if ($LASTEXITCODE -ne 0) { throw 'The screenshot tests failed.' }
}
finally {
    $env:CUPCAKE_SCREENSHOTS_DIR = $previousDirectory
    $env:CUPCAKE_SCREENSHOTS_LABEL = $previousLabel
    Pop-Location
}

Write-Host "Screenshots written to $output"
