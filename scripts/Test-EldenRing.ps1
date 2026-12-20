[CmdletBinding()]
param([string]$GameDirectory)
$ErrorActionPreference = 'Stop'
$hcEldenRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$hcEldenArgs = @('--elden-ring')
if ($GameDirectory) { $hcEldenArgs += (Resolve-Path -LiteralPath $GameDirectory -ErrorAction Stop).Path }
& dotnet run --project (Join-Path $hcEldenRoot 'tests/HappyCheats.Tests/HappyCheats.Tests.csproj') --configuration Release -- @hcEldenArgs
if ($LASTEXITCODE -ne 0) { throw 'Elden Ring fixture validation failed.' }
Write-Host 'Elden Ring offline fixture checks passed. No game was launched and no gameplay or saves were tested.'
