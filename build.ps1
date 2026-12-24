# Builds "G29 Wheel Settings.exe" with the compiler that ships with Windows. -Test also builds and runs the tests.
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$out = Join-Path $root 'build'
New-Item -ItemType Directory -Force $out | Out-Null

# Icon: 256 px PNG inside an ICO container.
Add-Type -AssemblyName System.Drawing
$ico = Join-Path $out 'app.ico'
$bmp = New-Object Drawing.Bitmap 256, 256
$g = [Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = 'AntiAlias'
$light = [Drawing.Color]::FromArgb(236, 238, 241)
$g.FillEllipse((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(30, 33, 38))), 2, 2, 252, 252)
$g.DrawEllipse((New-Object Drawing.Pen $light, 24), 32, 32, 192, 192)
$spoke = New-Object Drawing.Pen $light, 22
$g.DrawLine($spoke, 36, 128, 100, 120)
$g.DrawLine($spoke, 220, 128, 156, 120)
$g.DrawLine($spoke, 128, 150, 128, 220)
$g.FillEllipse((New-Object Drawing.SolidBrush $light), 90, 90, 76, 76)
$g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(242, 163, 58))), 118, 18, 20, 28)
$g.Dispose()
$ms = New-Object IO.MemoryStream
$bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
$png = $ms.ToArray()
$bw = New-Object IO.BinaryWriter ([IO.File]::Create($ico))
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]1)
$bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([byte]0)
$bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$png.Length); $bw.Write([uint32]22)
$bw.Write($png); $bw.Close()

$common = @(
    '/nologo', '/optimize+', '/platform:anycpu', '/warn:4', '/codepage:65001',
    "/lib:$fw\WPF", '/r:PresentationFramework.dll', '/r:PresentationCore.dll', '/r:WindowsBase.dll',
    "/r:$fw\System.Xaml.dll", '/r:System.Web.Extensions.dll',
    "/resource:$root\src\MainWindow.xaml,MainWindow.xaml", "/resource:$ico,app.ico",
    "/resource:$root\driver\g29ff-x64.dll,g29ff-x64.dll", "/resource:$root\driver\g29ff-x86.dll,g29ff-x86.dll",
    "$root\src\App.cs", "$root\src\Wheel.cs", "$root\src\GameFeel.cs", "$root\src\ForceDriver.cs", "$root\src\Profiles.cs", "$root\src\Lang.cs"
)
& "$fw\csc.exe" /target:winexe "/win32icon:$ico" "/win32manifest:$root\src\app.manifest" "/out:$out\G29 Wheel Settings.exe" @common
if ($LASTEXITCODE) { exit 1 }

if ($Test) {
    # The app is AnyCPU; test it as 64-bit and 32-bit, both at the same time.
    $runs = foreach ($cpu in "x64", "x86") {
        $t = Join-Path $out "test-$cpu"
        New-Item -ItemType Directory -Force $t | Out-Null
        $opts = $common -replace "^/platform:.*", "/platform:$cpu"
        & "$fw\csc.exe" /target:exe /main:G29Ayar.Tests "/out:$t\Tests.exe" @opts "$root\tests\Tests.cs" | Out-Host
        if ($LASTEXITCODE) { exit 1 }
        $p = Start-Process "$t\Tests.exe" "`"$t`"" -PassThru -WindowStyle Hidden -RedirectStandardOutput "$t\log.txt"
        $null = $p.Handle   # keeps ExitCode readable
        [pscustomobject]@{ Cpu = $cpu; Process = $p; Log = "$t\log.txt" }
    }
    $bad = 0
    foreach ($r in $runs) {
        if (-not $r.Process.WaitForExit(60000)) { $r.Process.Kill(); $r.Process.WaitForExit() }
        "--- $($r.Cpu)"
        Get-Content $r.Log -Encoding UTF8
        if ($r.Process.ExitCode) { $bad = 1 }
    }
    exit $bad
}
