param(
    [Parameter(Position = 0)]
    [string]$File,

    [switch]$Release
)

$ErrorActionPreference = 'Stop'
$config = if ($Release) { 'Release' } else { 'Debug' }
$proj = Join-Path $PSScriptRoot 'src\Lighthouse.App\Lighthouse.App.csproj'
$exe = Join-Path $PSScriptRoot "src\Lighthouse.App\bin\$config\net8.0-windows\Lighthouse.exe"

$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1)
if (-not $dotnet) {
    $candidates = @(
        (Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'),
        (Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'),
        (Join-Path $env:USERPROFILE '.dotnet\dotnet.exe')
    )
    $dotnet = $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}
if (-not $dotnet) {
    throw "The .NET 8 SDK (dotnet.exe) was not found. Install it from https://dotnet.microsoft.com/download/dotnet/8.0 or via 'winget install Microsoft.DotNet.SDK.8'."
}

$dotnetDir = Split-Path -Parent $dotnet
if (-not $env:DOTNET_ROOT) {
    $env:DOTNET_ROOT = $dotnetDir
}

# Prevent VS Code C# Dev Kit's .NET 10 ProjectData targets from breaking .NET 8 SDK builds
& $dotnet build $proj -c $config --nologo -v quiet -p:EnableProjectDataOnBuild=false
if ($LASTEXITCODE -ne 0) {
    exit $LASTEXITCODE
}

if ($File) {
    $resolved = Resolve-Path $File
    Start-Process -FilePath $exe -ArgumentList "`"$resolved`""
} else {
    Start-Process -FilePath $exe
}
