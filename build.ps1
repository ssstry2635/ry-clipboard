param([switch]$SkipTests)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot '.buildhome'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
    $env:MSBuildEnableWorkloadResolver = 'false'
    [System.IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'artifacts')) | Out-Null
    if (-not (Test-Path -LiteralPath '.\Assets\RYClipboard.ico')) { & '.\tools\New-Icon.ps1' }
    if (-not $SkipTests) {
        & dotnet run --project '.\Tests\RYClipboard.Tests.csproj' -c Release -p:NuGetAudit=false -p:RestoreIgnoreFailedSources=true -- --render --data-dir '.\artifacts\render-test-data' 2>&1 | Tee-Object -FilePath '.\artifacts\verification.txt'
        if ($LASTEXITCODE -ne 0) { throw '检查失败，未生成发布包。' }
    }
    $publishDirectory = Join-Path $PSScriptRoot '发布\RYClipboard'
    & dotnet publish '.\RYClipboard.csproj' -c Release --nologo -p:NuGetAudit=false -p:RestoreIgnoreFailedSources=true -o $publishDirectory
    if ($LASTEXITCODE -ne 0) { throw '发布失败。' }
    Copy-Item -LiteralPath '.\README.md' -Destination (Join-Path $publishDirectory '使用说明.md') -Force
    Compress-Archive -LiteralPath $publishDirectory -DestinationPath (Join-Path $PSScriptRoot '发布\RYClipboard-2.0.1-win-x64.zip') -Force
    Get-ChildItem -LiteralPath $publishDirectory | Select-Object Name, Length
    Write-Output '完成：发布\RYClipboard\RYClipboard.exe'
}
finally { Pop-Location }
