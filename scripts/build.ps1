[CmdletBinding()]
param(
    [string]$ZwcadDir = 'C:\Program Files\ZWSOFT\ZWCAD 2024',
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $repositoryRoot 'zwcad-control-mcp.slnx'
$serverProject = Join-Path $repositoryRoot 'src\Zwcad.ControlMcp.Server\Zwcad.ControlMcp.Server.csproj'
[xml]$serverProjectXml = Get-Content -Raw -LiteralPath $serverProject
$releaseVersion = [string]$serverProjectXml.Project.PropertyGroup.Version
if ([string]::IsNullOrWhiteSpace($releaseVersion)) {
    throw 'The MCP server project does not define a Version.'
}
$artifactDirectory = Join-Path $repositoryRoot "artifacts\server-$releaseVersion"
$artifactRoot = [System.IO.Path]::GetFullPath(
    (Join-Path $repositoryRoot 'artifacts'))
$artifactFullPath = [System.IO.Path]::GetFullPath($artifactDirectory)
$artifactPrefix = $artifactRoot.TrimEnd(
    [System.IO.Path]::DirectorySeparatorChar) +
    [System.IO.Path]::DirectorySeparatorChar
if (-not $artifactFullPath.StartsWith(
        $artifactPrefix,
        [System.StringComparison]::OrdinalIgnoreCase) -or
    (Split-Path -Leaf $artifactFullPath) -ne "server-$releaseVersion") {
    throw "Refusing to clean unexpected artifact path '$artifactFullPath'."
}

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

if (Test-Path -LiteralPath $artifactFullPath) {
    Remove-Item -LiteralPath $artifactFullPath -Recurse -Force
}

dotnet publish $serverProject -c $Configuration --no-restore --nologo -o $artifactDirectory
if ($LASTEXITCODE -ne 0) {
    throw 'dotnet publish failed.'
}

$pluginPath = Join-Path $artifactDirectory 'plugin\Zwcad.ControlMcp.Plugin.dll'
$serverPath = Join-Path $artifactDirectory 'zwcad-control-mcp.dll'

Write-Host ''
Write-Host 'Build completed.'
Write-Host "ZWCAD NETLOAD plugin: $pluginPath"
Write-Host "MCP server assembly:  $serverPath"
