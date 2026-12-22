# Test machines have no sound card. This adds virtual ones (VB-CABLE and Hi-Fi Cable by VB-Audio).
# Only for throwaway test machines, never for your own PC.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
if (-not $env:GITHUB_ACTIONS) { throw 'This script is only meant for the GitHub test machine.' }

Set-Service audiosrv -StartupType Automatic
Start-Service audiosrv

$packs = @(
    @{ Url = 'https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack45.zip'; Setup = 'VBCABLE_Setup_x64.exe' },
    @{ Url = 'https://download.vb-audio.com/Download_CABLE/HiFiCableAsioBridgeSetup_v1007.zip'; Setup = 'HiFiCableAsioBridgeSetup.exe' }
)
foreach ($pack in $packs) {
    try {
        $dir = Join-Path $env:RUNNER_TEMP ([IO.Path]::GetFileNameWithoutExtension($pack.Url))
        Invoke-WebRequest $pack.Url -OutFile "$dir.zip" -UseBasicParsing
        Expand-Archive "$dir.zip" $dir -Force
        # Trusting the driver's publisher first stops Windows from asking about it.
        foreach ($cat in Get-ChildItem $dir -Recurse -Include *.cat, *.sys) {
            $cert = (Get-AuthenticodeSignature $cat.FullName).SignerCertificate
            if ($cert) {
                $file = "$dir-$($cert.Thumbprint).cer"
                [IO.File]::WriteAllBytes($file, $cert.RawData)
                Import-Certificate $file -CertStoreLocation Cert:\LocalMachine\TrustedPublisher | Out-Null
            }
        }
        $setup = Get-ChildItem $dir -Recurse -Filter $pack.Setup | Select-Object -First 1
        if (-not $setup) { Get-ChildItem $dir -Recurse | Select-Object -Expand Name; continue }
        $p = Start-Process $setup.FullName -ArgumentList '-i', '-h' -WorkingDirectory $setup.DirectoryName -PassThru
        if (-not $p.WaitForExit(90000)) { Write-Host "$($pack.Setup) did not finish"; $p.Kill() }
        else { Write-Host "$($pack.Setup) finished with $($p.ExitCode)" }
    }
    catch { Write-Host "$($pack.Url): $_" }
}
Restart-Service audiosrv -Force
Start-Sleep 5
Install-PackageProvider NuGet -MinimumVersion 2.8.5.201 -Force | Out-Null
Install-Module AudioDeviceCmdlets -Force -Scope CurrentUser
Get-AudioDevice -List | Format-Table Index, Default, DefaultCommunication, Type, Name -AutoSize | Out-String -Width 200
