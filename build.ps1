[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$compiler = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The Windows .NET Framework 4.x compiler was not found.'
}

$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$staging = Join-Path ([IO.Path]::GetTempPath()) ('krita-splash-build-' + [Guid]::NewGuid().ToString('N'))
try {
    $module = Join-Path $staging 'native_splash_switch'
    $assets = Join-Path $module 'assets'
    New-Item -ItemType Directory -Path $assets -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $root 'plugin\native_splash_switch.desktop') -Destination $staging
    foreach ($file in '__init__.py', 'manual.html') {
        Copy-Item -LiteralPath (Join-Path $root "plugin\native_splash_switch\$file") -Destination $module
    }
    foreach ($file in 'splash.kra', 'splash.png') {
        Copy-Item -LiteralPath (Join-Path $root "assets\$file") -Destination $assets
    }
    $helper = Join-Path $assets 'Krita Splash Switch.exe'
    $switchSource = Join-Path $root 'src\SplashSwitch.cs'
    $creditSource = Join-Path $root 'src\SplashCredit.cs'
    & $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$helper" $switchSource $creditSource
    if ($LASTEXITCODE -ne 0) { throw 'Failed to build Krita Splash Switch.' }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = "$staging.zip"
    [IO.Compression.ZipFile]::CreateFromDirectory($staging, $archive)
    # Krita's plugin importer looks for an explicit module directory entry.
    $zip = [IO.Compression.ZipFile]::Open($archive, [IO.Compression.ZipArchiveMode]::Update)
    try {
        if (-not $zip.GetEntry('native_splash_switch/')) {
            $zip.CreateEntry('native_splash_switch/') | Out-Null
        }
    } finally {
        $zip.Dispose()
    }
    $setup = Join-Path $dist 'Native-Splash-Switch-Setup.exe'
    $setupSource = Join-Path $root 'src\Setup.cs'
    & $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /reference:System.IO.Compression.dll "/resource:$archive,PluginPackage.zip" "/out:$setup" $setupSource
    if ($LASTEXITCODE -ne 0) { throw 'Failed to build Native Splash Switch Setup.' }
    Copy-Item -LiteralPath $archive -Destination (Join-Path $dist 'Native-Splash-Switch-Plugin.zip') -Force
    Write-Output $dist
} finally {
    if (Test-Path -LiteralPath $staging) {
        $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
        $resolved = (Resolve-Path -LiteralPath $staging).ProviderPath
        if ((Split-Path -Parent $resolved).TrimEnd('\') + '\' -eq $tempRoot) {
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    }
    if ($archive -and (Test-Path -LiteralPath $archive)) {
        Remove-Item -LiteralPath $archive
    }
}
