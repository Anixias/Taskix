$ErrorActionPreference = 'Stop'
$target = Join-Path $HOME '.taskix\bin'
dotnet publish (Join-Path $PSScriptRoot '..\src\Taskix.Mcp\Taskix.Mcp.csproj') -c Release -o $target
if ($LASTEXITCODE -ne 0) { throw "Publishing failed. Close Claude sessions that use Taskix if taskix.exe is locked." }
Write-Host "Installed $(Join-Path $target 'taskix.exe')"
