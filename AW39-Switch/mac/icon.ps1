# Package the same vector-drawn application mark as the Windows tray icon.
$ErrorActionPreference = 'Stop'
$appRoot = Split-Path -LiteralPath $PSScriptRoot
$work = Join-Path $appRoot '.build'
New-Item -ItemType Directory -Force -Path $work | Out-Null
$generator = Join-Path $work 'MakeIcon.exe'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /optimize+ /r:System.Drawing.dll "/out:$generator" (Join-Path $appRoot 'tools\MakeIcon.cs')
if ($LASTEXITCODE -ne 0) {throw 'Failed to compile the application mark.'}
$frame=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes($generator)).GetType('MakeIcon').GetMethod('Frame',[Reflection.BindingFlags]'Static,NonPublic')
$sizes = [ordered]@{ icp4=16; icp5=32; icp6=64; ic07=128; ic08=256; ic09=512; ic10=1024; ic11=32; ic12=64; ic13=256; ic14=512 }
$dir=Join-Path $PSScriptRoot 'AW39.icns'
$dest=[IO.BinaryWriter]::new([IO.File]::Create($dir))
try {
    $dest.Write([Text.Encoding]::ASCII.GetBytes('icns'))
    $dest.Write([int]0)
    foreach ($pair in $sizes.GetEnumerator()) {
        [byte[]]$bytes=$frame.Invoke($null,([object[]]@($pair.Value)))
        $dest.Write([Text.Encoding]::ASCII.GetBytes([string]$pair.Key))
        $dest.Write([Net.IPAddress]::HostToNetworkOrder([int]($bytes.Length+8)))
        $dest.Write($bytes)
    }
    $dest.BaseStream.Position=4
    $dest.Write([Net.IPAddress]::HostToNetworkOrder([int]$dest.BaseStream.Length))
} finally { $dest.Dispose() }
Write-Output "Created $dir"
