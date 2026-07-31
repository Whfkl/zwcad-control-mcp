[CmdletBinding()]
param(
    [string]$ZwcadDir = 'C:\Program Files\ZWSOFT\ZWCAD 2026',
    [string[]]$CompatibilityZwcadDirs = @(),
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $repositoryRoot 'zwcad-control-mcp.slnx'
$serverProject = Join-Path $repositoryRoot 'src\Zwcad.ControlMcp.Server\Zwcad.ControlMcp.Server.csproj'
$pluginProject = Join-Path $repositoryRoot 'src\Zwcad.ControlMcp.Plugin\Zwcad.ControlMcp.Plugin.csproj'
[xml]$serverProjectXml = Get-Content -Raw -LiteralPath $serverProject
$releaseVersion = [string]$serverProjectXml.Project.PropertyGroup.Version
if ([string]::IsNullOrWhiteSpace($releaseVersion)) {
    throw 'The MCP server project does not define a Version.'
}
$artifactDirectory = Join-Path $repositoryRoot "artifacts\server-$releaseVersion"

if (-not (Test-Path -LiteralPath (Join-Path $ZwcadDir 'ZwManaged.dll'))) {
    throw "ZWCAD SDK assemblies were not found in '$ZwcadDir'."
}

$env:ZWCAD_DIR = $ZwcadDir
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

dotnet restore $solution --nologo
if ($LASTEXITCODE -ne 0) {
    throw 'dotnet restore failed.'
}

dotnet test $solution -c $Configuration --no-restore --nologo
if ($LASTEXITCODE -ne 0) {
    throw 'dotnet test failed.'
}

dotnet publish $serverProject -c $Configuration --no-restore --nologo -o $artifactDirectory
if ($LASTEXITCODE -ne 0) {
    throw 'dotnet publish failed.'
}

if ($CompatibilityZwcadDirs.Count -eq 0) {
    $CompatibilityZwcadDirs = Get-ChildItem 'C:\Program Files\ZWSOFT' -Directory -ErrorAction SilentlyContinue |
        Where-Object {
            $_.Name -match '^ZWCAD (2023|2024|2025|2026)$' -and
            (Test-Path -LiteralPath (Join-Path $_.FullName 'ZwManaged.dll'))
        } |
        Select-Object -ExpandProperty FullName
}

foreach ($compatibilityDir in $CompatibilityZwcadDirs) {
    if (-not (Test-Path -LiteralPath (Join-Path $compatibilityDir 'ZwManaged.dll'))) {
        Write-Warning "Skipping compatibility build; SDK assemblies not found in '$compatibilityDir'."
        continue
    }

    $year = Split-Path -Leaf $compatibilityDir
    $year = $year -replace '^ZWCAD ', ''
    $compatibilityOutput = Join-Path $artifactDirectory "plugin-$year"
    dotnet build $pluginProject `
        -c $Configuration `
        --no-restore `
        --nologo `
        -t:Rebuild `
        -p:ZwcadDir="$compatibilityDir" `
        -p:OutDir="$compatibilityOutput\"
    if ($LASTEXITCODE -ne 0) {
        throw "Plugin compatibility build failed for ZWCAD $year."
    }
}

$pluginPath = Join-Path $artifactDirectory 'plugin\Zwcad.ControlMcp.Plugin.dll'
$serverPath = Join-Path $artifactDirectory 'zwcad-control-mcp.dll'

Write-Host ''
Write-Host 'Build completed.'
Write-Host "ZWCAD NETLOAD plugin: $pluginPath"
Write-Host "MCP server assembly:  $serverPath"
