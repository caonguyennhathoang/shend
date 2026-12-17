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
if (!$Sdk) { throw 'Pass -Sdk or set SHADROP_SDK to the toolchain directory. See README.md.' }
$Sdk = (Resolve-Path $Sdk).Path
function Check($name) { if ($LASTEXITCODE -ne 0) { throw "$name failed ($LASTEXITCODE)" } }
if (!$AndroidOnly) {
  $desktop = Join-Path $release 'NearDrop-Windows-x64'
  New-Item -ItemType Directory -Force -Path $desktop,(Join-Path $desktop 'runtime') | Out-Null
  $wv = Join-Path $Sdk 'webview2'
  Copy-Item -LiteralPath "$wv\lib\net462\Microsoft.Web.WebView2.Core.dll","$wv\lib\net462\Microsoft.Web.WebView2.WinForms.dll","$wv\runtimes\win-x64\native\WebView2Loader.dll" -Destination $desktop
  Copy-Item -LiteralPath (Get-Command node.exe).Source -Destination "$desktop\runtime\node.exe"
  Copy-Item -LiteralPath "$project\server.cjs","$project\key-store.cjs","$project\README.md" -Destination $desktop
  Copy-Item -LiteralPath "$project\public" -Destination $desktop -Recurse -Force
  & node "$project/node_modules/esbuild/bin/esbuild" "$project/tls.cjs" --bundle --platform=node "--outfile=$desktop/tls.cjs"
  Check "TLS helper bundle"
  & node "$project/node_modules/esbuild/bin/esbuild" "$project/features.cjs" --bundle --platform=node "--outfile=$desktop/features.cjs"
  Check "Feature bundle"
  Add-Type -AssemblyName System.Drawing
  $bitmap = New-Object Drawing.Bitmap(128,128)
  $g = [Drawing.Graphics]::FromImage($bitmap)
  $g.SmoothingMode='AntiAlias'
  $blue=New-Object Drawing.SolidBrush([Drawing.Color]::FromArgb(53,95,232))
  $g.Clear([Drawing.Color]::Transparent)
  $g.FillEllipse($blue,3,3,122,122)
  $shape=New-Object Drawing.Drawing2D.GraphicsPath
  $shape.AddPolygon([Drawing.Point[]]@('29,59','98,29','70,100','59,70'))
  $g.FillPath([Drawing.Brushes]::White,$shape)
  $pen=New-Object Drawing.Pen($blue,5)
  $g.DrawLine($pen,60,68,79,49)
  $ico=Join-Path $build 'NearDrop.ico'
  $stream=[IO.File]::Create($ico)
  [Drawing.Icon]::FromHandle($bitmap.GetHicon()).Save($stream)
  $stream.Close();$pen.Dispose();$shape.Dispose();$g.Dispose();$blue.Dispose();$bitmap.Dispose()
  & "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 "/win32icon:$ico" "/out:$desktop\NearDrop.exe" /r:System.Net.Http.dll /r:System.Web.Extensions.dll "/r:$desktop\Microsoft.Web.WebView2.Core.dll" "/r:$desktop\Microsoft.Web.WebView2.WinForms.dll" "$project\Desktop.cs"
  Check 'Windows compiler'
  Copy-Item -LiteralPath "$project\scripts\allow-firewall.ps1" -Destination $desktop
  Compress-Archive -LiteralPath $desktop -DestinationPath "$release\NearDrop-0.4.2-Windows-x64.zip" -Force
  Write-Output "Windows: $desktop\NearDrop.exe"
}
if (!$WindowsOnly) {
  $apkVersion=([xml](Get-Content -LiteralPath "$project\android\AndroidManifest.xml" -Raw)).manifest.GetAttribute('versionName','http://schemas.android.com/apk/res/android')
  if (!$Java) {
    $Java=(Get-Command java.exe -ErrorAction Stop).Source
  }
  $javaBin = Split-Path $Java
  $bt = Join-Path $Sdk 'android-15'
  $androidJar = Join-Path $Sdk 'android-35\android.jar'
  $android = Join-Path $build 'android'
  $classes = Join-Path $android 'classes'
  $dex = Join-Path $android 'dex'
  $res = Join-Path $android 'res\drawable'
  New-Item -ItemType Directory -Force -Path $classes,$dex,$res | Out-Null
  '<vector xmlns:android="http://schemas.android.com/apk/res/android" android:width="108dp" android:height="108dp" android:viewportWidth="108" android:viewportHeight="108"><path android:fillColor="#355FE8" android:pathData="M0,0h108v108h-108z"/><path android:fillColor="#FFFFFF" android:pathData="M27,50L82,27L60,83L51,60z"/><path android:strokeColor="#355FE8" android:strokeWidth="3" android:pathData="M51,60L67,44"/></vector>' | Set-Content -LiteralPath "$res\icon.xml" -Encoding UTF8
  & $Java -jar "$Sdk\ecj.jar" -proc:none -encoding UTF-8 -nowarn -1.8 -classpath $androidJar -d $classes "$project\android\MainActivity.java" "$project\android\TransferService.java"
  Check 'Android Java compiler'
  $classFiles = (Get-ChildItem -LiteralPath $classes -Filter '*.class' -Recurse).FullName
  & $Java -cp "$bt\lib\d8.jar" com.android.tools.r8.D8 --min-api 29 --lib $androidJar --output $dex $classFiles
  Check 'Android DEX compiler'
  & "$bt\aapt.exe" package -f -M "$project\android\AndroidManifest.xml" -S (Join-Path $android 'res') -A "$project\public" -I $androidJar -F "$dex\raw.apk"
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
    & $Java -jar "$bt\lib\apksigner.jar" sign --ks $keyFile --ks-pass env:NEARDROP_SIGNING_PASSWORD --out "$release\NearDrop-$apkVersion.apk" "$dex\aligned.apk"
    Check 'APK signing'
    & $Java -jar "$bt\lib\apksigner.jar" verify --verbose "$release\NearDrop-$apkVersion.apk"
    Check 'APK signature verification'
  } finally { $env:NEARDROP_SIGNING_PASSWORD=$null }
  Write-Output "Android: $release\NearDrop-$apkVersion.apk"
}
Get-ChildItem -LiteralPath $release -File | Where-Object Extension -in '.zip','.apk' | Get-FileHash -Algorithm SHA256 | Format-Table -AutoSize
