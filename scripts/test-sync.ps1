param([switch]$WithAndroidTests,[string]$ServerExe = "$PSScriptRoot/../artifacts/android/server/FloatRead.Server.exe")
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot/.."
$base=Join-Path $PWD 'artifacts/android'
New-Item -ItemType Directory -Force -Path $base | Out-Null
& "$PSScriptRoot/get-jsoup.ps1" -Jar "$base/jsoup.jar"
$src='android/app/src/main/java/com/floatread/reader'
$test='tests/FloatRead.SyncSmoke'
$cp="$base/jsoup.jar;$base/json.jar;$base/tests"
if (!(Test-Path "$base/json.jar")) {
    Invoke-WebRequest https://repo.maven.apache.org/maven2/org/json/json/20250517/json-20250517.jar -OutFile "$base/json.jar"
}
if ((Get-FileHash "$base/json.jar").Hash -ne '3EA61B2A06E31EDF1C91134FE9106B0EBB16628BE169F3DB75BC7A2B06B45796') { throw 'Invalid org.json' }
& "$env:JAVA_HOME/bin/javac.exe" --release 8 -encoding UTF-8 -cp $cp -d "$base/tests" "$src/Document.java" "$src/Cloud.java" "$src/Entry.java" "$test/MobileSmoke.java"
if ($LASTEXITCODE) {throw 'Java compilation failed'}
dotnet build $test -c Release --nologo
if ($LASTEXITCODE) {throw 'C# compilation failed'}
$dir=[IO.Directory]::CreateTempSubdirectory('FloatRead-sync-').FullName
$exe=Join-Path $dir 'FloatRead.Server.exe'
$listener=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
$listener.Start()
$port=$listener.LocalEndpoint.Port
$listener.Stop()
$service=$null
try {
    Copy-Item -LiteralPath $ServerExe -Destination $exe
    & $exe init 127.0.0.1 $port
    if ($LASTEXITCODE) {throw 'Server initialization failed'}
    $service=Start-Process -FilePath $exe -ArgumentList 'serve' -WorkingDirectory $dir -WindowStyle Hidden -PassThru -RedirectStandardError "$dir/errors.log"
    for ($i=0; $i -lt 80; $i++) {
        if ($service.HasExited) { Get-Content "$dir/errors.log"; throw 'Startup failed' }
        $tcp=[Net.Sockets.TcpClient]::new()
        try { $tcp.Connect('127.0.0.1',$port); break } catch { Start-Sleep -Milliseconds 200 } finally { $tcp.Dispose() }
    }
    dotnet "$test/bin/Release/net10.0-windows/FloatRead.SyncSmoke.dll" send $dir
    if ($LASTEXITCODE) {throw 'Windows send failed'}
    & "$env:JAVA_HOME/bin/java.exe" -cp $cp com.floatread.reader.MobileSmoke $dir
    if ($LASTEXITCODE) {throw 'Android exchange failed'}
    dotnet "$test/bin/Release/net10.0-windows/FloatRead.SyncSmoke.dll" check $dir
    if ($LASTEXITCODE) {throw 'Windows check failed'}
    if ($WithAndroidTests) { & "$PSScriptRoot/test-android.ps1" -TestPair "$dir/PrivateData/pair.txt" }
    dotnet "$test/bin/Release/net10.0-windows/FloatRead.SyncSmoke.dll" auto $dir
    if ($LASTEXITCODE) {throw 'Windows check failed'}
} finally {
    if ($service -and !$service.HasExited) { Stop-Process -InputObject $service; $service.WaitForExit() }
    if ((Split-Path $dir -Parent) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and (Split-Path $dir -Leaf) -like 'FloatRead-sync-*') {
        Remove-Item -LiteralPath $dir -Recurse -Force
    }
}
