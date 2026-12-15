param(
    [switch]$Release
)
$config = if ($Release) { "Release" } else { "Debug" }
dotnet build "$PSScriptRoot\Lighthouse.sln" -c $config -p:EnableProjectDataOnBuild=false
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$exe = "$PSScriptRoot\src\Lighthouse.App\bin\$config\net8.0-windows\Lighthouse.App.exe"
Start-Process -FilePath $exe
