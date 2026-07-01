$env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot '.dotnet_cli'
$env:APPDATA = Join-Path $PSScriptRoot '.appdata'
$env:NUGET_PACKAGES = Join-Path $PSScriptRoot '.nuget\packages'

New-Item -ItemType Directory -Force -Path $env:DOTNET_CLI_HOME, $env:APPDATA, $env:NUGET_PACKAGES | Out-Null

dotnet run
