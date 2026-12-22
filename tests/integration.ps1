# Installs the app, presses the real key and checks what Windows plays to.
# The check uses AudioDeviceCmdlets, a separate project, so the app does not grade itself.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -Namespace Native -Name Keys -MemberDefinition @'
[DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
[DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr w, int id, uint mods, uint key);
[DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr w, int id);
'@
$script:failed = 0
New-Item shots -ItemType Directory -Force | Out-Null

function Check($ok, $what) {
    if ($ok) { Write-Host "ok    $what" } else { Write-Host "FAIL  $what"; $script:failed++ }
}
function Press([byte[]]$keys) {
    foreach ($k in $keys) { [Native.Keys]::keybd_event($k, 0, 0, [UIntPtr]::Zero) }
    [array]::Reverse($keys)
    foreach ($k in $keys) { [Native.Keys]::keybd_event($k, 0, 2, [UIntPtr]::Zero) }
}
function Now { (Get-AudioDevice -Playback).ID }
function WaitFor($id) {
    for ($i = 0; $i -lt 40; $i++) { if ((Now) -eq $id) { return $true }; Start-Sleep -Milliseconds 50 }
    return $false
}
function Shot($name) {
    try {
        $b = [Windows.Forms.SystemInformation]::VirtualScreen
        $bmp = New-Object Drawing.Bitmap $b.Width, $b.Height
        $g = [Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size)
        $bmp.Save("$PWD\shots\$name.png")
    } catch { Write-Host "no screenshot: $_" }
}
# Start-Process -Wait would also wait for the copy that the installer leaves running.
function Run-App($file, [string[]]$arguments) {
    if ($arguments) { $p = Start-Process $file -ArgumentList $arguments -PassThru } else { $p = Start-Process $file -PassThru }
    [void]$p.Handle   # keeps the exit code readable
    if (-not $p.WaitForExit(30000)) { Shot 'stuck'; $p.Kill(); throw "$file $arguments did not finish" }
    return $p.ExitCode
}
function Start-App($arguments) {
    if ($arguments) { Start-Process $installed -ArgumentList $arguments } else { Start-Process $installed }
    Start-Sleep 3
}

$outputs = @(Get-AudioDevice -List | Where-Object Type -eq 'Playback')
if ($outputs.Count -lt 2) { throw "Two sound outputs are needed, found $($outputs.Count)." }
$phones = $outputs | Where-Object Name -like '*Hi-Fi Cable*' | Select-Object -First 1
$speakers = $outputs | Where-Object Name -notlike '*Hi-Fi Cable*' | Select-Object -First 1
if (-not $phones -or -not $speakers) { throw 'Both virtual sound cards are needed.' }
Write-Host "Headphones: $($phones.Name)`nSpeakers:   $($speakers.Name)"

$folder = "$env:LOCALAPPDATA\Programs\HeadphoneToggle"
$installed = "$folder\HeadphoneToggle.exe"
$settings = "$env:LOCALAPPDATA\HeadphoneToggle\settings.ini"
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
New-Item (Split-Path $settings) -ItemType Directory -Force | Out-Null
"hotkey=F7", "device=Headphones|$($phones.ID)|$($phones.Name)", "device=Speakers|$($speakers.ID)|$($speakers.Name)" |
    Set-Content $settings -Encoding UTF8
foreach ($o in $outputs | Where-Object { $_.ID -ne $phones.ID -and $_.ID -ne $speakers.ID }) { "device=Ignore|$($o.ID)|$($o.Name)" | Add-Content $settings -Encoding UTF8 }

Write-Host "`n-- Install by double-click"
[void](Run-App .\HeadphoneToggle.exe)
Start-Sleep 3
Check (Test-Path $installed) 'program is installed'
Check ((Get-ItemProperty $run).HeadphoneToggle -eq "`"$installed`" --background") 'starts with Windows'
Check (Test-Path "$([Environment]::GetFolderPath('Programs'))\HeadphoneToggle.lnk") 'is in the Start menu'
Check (@(Get-Process HeadphoneToggle -ErrorAction SilentlyContinue).Count -eq 1) 'is running once'
Shot '1-settings'

Write-Host "`n-- The key"
Set-AudioDevice -ID $speakers.ID | Out-Null
Start-Sleep 1
Press 0x76
Check (WaitFor $phones.ID) 'F7 goes from speakers to headphones'
Check ((Get-AudioDevice -PlaybackCommunication).ID -eq $phones.ID) 'calls follow too'
Start-Sleep -Milliseconds 400
Shot '2-headphones'
Press 0x76
Check (WaitFor $speakers.ID) 'F7 goes back to speakers'
Check ((Get-AudioDevice -PlaybackCommunication).ID -eq $speakers.ID) 'calls follow back'
Start-Sleep -Milliseconds 400
Shot '3-speakers'
$good = 0
for ($n = 0; $n -lt 30; $n++) {
    Press 0x76
    if ($n % 2) { $want = $speakers.ID } else { $want = $phones.ID }
    if (WaitFor $want) { $good++ }
}
Check ($good -eq 30) "30 presses in a row ($good correct)"

Write-Host "`n-- Other ways to switch"
Set-AudioDevice -ID $speakers.ID | Out-Null
[void](Run-App $installed @('--toggle'))
Check (WaitFor $phones.ID) '--toggle while it is running'
Set-AudioDevice -ID $speakers.ID | Out-Null
Start-Sleep 1
Press 0x76
Check (WaitFor $phones.ID) 'follows a change made in Windows itself'
[void](Run-App $installed @('--quit'))
Start-Sleep 2
Check (-not (Get-Process HeadphoneToggle -ErrorAction SilentlyContinue)) 'closes'
Press 0x76
Start-Sleep 1
Check ((Now) -eq $phones.ID) 'gives the key back when closed'
$code = Run-App $installed '--toggle'
Check ((WaitFor $speakers.ID) -and $code -eq 0) '--toggle while it is not running'

Write-Host "`n-- Another key"
(Get-Content $settings) -replace '^hotkey=.*', 'hotkey=Ctrl+Alt+H' | Set-Content $settings -Encoding UTF8
Start-App '--background'
Press 0x11, 0x12, 0x48
Check (WaitFor $phones.ID) 'Ctrl+Alt+H works'
Start-App '--background'
Check (@(Get-Process HeadphoneToggle).Count -eq 1) 'a second start does not run twice'
[void](Run-App $installed @('--quit'))
Start-Sleep 2

Write-Host "`n-- F7 already taken by another program"
(Get-Content $settings) -replace '^hotkey=.*', 'hotkey=F7' | Set-Content $settings -Encoding UTF8
[void][Native.Keys]::RegisterHotKey([IntPtr]::Zero, 99, 0, 0x76)
Start-App '--background'
Check ((Get-Content $settings) -contains 'hotkey=Ctrl+Alt+F7') 'falls back to Ctrl+Alt+F7'
Set-AudioDevice -ID $speakers.ID | Out-Null
Start-Sleep 1
Press 0x11, 0x12, 0x76
Check (WaitFor $phones.ID) 'and that key works'
[void][Native.Keys]::UnregisterHotKey([IntPtr]::Zero, 99)

Write-Host "`n-- Headphones unplugged"
Set-AudioDevice -ID $speakers.ID | Out-Null
# Switching off the whole virtual sound card looks the same to programs as pulling out a dongle.
$card = [regex]::Match($phones.Name, '\(([^()]+)\)$').Groups[1].Value
$pnp = Get-PnpDevice -Class MEDIA -PresentOnly | Where-Object FriendlyName -like "*$card*"
$pnp | Disable-PnpDevice -Confirm:$false
Start-Sleep 3
$left = @(Get-AudioDevice -List | Where-Object ID -eq $phones.ID).Count
if ($left -eq 0) {
    Press 0x11, 0x12, 0x76
    Start-Sleep -Milliseconds 600
    Shot '4-unplugged'
    Check ((Now) -eq $speakers.ID) 'stays on the speakers'
    Check ([bool](Get-Process HeadphoneToggle -ErrorAction SilentlyContinue)) 'keeps running'
    $pnp | Enable-PnpDevice -Confirm:$false
    Start-Sleep 3
    Set-AudioDevice -ID $speakers.ID | Out-Null
    Start-Sleep 1
    Press 0x11, 0x12, 0x76
    Check (WaitFor $phones.ID) 'works again once they are back'
} else { Check $false 'the test could unplug the headphones' }

[void](Run-App $installed @('--report', "$PWD\report.txt"))
Get-Content report.txt

Write-Host "`n-- Update and uninstall"
[void](Run-App .\HeadphoneToggle.exe)
Start-Sleep 3
Check (@(Get-Process HeadphoneToggle).Count -eq 1) 'updates while it is running'
Check ((Get-Content $settings) -contains 'hotkey=Ctrl+Alt+F7') 'an update keeps the settings'
[void](Run-App $installed @('--uninstall', '--quiet'))
Start-Sleep 2
Check (-not (Test-Path $folder) -and -not (Test-Path (Split-Path $settings))) 'uninstall removes its files'
Check (-not (Get-ItemProperty $run).HeadphoneToggle) 'uninstall removes the startup entry'
Check (-not (Get-Process HeadphoneToggle -ErrorAction SilentlyContinue)) 'uninstall stops it'

if ($script:failed) { Write-Host "`n$($script:failed) checks failed"; exit 1 }
Write-Host "`nEverything passed"
