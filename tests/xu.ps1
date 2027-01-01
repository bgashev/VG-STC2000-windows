# Читает элементы управления блоков расширения камеры (только чтение)
param([string]$Match='PID_205A&MI_02')
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using System.Text; using Microsoft.Win32.SafeHandles;
public static class Xu {
 [DllImport("kernel32.dll",SetLastError=true,CharSet=CharSet.Unicode)] static extern SafeFileHandle CreateFile(string n,uint a,uint s,IntPtr p,uint c,uint f,IntPtr t);
 [DllImport("kernel32.dll",SetLastError=true)] static extern bool DeviceIoControl(SafeFileHandle h,uint c,byte[] i,int il,byte[] o,int ol,out int r,IntPtr ov);
 const uint KS=0x2F0003;
 static int Call(SafeFileHandle h,Guid set,uint id,uint flags,uint node,byte[] o,out int err){ byte[] p=new byte[32]; set.ToByteArray().CopyTo(p,0); BitConverter.GetBytes(id).CopyTo(p,16); BitConverter.GetBytes(flags).CopyTo(p,20); BitConverter.GetBytes(node).CopyTo(p,24);
  int r; bool ok=DeviceIoControl(h,KS,p,node==0xffffffff?24:32,o,o==null?0:o.Length,out r,IntPtr.Zero); err=ok?0:Marshal.GetLastWin32Error(); return r; }
 public static void Run(string path){ using(var h=CreateFile(path,0xC0000000,3,IntPtr.Zero,3,0,IntPtr.Zero)){ if(h.IsInvalid){Console.WriteLine("open error "+Marshal.GetLastWin32Error());return;}
  Guid topo=new Guid("720D4AC0-7533-11D0-A5D6-28DB04C10000"); int e; byte[] b=new byte[4096]; int n=Call(h,topo,1,1,0xffffffff,b,out e); Console.WriteLine("nodes err="+e+" bytes="+n);
  string[] g={"BA2B92D9-26F2-4294-42AE-E4EB4D68DD06","DF5DCD12-7D5F-4BBA-BB6D-4B625ADD5272"};
  int cnt=BitConverter.ToInt32(b,4); for(int k=0;k<cnt;k++) Console.WriteLine("node "+k+" "+new Guid(Sub(b,8+16*k,16)));
  foreach(string s in g) for(uint node=0;node<cnt;node++) for(uint id=1;id<=19;id++){ int len=Call(h,new Guid(s),id,0x10000001,node,null,out e); if(e!=234||len<=0||len>4096) continue; byte[] d=new byte[len]; Call(h,new Guid(s),id,0x10000001,node,d,out e); Console.WriteLine(s.Substring(0,8)+" node="+node+" sel="+id+" len="+len+" err="+e+" cur="+BitConverter.ToString(d,0,Math.Min(len,48))); }
 } }
 static byte[] Sub(byte[] b,int o,int n){ byte[] r=new byte[n]; Array.Copy(b,o,r,0,n); return r; }
}
'@
foreach($d in Get-PnpDevice -PresentOnly -Class Camera | ? InstanceId -like "*$Match*"){ $p='\\?\'+($d.InstanceId -replace '\\','#')+'#{e5323777-f976-4f5b-9b55-b94699c46e44}\GLOBAL'; $p; [Xu]::Run($p) }
