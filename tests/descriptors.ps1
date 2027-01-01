# Дамп USB-дескрипторов камеры через хаб (только чтение)
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles;
public static class Hub {
 [DllImport("kernel32.dll",SetLastError=true,CharSet=CharSet.Unicode)] static extern SafeFileHandle CreateFile(string n,uint a,uint s,IntPtr p,uint c,uint f,IntPtr t);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool DeviceIoControl(SafeFileHandle h,uint c,byte[] i,int il,byte[] o,int ol,out int r,IntPtr ov);
 static byte[] Desc(SafeFileHandle h,int port,int type,int len){ byte[] b=new byte[12+len]; b[0]=(byte)port;b[4]=0x80;b[5]=6;b[7]=(byte)type;b[10]=(byte)len;b[11]=(byte)(len>>8); int r;
  if(!DeviceIoControl(h,0x220410,b,b.Length,b,b.Length,out r,IntPtr.Zero)) return new byte[0]; byte[] d=new byte[r-12]; Array.Copy(b,12,d,0,d.Length); return d; }
 public static void Run(string path){ using(var h=CreateFile(path,0x40000000,3,IntPtr.Zero,3,0,IntPtr.Zero)) for(int p=1;p<=30;p++){ byte[] b=new byte[1024]; b[0]=(byte)p; int r;
  if(!DeviceIoControl(h,0x220448,b,b.Length,b,b.Length,out r,IntPtr.Zero)) break; if(BitConverter.ToUInt16(b,12)!=0x04e8) continue;
  Console.WriteLine("port "+p+" speed="+b[23]+" DEVICE "+BitConverter.ToString(b,4,18)); var d=Desc(h,p,2,9); if(d.Length<4) continue; d=Desc(h,p,2,d[2]|d[3]<<8);
  for(int o=0;o+1<d.Length&&d[o]>1;o+=d[o]) Console.WriteLine(BitConverter.ToString(d,o,Math.Min(d[o],d.Length-o))); } }
}
'@
Get-PnpDevice -PresentOnly | ? InstanceId -match '^USB\\ROOT_HUB|^USB\\.*HUB' | % { [Hub]::Run('\\?\'+($_.InstanceId -replace '\\','#')+'#{f18a0e88-c30c-11d0-8815-00a0c906bed8}') }
