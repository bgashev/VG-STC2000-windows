# Полный цикл на настоящей системе, с правами администратора: обновление, удаление, установка через окно
param([string]$Out,[string]$Exe)
$dir='C:\Program Files\StcCam'; $key='HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\StcCam'
function Say($s){ "$(Get-Date -f HH:mm:ss) $s" | Out-File $Out -Append -Encoding utf8 }
function State($n){ $s=Get-Service StcCam -EA SilentlyContinue; $c=(Get-PnpDevice -PresentOnly | ? InstanceId -like 'USB\VID_04E8&PID_205A&MI_00*').Problem
 Say "$n | service=$($s.Status) dir=$(Test-Path $dir) files=$((Get-ChildItem $dir -EA SilentlyContinue).Name -join ',') apps=$((Get-ItemProperty $key -EA SilentlyContinue).DisplayName) tvcam=$c oldlog=$(Test-Path C:\ProgramData\StcCam)" }
'' | Out-File $Out -Encoding utf8
State 'before'
$p=Start-Process $Exe 'install /quiet' -PassThru -Wait; Start-Sleep 3; State "quiet install exit=$($p.ExitCode)"
$p=Start-Process "$dir\StcCam.exe" 'uninstall /quiet' -PassThru -Wait; Start-Sleep 5; State "quiet uninstall exit=$($p.ExitCode)"
$p=Start-Process $Exe -PassThru; Say 'window open'
if(!$p.WaitForExit(100000)){ Say 'window still open after 100s' }
if(!(Get-Service StcCam -EA SilentlyContinue)){ if(!$p.HasExited){$p.Kill()}; $q=Start-Process $Exe 'install /quiet' -PassThru -Wait; Say "fallback install exit=$($q.ExitCode)" }
Start-Sleep 2; State 'final'; Say 'end'
