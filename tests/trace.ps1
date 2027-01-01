# Запись USB-обмена во время открытия камеры. Запускать с правами администратора.
param([string]$Dir, [string]$Match='PID_205A&MI_02')
$o="$Dir\trace.txt"; "start $(Get-Date -f HH:mm:ss.fff)" | Out-File $o -Encoding utf8
logman stop stcusb -ets *>$null
logman create trace stcusb -o "$Dir\usb.etl" -ets -nb 128 640 -bs 128 -p Microsoft-Windows-USB-UCX 0xffffffffffffffff 0xff | Out-File $o -Append -Encoding utf8
logman update trace stcusb -ets -p Microsoft-Windows-USB-USBHUB3 0xffffffffffffffff 0xff | Out-File $o -Append -Encoding utf8
logman update trace stcusb -ets -p Microsoft-Windows-USBVideo 0xffffffffffffffff 0xff | Out-File $o -Append -Encoding utf8
$p=Start-Process powershell -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSScriptRoot\frames.ps1`" -Match `"$Match`"" -PassThru -WindowStyle Hidden -RedirectStandardOutput "$Dir\open.txt"
if(!$p.WaitForExit(25000)){ $p.Kill() }
logman stop stcusb -ets | Out-File $o -Append -Encoding utf8
"end $(Get-Date -f HH:mm:ss.fff)" | Out-File $o -Append -Encoding utf8
