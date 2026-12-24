# Installs the game driver the way the app does, sends effects like a game would, then removes it.
# The driver writes to a log (G29FF_LOG) instead of the wheel. Needs a connected G29 and tests/ditest.c built into build/.
$b = Join-Path (Split-Path $PSScriptRoot) 'build'
$null = [Reflection.Assembly]::LoadFile("$b\G29 Wheel Settings.exe")
$bad = 0
function Check($name, $ok) { if ($ok) { "OK    $name" } else { "HATA  $name"; $script:bad++ } }
function Run($exe, $log) {
    Remove-Item $log -ErrorAction SilentlyContinue
    $env:G29FF_LOG = $log
    $out = if ($exe -like '*.ps1') { powershell -NoProfile -ExecutionPolicy Bypass -File $exe } else { & $exe }
    $script:code = $LASTEXITCODE
    $script:text = $out -join "`n"
    if (Test-Path $log) { Get-Content $log } else { @() }
}
$D = [G29Ayar.ForceDriver]
# Do not touch a driver the user has installed.
$D::Folder = "$b\driver-test"
if ("$($D::Kind)" -ne 'None') { "surucu zaten kurulu: $($D::Kind)"; exit 1 }
# Start from known settings and put the user's own back at the end.
$limitKey = 'HKCU:\Software\G29 Wheel Settings'
$saved = Get-ItemProperty $limitKey -ErrorAction SilentlyContinue
$D::SetLimit(100); $D::SetCenterGap(0)
try {
    $D::Install()
    Check 'kurulum' ("$($D::Kind)" -eq 'Ours')
    foreach ($e in 'ditest', 'ditest32') {
        $l = Run "$b\$e.exe" "$b\$e.log"
        Check "$e hatasiz" ($code -eq 0)
        Check "$e siniri 0 olan direnc sertlestirmez" (-not ($l -match " \w1-0C-"))
        Check "$e sabit kuvvet, yay ve kapanis" ([bool]($l -match ' 11-08-C0-80') -and [bool]($l -match ' 21-0B-') -and [bool]($l -match ' 23-00') -and [bool]($l -match ' 13-00'))
    }
    $own = New-Object Threading.EventWaitHandle $false, 'ManualReset', $D::OwnForcesEvent
    $l = Run "$b\ditest.exe" "$b\muted.log"
    $own.Dispose()
    Check 'kendi ayarlarimda oyun susar' ($code -eq 0 -and $l.Count -gt 5 -and -not ($l -match '^\d+ [1248F]\w-(?!00-00-00-00-00-00)') -and -not ($l -match ' (11|F5)-'))

    $D::SetLimit(40); $env:G29FF_CRASH = '1'
    $l = Run "$b\ditest.exe" "$b\crash.log"
    Remove-Item Env:G29FF_CRASH
    $D::SetLimit(100)
    $levels = $l | Where-Object { $_ -match ' 11-08-(\w\w)' } | ForEach-Object { [Math]::Abs([Convert]::ToInt32(($_ -split '-')[2], 16) - 128) }
    $peak = ($levels | Measure-Object -Maximum).Maximum
    Check "tam guc sinirda kesilir ($peak/127, sinir 51)" ($peak -le 51 -and $peak -ge 40)
    Check 'sinirin altindaki kuvvet degismez' ($levels -contains 25 -or ($levels | Where-Object { $_ -ge 24 -and $_ -le 33 }))
    if (Test-Path "$b\wgi.ps1") { $l = Run "$b\wgi.ps1" "$b\wgi.log"; Check 'Windows.Gaming.Input kuvvet yollar' ([bool]($l -match ' 11-08-40-80')) }
    # Direksiyon ortadayken (POS 10/1000) sabit çekiş söner, uzaktayken (200/1000) aynen kalır.
    $D::SetCenterGap(50)
    $last = @{}
    foreach ($pos in 10, 200) {
        $env:G29FF_POS = "$pos"
        $l = Run "$b\ditest.exe" "$b\gap$pos.log"
        # İlk SetParameters çağrısından önceki son sabit kuvvet.
        $cut = 0; while ($cut -lt $l.Count -and $l[$cut] -notmatch 'Download a=0 b=100') { $cut++ }
        $f = $l[0..$cut] | Where-Object { $_ -match ' 11-08-' } | Select-Object -Last 1
        $last[$pos] = [Math]::Abs([Convert]::ToInt32(($f -split '-')[2], 16) - 128)
    }
    Remove-Item Env:G29FF_POS
    $D::SetCenterGap(0)
    Check "orta boslukta cekis soner ($($last[10])/127), disinda kalir ($($last[200])/127)" ($last[10] -le 25 -and $last[200] -eq 64)
    $vib = (Get-Content "$b\gap10.log" | Select-Object -Last 60 | Where-Object { $_ -match " 11-08-" } | ForEach-Object { [Math]::Abs([Convert]::ToInt32(($_ -split "-")[2], 16) - 128) } | Measure-Object -Maximum).Maximum
    Check "orta boslukta titresim gecer ($vib/127)" ($vib -ge 25)
    $l = Run "$b\ditest.exe" "$b\pos.log"
    $p = ($l | Where-Object { $_ -match "Position a=(\d+) b=(\w+)" } | Select-Object -First 1)
    $null = $p -match "Position a=(\d+) b=(\w+)"
    $w = New-Object G29Ayar.Wheel; $w.ReadOnly = $true; $w.Start(); Start-Sleep -Milliseconds 1500
    $real = [Math]::Round(($w.Input.Steering + 1) * 1000); $w.Dispose()
    Check "surucu direksiyon konumunu okur (surucu $($Matches[1]), uygulama $real)" ($Matches[2] -ne "0" -and [Math]::Abs([int]$Matches[1] - $real) -le 20)
    $old = New-Object Threading.EventWaitHandle $false, 'ManualReset', 'Local\G29ForceDriver.Active'
    Check 'eski surucuyle acik oyun fark edilir' $D::Outdated
    $old.Dispose()
    if (Get-Process forzahorizon6, eurotrucks2 -ErrorAction SilentlyContinue) { 'ATLANDI etkinlik (oyun acik)' }
    else { Check 'oyun kapaninca etkin gorunmez' (-not $D::Active) }
} finally {
    foreach ($n in 'MaxForce', 'CenterGap') {
        if ($null -eq $saved.$n) { Remove-ItemProperty $limitKey $n -ErrorAction SilentlyContinue }
        else { Set-ItemProperty $limitKey $n $saved.$n }
    }
    $D::Uninstall()
    Check 'kaldirma' ("$($D::Kind)" -eq 'None' -and -not (Get-ChildItem $D::Folder -Filter 'g29ff-*.dll' -ErrorAction SilentlyContinue))
}
"$bad HATA"; exit $bad
