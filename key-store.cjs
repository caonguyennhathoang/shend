const {spawnSync}=require('node:child_process');
function dpapi(value,decrypt=false){
 if(process.platform!=='win32')throw new Error('DPAPI requires Windows');
 const operation=decrypt?'Unprotect':'Protect';
 const script=`$ErrorActionPreference='Stop';Add-Type -AssemblyName System.Security;$b=[Convert]::FromBase64String([Console]::In.ReadToEnd());$r=[Security.Cryptography.ProtectedData]::${operation}($b,$null,[Security.Cryptography.DataProtectionScope]::CurrentUser);[Console]::Out.Write([Convert]::ToBase64String($r))`;
 const r=spawnSync('powershell.exe',['-NoProfile','-NonInteractive','-Command',script],{input:value,encoding:'utf8',windowsHide:true,timeout:15000});
 if(r.status!==0||r.error)throw new Error('Không mở được khóa DPAPI. Dữ liệu cũ được giữ nguyên.');return r.stdout.trim();
}
module.exports={dpapi};
