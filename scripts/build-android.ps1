param([string]$BuildToolsVersion = '35.0.0')
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot/.."
$base=Join-Path $PWD 'artifacts/android'
$source=Join-Path $PWD 'android/app/src/main'
$bt=Join-Path $env:ANDROID_HOME "build-tools/$BuildToolsVersion"
$api=Join-Path $env:ANDROID_HOME 'platforms/android-35/android.jar'
$jdk=Join-Path $env:JAVA_HOME 'bin'
$jar=Join-Path $base 'jsoup.jar'
$build=Join-Path $base ([guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path "$build/classes","$build/dex" -Force | Out-Null

function Invoke-AndroidTool {
    param([string]$Tool,[string[]]$Arguments)
    & $Tool @Arguments
    if ($LASTEXITCODE) {throw "$Tool failed ($LASTEXITCODE)"}
}

& "$PSScriptRoot/get-jsoup.ps1" -Jar $jar
$files=(Get-ChildItem "$source/java" -Recurse -Filter '*.java').FullName
Invoke-AndroidTool "$jdk/javac.exe" (@('-encoding','UTF-8','-source','8','-target','8','-bootclasspath',$api,'-classpath',"$jar;$bt/core-lambda-stubs.jar",'-d',"$build/classes") + $files)
Invoke-AndroidTool "$jdk/jar.exe" @('cf',"$build/app.jar",'-C',"$build/classes",'.')
Invoke-AndroidTool "$jdk/java.exe" @('-cp',"$bt/lib/d8.jar",'com.android.tools.r8.D8','--release','--min-api','28','--lib',$api,'--output',"$build/dex","$build/app.jar",$jar)
Invoke-AndroidTool "$bt/aapt2.exe" @('compile','--dir',"$source/res",'-o',"$build/res.zip")
Invoke-AndroidTool "$bt/aapt2.exe" @('link','-I',$api,'--manifest',"$source/AndroidManifest.xml",'-o',"$build/base.apk","$build/res.zip")
$zip=[IO.Compression.ZipFile]::Open("$build/base.apk",'Update')
try {
    [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,"$build/dex/classes.dex",'classes.dex') | Out-Null
    [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,"$PWD/android/NOTICE.txt",'assets/NOTICE.txt') | Out-Null
} finally { $zip.Dispose() }
Invoke-AndroidTool "$bt/zipalign.exe" @('-f','4',"$build/base.apk","$build/aligned.apk")

# A local test key outside the project keeps updates installable without packaging credentials.
$keys=Join-Path $env:LOCALAPPDATA 'FloatRead/AndroidSigning'
New-Item -ItemType Directory -Path $keys -Force | Out-Null
$key=Join-Path $keys 'preview.p12'
$pass=Join-Path $keys 'preview.pass'
if (!(Test-Path $key)) {
    if (!(Test-Path $pass)) {
        [IO.File]::WriteAllText($pass,[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)))
    }
    Invoke-AndroidTool "$jdk/keytool.exe" @('-genkeypair','-alias','floatread','-keyalg','RSA','-keysize','3072','-validity','10000','-storetype','PKCS12','-keystore',$key,'-storepass:file',$pass,'-dname','CN=FloatRead Preview')
}
$apk=Join-Path $base 'FloatRead-android.apk'
Invoke-AndroidTool "$jdk/java.exe" @('-jar',"$bt/lib/apksigner.jar",'sign','--ks',$key,'--ks-pass',"file:$pass",'--out',$apk,"$build/aligned.apk")
Invoke-AndroidTool "$jdk/java.exe" @('-jar',"$bt/lib/apksigner.jar",'verify','--verbose',$apk)
Invoke-AndroidTool "$bt/zipalign.exe" @('-c','4',$apk)
Get-Item $apk | Select-Object FullName,Length
