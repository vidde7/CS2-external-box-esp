$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    dotnet publish '.\src\CS2ExternalBoxEsp.csproj' -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o '.\bin'
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
} finally {
    Pop-Location
}
