# Optional: run elevated only if Windows Firewall blocks discovery/receiving.
$ErrorActionPreference='Stop'
$runtime=Join-Path $PSScriptRoot 'runtime\node.exe'
if(!(Test-Path -LiteralPath $runtime)){throw 'Keep this script in the NearDrop Windows release folder.'}
New-NetFirewallRule -DisplayName 'NearDrop - Local network TCP' -Direction Inbound -Action Allow -Program $runtime -Protocol TCP -LocalPort 45878-45898 -RemoteAddress LocalSubnet -Profile Private
New-NetFirewallRule -DisplayName 'NearDrop - Local discovery UDP' -Direction Inbound -Action Allow -Program $runtime -Protocol UDP -LocalPort 45877 -RemoteAddress LocalSubnet -Profile Private
