# WiFiGuard Android 构建脚本（无 Gradle，直接调用 SDK 工具链）
$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$sdk  = 'E:\Android\Sdk'
$bt   = Join-Path $sdk 'build-tools\34.0.0'
$plat = Join-Path $sdk 'platforms\android-33\android.jar'
$jdk  = 'E:\JDK17'
$b    = Join-Path $root 'build'

$aapt2    = Join-Path $bt 'aapt2.exe'
$zipalign = Join-Path $bt 'zipalign.exe'
$d8       = Join-Path $bt 'd8.bat'
$apksigner= Join-Path $bt 'apksigner.bat'
$javac    = Join-Path $jdk 'bin\javac.exe'
$jar      = Join-Path $jdk 'bin\jar.exe'
$keytool  = Join-Path $jdk 'bin\keytool.exe'

Remove-Item $b -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $b | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $b 'gen') | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $b 'classes') | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $b 'dex') | Out-Null

Write-Host '[1/7] 编译资源'
& $aapt2 compile --dir (Join-Path $root 'res') -o (Join-Path $b 'res.zip')
if ($LASTEXITCODE -ne 0) { throw 'aapt2 compile 失败' }

Write-Host '[2/7] 链接资源与清单'
& $aapt2 link -o (Join-Path $b 'base.apk') -I $plat `
    --manifest (Join-Path $root 'AndroidManifest.xml') `
    --java (Join-Path $b 'gen') `
    (Join-Path $b 'res.zip')
if ($LASTEXITCODE -ne 0) { throw 'aapt2 link 失败' }

Write-Host '[3/7] 编译 Java'
$src = @(Get-ChildItem -Recurse (Join-Path $root 'src') -Filter *.java | ForEach-Object { $_.FullName })
$gen = @(Get-ChildItem -Recurse (Join-Path $b 'gen') -Filter *.java | ForEach-Object { $_.FullName })
& $javac -source 1.8 -target 1.8 -encoding UTF-8 -classpath $plat -d (Join-Path $b 'classes') $src $gen
if ($LASTEXITCODE -ne 0) { throw 'javac 失败' }

Write-Host '[4/7] 转 dex'
& $jar cf (Join-Path $b 'classes.jar') -C (Join-Path $b 'classes') .
$env:JAVA_HOME = $jdk
$env:PATH = (Join-Path $jdk 'bin') + ';' + $env:PATH
& $d8 --release --lib $plat --output (Join-Path $b 'dex') (Join-Path $b 'classes.jar')
$d8exit = $LASTEXITCODE
if ($LASTEXITCODE -ne 0) { throw 'd8 失败' }
if (-not (Test-Path (Join-Path $b 'dex\classes.dex'))) { throw 'classes.dex 未生成' }

Write-Host '[5/7] 合并 dex'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::Open((Join-Path $b 'base.apk'), 'Update')
$dexPath = (Join-Path $b 'dex\classes.dex')
[System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
    $zip, $dexPath, 'classes.dex', [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
$zip.Dispose()

Write-Host '[6/7] 对齐'
& $zipalign -f -p 4 (Join-Path $b 'base.apk') (Join-Path $b 'aligned.apk')
if ($LASTEXITCODE -ne 0) { throw 'zipalign 失败' }

Write-Host '[7/7] 签名'
$ks = Join-Path $root 'wifiguard.keystore'
if (-not (Test-Path $ks)) {
    & $keytool -genkeypair -keystore $ks -alias wi -keyalg RSA -keysize 2048 `
        -validity 10000 -storepass wifiguard -keypass wifiguard `
        -dname 'CN=WiFiGuard,O=Local,C=CN'
}
& $apksigner sign --ks $ks --ks-pass pass:wifiguard --key-pass pass:wifiguard `
    --out (Join-Path $root 'WiFiGuard-Ctl.apk') (Join-Path $b 'aligned.apk')
if ($LASTEXITCODE -ne 0) { throw 'apksigner 失败' }

& $apksigner verify --print-certs (Join-Path $root 'WiFiGuard-Ctl.apk')
Write-Host ''
Write-Host ('构建完成：' + (Join-Path $root 'WiFiGuard-Ctl.apk') + '  ' + (Get-Item (Join-Path $root 'WiFiGuard-Ctl.apk')).Length + ' bytes')
