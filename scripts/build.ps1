param(
  [string]$Sdk = $env:SHADROP_SDK,
  [string]$Java = '',
  [switch]$WindowsOnly,
  [switch]$AndroidOnly
)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$build = Join-Path $project 'build'
$release = Join-Path $project 'releases'
New-Item -ItemType Directory -Force -Path $build,$release | Out-Null
if (!$WindowsOnly -and !$Sdk) { throw 'Pass -Sdk or set SHADROP_SDK to the toolchain directory. See README.md.' }
if(!$WindowsOnly){$Sdk = (Resolve-Path $Sdk).Path}
function Check($name) { if ($LASTEXITCODE -ne 0) { throw "$name failed ($LASTEXITCODE)" } }
if (!$AndroidOnly) {
  $desktop = Join-Path $release 'Shend-0.7.1-Windows-x64'
  New-Item -ItemType Directory -Force -Path $desktop,(Join-Path $desktop 'runtime') | Out-Null
  Copy-Item -LiteralPath (Get-Command node.exe).Source -Destination "$desktop\runtime\node.exe"
  Copy-Item -LiteralPath "$project\server.cjs","$project\key-store.cjs","$project\chat.cjs","$project\README.md" -Destination $desktop
  New-Item -ItemType Directory -Force "$desktop\public" | Out-Null
  Copy-Item -LiteralPath "$project\assets\shend.png" -Destination "$desktop\public"
  Copy-Item -LiteralPath "$project\THIRD_PARTY_NOTICES.md","$project\LICENSE" -Destination $desktop
  Copy-Item -LiteralPath "$project\licenses" -Destination $desktop -Recurse -Force
  & node "$project/node_modules/esbuild/bin/esbuild" "$project/tls.cjs" --bundle --platform=node "--outfile=$desktop/tls.cjs"
  Check "TLS helper bundle"
  & node "$project/node_modules/esbuild/bin/esbuild" "$project/features.cjs" --bundle --platform=node "--outfile=$desktop/features.cjs"
  Check "Feature bundle"
  $ico=Join-Path $project "assets\shend.ico"
  & "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 "/win32icon:$ico" "/out:$desktop\Shend.exe" /r:System.Net.Http.dll /r:System.Web.Extensions.dll /optimize+ "$project\Desktop.cs" "$project\Messenger.cs"
  Check 'Windows compiler'
  Copy-Item -LiteralPath "$project\scripts\allow-firewall.ps1" -Destination $desktop
  Compress-Archive -LiteralPath $desktop -DestinationPath "$release\Shend-0.7.1-Windows-x64.zip" -Force
  Write-Output "Windows: $desktop\Shend.exe"
}
if (!$WindowsOnly) {
  $apkVersion=([xml](Get-Content -LiteralPath "$project\android\AndroidManifest.xml" -Raw)).manifest.GetAttribute('versionName','http://schemas.android.com/apk/res/android')
  if (!$Java) {
    $Java=(Get-Command java.exe -ErrorAction Stop).Source
  }
  $javaBin = Split-Path $Java
  $bt = Join-Path $Sdk 'android-15'
  $androidJar = Join-Path $Sdk 'android-35\android.jar'
  $android = Join-Path $build "android-$apkVersion"
  $classes = Join-Path $android 'classes'
  $dex = Join-Path $android 'dex'
  $res = Join-Path $android 'res\drawable'
  New-Item -ItemType Directory -Force -Path $classes,$dex,$res | Out-Null
  Copy-Item -LiteralPath "$project\assets\shend.png" -Destination "$res\shend_icon.png" -Force
  & $Java -jar "$Sdk\ecj.jar" -proc:none -encoding UTF-8 -nowarn -1.8 -classpath $androidJar -d $classes "$project\android\MainActivity.java" "$project\android\TransferService.java" "$project\android\NativeScreen.java" "$project\android\DiscoveryTargets.java" "$project\android\CameraQueue.java" "$project\android\CameraScreen.java" "$project\android\ChatStore.java" "$project\android\MessengerScreen.java"
  Check 'Android Java compiler'
  $classFiles = (Get-ChildItem -LiteralPath $classes -Filter '*.class' -Recurse).FullName
  & $Java -cp "$bt\lib\d8.jar" com.android.tools.r8.D8 --min-api 29 --lib $androidJar --output $dex $classFiles
  Check 'Android DEX compiler'
  & "$bt\aapt.exe" package -f -M "$project\android\AndroidManifest.xml" -S (Join-Path $android 'res') -I $androidJar -F "$dex\raw.apk"
  Check 'Android resource packaging'
  Push-Location $dex
  try { & "$bt\aapt.exe" add raw.apk classes.dex; Check 'DEX packaging' } finally { Pop-Location }
  & "$bt\zipalign.exe" -f 4 "$dex\raw.apk" "$dex\aligned.apk"
  Check 'APK alignment'
  $private=Join-Path $env:LOCALAPPDATA 'NearDrop\Signing'
  New-Item -ItemType Directory -Force -Path $private | Out-Null
  $keyFile=Join-Path $private 'release.p12'
  $passFile=Join-Path $private 'password.dpapi'
  try {
    if (!(Test-Path -LiteralPath $keyFile)) {
      $env:NEARDROP_SIGNING_PASSWORD=[guid]::NewGuid().ToString('N')
      ConvertFrom-SecureString (ConvertTo-SecureString $env:NEARDROP_SIGNING_PASSWORD -AsPlainText -Force) | Set-Content -LiteralPath $passFile
      & "$javaBin\keytool.exe" -genkeypair -alias neardrop -keystore $keyFile -storepass:env NEARDROP_SIGNING_PASSWORD -keyalg RSA -keysize 3072 -validity 10000 -dname CN=NearDrop
      Check 'Signing key generation'
    } else { $env:NEARDROP_SIGNING_PASSWORD=[System.Net.NetworkCredential]::new('',(Get-Content -LiteralPath $passFile | ConvertTo-SecureString)).Password }
    & $Java -jar "$bt\lib\apksigner.jar" sign --ks $keyFile --ks-pass env:NEARDROP_SIGNING_PASSWORD --out "$release\Shend-$apkVersion.apk" "$dex\aligned.apk"
    Check 'APK signing'
    & $Java -jar "$bt\lib\apksigner.jar" verify --verbose "$release\Shend-$apkVersion.apk"
    Check 'APK signature verification'
  } finally { $env:NEARDROP_SIGNING_PASSWORD=$null }
  Write-Output "Android: $release\Shend-$apkVersion.apk"
}
Get-ChildItem -LiteralPath $release -File | Where-Object Extension -in '.zip','.apk' | Get-FileHash -Algorithm SHA256 | Format-Table -AutoSize
