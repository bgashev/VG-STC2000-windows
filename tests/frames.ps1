# Форматы и тестовый кадр через Windows Media Capture. -Match: часть ID устройства
param([string]$Match='VID_04E8&PID_205A', [string]$Out='', [int]$W=0, [string]$Sub='')
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null=[Windows.Media.Capture.MediaCapture,Windows.Media.Capture,ContentType=WindowsRuntime]
$null=[Windows.Devices.Enumeration.DeviceInformation,Windows.Devices.Enumeration,ContentType=WindowsRuntime]
$null=[Windows.Storage.StorageFolder,Windows.Storage,ContentType=WindowsRuntime]
$ext=[System.WindowsRuntimeSystemExtensions].GetMethods()
$op=($ext|?{$_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'})[0]
$ac=($ext|?{$_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncAction'})[0]
function Await($o,$t){$k=$op.MakeGenericMethod($t).Invoke($null,@($o)); if(!$k.Wait(15000)){throw 'timeout 15s'}; $k.Result}
function AwaitA($o){$k=$ac.Invoke($null,@($o)); if(!$k.Wait(15000)){throw 'timeout 15s'}}
$devs=Await ([Windows.Devices.Enumeration.DeviceInformation]::FindAllAsync([Windows.Devices.Enumeration.DeviceClass]::VideoCapture)) ([Windows.Devices.Enumeration.DeviceInformationCollection])
foreach($d in $devs){ "DEVICE $($d.Name) | $($d.Id)"
 if($d.Id -notlike "*$Match*"){continue}
 try{
  $s=New-Object Windows.Media.Capture.MediaCaptureInitializationSettings; $s.VideoDeviceId=$d.Id; $s.StreamingCaptureMode='Video'
  $m=New-Object Windows.Media.Capture.MediaCapture; AwaitA ($m.InitializeAsync($s)); '  init OK'
  foreach($st in 'VideoPreview','VideoRecord','Photo'){ $p=@($m.VideoDeviceController.GetAvailableMediaStreamProperties($st)); "  ${st}: " + (($p|%{"$($_.Subtype) $($_.Width)x$($_.Height)@$([math]::Round($_.FrameRate.Numerator/[math]::Max(1,$_.FrameRate.Denominator)))"}|sort -Unique) -join ', ') }
  if($Out){
   if($W){ $q=@($m.VideoDeviceController.GetAvailableMediaStreamProperties('Photo'))|?{$_.Width -eq $W -and (!$Sub -or $_.Subtype -eq $Sub)}|select -First 1; AwaitA ($m.VideoDeviceController.SetMediaStreamPropertiesAsync('Photo',$q)) }
   $dir=Await ([Windows.Storage.StorageFolder]::GetFolderFromPathAsync((Split-Path $Out))) ([Windows.Storage.StorageFolder])
   $f=Await ($dir.CreateFileAsync((Split-Path $Out -Leaf),[Windows.Storage.CreationCollisionOption]::GenerateUniqueName)) ([Windows.Storage.StorageFile])
   Start-Sleep 2; AwaitA ($m.CapturePhotoToStorageFileAsync([Windows.Media.MediaProperties.ImageEncodingProperties,Windows.Media.MediaProperties,ContentType=WindowsRuntime]::CreateJpeg(),$f)); "  saved $($f.Path)" }
  $m.Dispose()
 }catch{ "  ERR $($_.Exception.Message) $($_.Exception.InnerException.Message) $($_.Exception.InnerException.InnerException.Message)" } }
