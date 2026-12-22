# Builds InputLock.exe with the C# compiler that ships with Windows (.NET Framework 4.8).
# Nothing to install.   .\build.ps1            -> test build (60 s safety auto-unlock)
#                       .\build.ps1 -Release   -> final build (no auto-unlock)
param([switch]$Release, [string]$Out = "")
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$build = Join-Path $root 'build'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $build, $dist | Out-Null

# 1. Icons
& $csc /nologo /target:exe /out:"$build\MakeIcons.exe" /r:System.Drawing.dll "$root\tools\MakeIcons.cs"
if ($LASTEXITCODE) { throw 'icon tool build failed' }
& "$build\MakeIcons.exe" $build
if ($LASTEXITCODE) { throw 'icon generation failed' }

# 2. App
$cscArgs = @('/nologo', '/target:winexe', '/optimize+', '/platform:anycpu', '/warn:4',
    $(if ($Out) { "/out:$Out" } else { "/out:$dist\InputLock.exe" }), "/win32icon:$build\app.ico", "/win32manifest:$root\src\app.manifest",
    "/resource:$build\app.ico,app.ico", "/resource:$build\tray_open.ico,tray_open.ico",
    "/resource:$build\tray_locked.ico,tray_locked.ico",
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll')
if (-not $Release) { $cscArgs += '/define:TESTBUILD' }
$cscArgs += (Get-ChildItem "$root\src\*.cs" | ForEach-Object { $_.FullName })
& $csc $cscArgs
if ($LASTEXITCODE) { throw 'app build failed' }

# 3. Test harness (build\LockTest.exe <path to InputLock.exe> <work dir> [--release])
& $csc /nologo /target:exe /platform:anycpu "/out:$build\LockTest.exe" "$root\tests\LockTest.cs"
if ($LASTEXITCODE) { throw 'test harness build failed' }
$kind = if ($Release) { 'release' } else { 'TEST build (60 s safety auto-unlock)' }
"Built $(if ($Out) { $Out } else { "$dist\InputLock.exe" })  [$kind]  $([math]::Round((Get-Item $(if ($Out) { $Out } else { "$dist\InputLock.exe" })).Length / 1KB)) KB"
