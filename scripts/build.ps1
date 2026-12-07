param([switch]$Publish, [switch]$Installer, [string]$InnoCompiler)
$ErrorActionPreference='Stop'
$repoRoot=Split-Path $PSScriptRoot -Parent
$version=([xml](Get-Content (Join-Path $repoRoot 'src/ScreenShot/ScreenShot.csproj'))).Project.PropertyGroup.Version

function Copy-RuntimeNotices($runtimePacks, $dotnetRoot, $publishDirectory) {
    $corePack = @($runtimePacks | Where-Object FrameworkName -eq 'Microsoft.NETCore.App')
    $desktopPack = @($runtimePacks | Where-Object FrameworkName -eq 'Microsoft.WindowsDesktop.App')
    if ($corePack.Count -ne 1 -or $desktopPack.Count -ne 1) {
        throw 'Expected one .NET and one Windows Desktop runtime pack for the published app.'
    }
    $core = $corePack[0]
    $desktop = $desktopPack[0]

    # The Windows Desktop pack ships a license but omits the WPF and WinForms notices.
    # Use vendored copies from the exact dotnet/dotnet revision recorded by that pack.
    $noticeSources = Join-Path $PSScriptRoot 'dotnet-notices'
    $manifest = Get-Content -LiteralPath (Join-Path $noticeSources 'manifest.json') -Raw | ConvertFrom-Json
    $nuspecPath = Join-Path $desktop.PackageDirectory ($desktop.NuGetPackageId.ToLowerInvariant() + '.nuspec')
    $repository = ([xml](Get-Content -LiteralPath $nuspecPath -Raw)).package.metadata.repository
    $approvedRevision = $manifest.desktopRuntimeRevisions.PSObject.Properties[$desktop.NuGetPackageVersion]
    if ($repository.url -ne $manifest.sourceRepository -or
        !$approvedRevision -or $repository.commit -ne $approvedRevision.Value) {
        throw "Verify and update the WPF and WinForms notices for Windows Desktop Runtime $($desktop.NuGetPackageVersion) ($($repository.commit))."
    }

    $libraryLicense = Join-Path $dotnetRoot 'LICENSE.txt'
    if (-not ((Get-Content -LiteralPath $libraryLicense -TotalCount 2) -match '^MICROSOFT \.NET LIBRARY\s*$')) {
        throw "The .NET distribution's Microsoft .NET Library License was not found at $libraryLicense."
    }
    $noticeFiles = [ordered]@{
        'Microsoft.NET-Library-LICENSE.txt' = $libraryLicense
        'Microsoft.NETCore.App-LICENSE.txt' = Join-Path $core.PackageDirectory 'LICENSE.TXT'
        'Microsoft.NETCore.App-THIRD-PARTY-NOTICES.txt' = Join-Path $core.PackageDirectory 'THIRD-PARTY-NOTICES.TXT'
        'Microsoft.WindowsDesktop.App-LICENSE.txt' = Join-Path $desktop.PackageDirectory 'LICENSE'
    }
    foreach ($fileName in 'WPF-THIRD-PARTY-NOTICES.txt', 'WinForms-THIRD-PARTY-NOTICES.txt') {
        $path = Join-Path $noticeSources $fileName
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $manifest.sha256.$fileName) {
            throw "The vendored .NET notice has changed: $path"
        }
        $noticeFiles.Add($fileName, $path)
    }
    foreach ($path in $noticeFiles.Values) {
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
            throw "Required .NET notice is missing: $path"
        }
    }
    $destination = Join-Path $publishDirectory 'licenses/dotnet'
    New-Item -ItemType Directory -Force $destination | Out-Null
    foreach ($notice in $noticeFiles.GetEnumerator()) {
        Copy-Item -LiteralPath $notice.Value -Destination (Join-Path $destination $notice.Key) -Force
    }
}

if($Installer){
    $Publish=$true
    if(-not $InnoCompiler){
        $candidates=@(
            (Join-Path $repoRoot '.tools/InnoSetup/tools/ISCC.exe'),
            "${env:ProgramFiles(x86)}/Inno Setup 6/ISCC.exe",
            "$env:LOCALAPPDATA/Programs/Inno Setup 6/ISCC.exe"
        )
        $InnoCompiler=$candidates | Where-Object {Test-Path $_} | Select-Object -First 1
    }
    if(-not $InnoCompiler -or -not(Test-Path $InnoCompiler)){throw 'Provide Inno Setup 6 compiler path with -InnoCompiler.'}
}
$dotnetCommand=Get-Command dotnet -ErrorAction SilentlyContinue
$dotnetExe=if($dotnetCommand){$dotnetCommand.Source}else{Join-Path $env:USERPROFILE '.dotnet/dotnet.exe'}
if(-not(Test-Path $dotnetExe)){throw 'Install the .NET 10 SDK first: https://dotnet.microsoft.com/download/dotnet/10.0'}
Push-Location $repoRoot
try {
    & $dotnetExe build src/ScreenShot -c Release
    if($LASTEXITCODE -ne 0){throw 'Build failed'}
    & $dotnetExe run --project tests/ScreenShot.Tests -c Release
    if($LASTEXITCODE -ne 0){throw 'Core tests failed'}
    & $dotnetExe run --project tests/ScreenShot.IntegrationTests -c Release
    if($LASTEXITCODE -ne 0){throw 'Rendering tests failed'}
    if($Publish){
        $publishDirectory = 'artifacts/win-x64'
        $publishProperties = @(
            '-p:Configuration=Release'
            '-p:RuntimeIdentifier=win-x64'
            '-p:SelfContained=true'
            '-p:PublishSingleFile=true'
            '-p:IncludeNativeLibrariesForSelfExtract=true'
            '-p:DebugType=None'
            '-p:DebugSymbols=false'
        )
        & $dotnetExe publish src/ScreenShot @publishProperties -o $publishDirectory
        if($LASTEXITCODE -ne 0){throw 'Publish failed'}
        $packJson = & $dotnetExe msbuild src/ScreenShot/ScreenShot.csproj -nologo @publishProperties -t:ResolveFrameworkReferences -getItem:ResolvedRuntimePack -getProperty:NetCoreRoot
        if ($LASTEXITCODE -ne 0) { throw ('Could not resolve runtime packs: ' + ($packJson -join "`n")) }
        $publishRuntime = $packJson -join "`n" | ConvertFrom-Json
        Copy-RuntimeNotices $publishRuntime.Items.ResolvedRuntimePack $publishRuntime.Properties.NetCoreRoot $publishDirectory
        Copy-Item README.md artifacts/win-x64/README.md
        New-Item -ItemType Directory -Force artifacts/win-x64/docs/images | Out-Null
        Copy-Item docs/images/*.png artifacts/win-x64/docs/images/
        Compress-Archive -Path artifacts/win-x64/* -DestinationPath "artifacts/ScreenShot-$version-win-x64.zip" -Force
        if($Installer){
            & $InnoCompiler "/DAppVersion=$version" scripts/installer.iss
            if($LASTEXITCODE -ne 0){throw 'Installer compilation failed'}
        }
    }
} finally {Pop-Location}
