[CmdletBinding()]
param(
    [switch]$Test,
    [switch]$CheckTray,
    [switch]$CheckCapture,
    [switch]$Package,
    [string]$OutputFolder = $PSScriptRoot
)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw 'The Windows .NET Framework 4 compiler was not found.' }
$work = Join-Path $PSScriptRoot '.build'
New-Item -ItemType Directory -Force -Path $work, $OutputFolder | Out-Null
$OutputFolder = (Resolve-Path -LiteralPath $OutputFolder).Path
$src = Join-Path $PSScriptRoot 'src'
$assets = Join-Path $PSScriptRoot 'assets'
$metadata = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\UnionMetadata'
$winmd = Get-ChildItem -LiteralPath $metadata -Directory -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -match '^10\.0\.\d+\.\d+$' } | Sort-Object { [version]$_.Name } -Descending |
    ForEach-Object { Join-Path $_.FullName 'Windows.winmd' } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $winmd) { throw 'Rebuilding requires the Windows 10 or 11 SDK with Windows.winmd.' }
$tests = Join-Path $PSScriptRoot 'tests'
$sourceFiles = @(Get-ChildItem -LiteralPath $src -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
$iconBuilder = Join-Path $work 'MakeIcon.exe'
$icon = Join-Path $work 'AW39.ico'
$binary = Join-Path $OutputFolder 'AW39 Switch.exe'

function Invoke-Aw39Compiler {
    param([string[]]$Flags)
    & $compiler /nologo /warnaserror+ /optimize+ /codepage:65001 @Flags
    if ($LASTEXITCODE -ne 0) { throw 'AW39 compilation failed.' }
}

Invoke-Aw39Compiler @('/r:System.Drawing.dll',"/out:$iconBuilder",(Join-Path $PSScriptRoot 'tools\MakeIcon.cs'))
& $iconBuilder $icon
if ($LASTEXITCODE -ne 0) { throw 'AW39 icon generation failed.' }
$common = @('/r:System.Web.Extensions.dll','/r:System.Xaml.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll',
    '/r:System.Runtime.dll','/r:System.Runtime.WindowsRuntime.dll','/r:System.Runtime.InteropServices.WindowsRuntime.dll',
    "/r:$winmd","/resource:$assets\Desktop.png,Desktop.png",
    "/r:$framework\WPF\WindowsBase.dll","/r:$framework\WPF\PresentationFramework.dll","/r:$framework\WPF\PresentationCore.dll",
    "/resource:$src\Main.xaml,Main.xaml","/resource:$src\DisplayCheck.xaml,DisplayCheck.xaml",
    "/win32manifest:$src\app.manifest","/win32icon:$icon")
if ($Test -or $CheckTray) {
    $core = Join-Path $work 'SwitchTests.exe'
    $ui = Join-Path $work 'EditorTests.exe'
    $suite = $common + $sourceFiles + @((Join-Path $tests 'SwitchTests.cs'))
    Invoke-Aw39Compiler (@('/main:SwitchTests',"/out:$core") + $suite)
    & $core
    if ($LASTEXITCODE -ne 0) { throw 'AW39 logic checks failed.' }
    $suite += (Join-Path $tests 'EditorTests.cs')
    Invoke-Aw39Compiler (@('/main:AwSwitch.Editor',"/out:$ui") + $suite)
    & $ui $work --countdown
    if ($LASTEXITCODE -ne 0) { throw 'AW39 editor checks failed.' }
    if ($CheckTray) {
        $testExe = Join-Path $work 'TrayTests.exe'
        Invoke-Aw39Compiler (@('/main:AwSwitch.TrayRunner',"/out:$testExe") + $suite + @((Join-Path $tests 'TrayTests.cs')))
        & $testExe
        if ($LASTEXITCODE -ne 0) { throw 'AW39 tray checks failed.' }
    }
}
if ($CheckCapture) {
    $testExe = Join-Path $work 'CaptureTests.exe'
    Invoke-Aw39Compiler (@('/main:CaptureTests',"/out:$testExe") + $common + $sourceFiles + @((Join-Path $tests 'CaptureTests.cs')))
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw 'The Windows capture test failed.' }
}
Invoke-Aw39Compiler (@('/target:winexe','/main:AwSwitch.Program',"/out:$binary") + $common + $sourceFiles)
Write-Output "Built $binary"
if ($Package) {
    $zip = Join-Path $OutputFolder 'AW39-Switch.zip'
    $parts = @($binary,(Join-Path $PSScriptRoot 'README.md'),(Join-Path $PSScriptRoot 'build.ps1'),$src,$tests,$assets,(Join-Path $PSScriptRoot 'tools'))
    Compress-Archive -LiteralPath $parts -DestinationPath $zip -Force
    Write-Output "Created $zip"
}
