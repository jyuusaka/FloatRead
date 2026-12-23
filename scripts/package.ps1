param([switch]$IncludeAndroid, [string]$BuildToolsVersion = '35.0.0')
$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/.."
$version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
if ($env:GITHUB_REF_TYPE -eq 'tag' -and $env:GITHUB_REF_NAME -ne "v$version") {
    throw "Tag must match v$version"
}
$out = Join-Path $PWD "artifacts/release/$version"
$stage = Join-Path $PWD "artifacts/publish/$version"
New-Item -ItemType Directory -Path $out -Force | Out-Null

function Publish-FloatRead {
    param([string]$Edition, [bool]$SelfContained, [long]$MaxBytes, [string]$Destination)
    $directory = Join-Path $stage $Edition
    $options = @('-p:PublishSingleFile=true', '-p:DebugType=None', '-p:DebugSymbols=false')
    if ($SelfContained) {
        $options += @('-p:IncludeNativeLibrariesForSelfExtract=true',
                      '-p:EnableCompressionInSingleFile=true', '-p:SatelliteResourceLanguages=zh-Hans')
    }
    dotnet publish src/FloatRead.App/FloatRead.App.csproj -c Release -r win-x64 --nologo `
        "-p:SelfContained=$SelfContained" -o $directory @options
    if ($LASTEXITCODE -ne 0) { throw "$Edition publish failed" }

    $binary = Get-Item "$directory/FloatRead.exe"
    if ($binary.VersionInfo.ProductVersion.Split('+')[0] -ne $version) { throw "$Edition version mismatch" }
    if ($binary.Length -gt $MaxBytes) { throw "$Edition exceeded its size budget of $MaxBytes bytes" }
    Copy-Item -LiteralPath $binary.FullName -Destination $Destination -Force
}

$name = "FloatRead-$version-win-x64"
$lite = Join-Path $out "$name-lite.exe"
$standalone = Join-Path $out "$name-standalone.exe"
$zip = Join-Path $out "$name-portable.zip"
Publish-FloatRead -Edition lite -SelfContained $false -MaxBytes 2MB -Destination $lite
Publish-FloatRead -Edition standalone -SelfContained $true -MaxBytes 85MB -Destination $standalone

# Keep the portable package self-contained. Only include docs linked from the reader's guide.
$portable = Join-Path $stage 'portable'
New-Item -ItemType Directory -Path "$portable/docs/releases" -Force | Out-Null
Copy-Item -LiteralPath $standalone -Destination "$portable/FloatRead.exe" -Force
Set-Content -Path "$portable/portable.flag" -Value 'Store settings and history in ./Data' -Encoding utf8
Copy-Item -LiteralPath 'docs/cloud.md' -Destination "$portable/docs" -Force
Copy-Item -LiteralPath "docs/releases/v$version.md" -Destination "$portable/docs/releases" -Force
Copy-Item -LiteralPath 'docs/images' -Destination "$portable/docs" -Recurse -Force
Compress-Archive -LiteralPath "$portable/FloatRead.exe","$portable/portable.flag","LICENSE","README.md","$portable/docs" -DestinationPath $zip -Force

# The cloud server runs independently of the reader. Never package its working directory.
$server = Join-Path $stage 'server'
$serverZip = Join-Path $out 'FloatRead-ECS-win-x64.zip'
dotnet publish src/FloatRead.Server -c Release -r win-x64 --self-contained true -o $server `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=None
if ($LASTEXITCODE) { throw 'Server publish failed' }
Compress-Archive -LiteralPath "$server/FloatRead.Server.exe",'scripts/Start-FloatReadServer.cmd','docs/cloud.md','LICENSE' `
    -DestinationPath $serverZip -CompressionLevel NoCompression -Force
$assets = @($lite,$standalone,$zip,$serverZip)
if ($IncludeAndroid) {
    $manifest = [xml](Get-Content android/app/src/main/AndroidManifest.xml -Raw)
    if ($manifest.manifest.versionName -ne $version) { throw 'Android version mismatch' }
    & "$PSScriptRoot/build-android.ps1" -BuildToolsVersion $BuildToolsVersion
    $apk = Join-Path $out 'FloatRead-android.apk'
    Copy-Item -LiteralPath 'artifacts/android/FloatRead-android.apk' -Destination $apk -Force
    $assets += $apk
}
$hashes = Get-FileHash -Algorithm SHA256 -LiteralPath $assets
$hashes | ForEach-Object { "$($_.Hash)  $(Split-Path $_.Path -Leaf)" } | Set-Content "$out/SHA256SUMS.txt" -Encoding ascii
if ($env:GITHUB_OUTPUT) { "directory=artifacts/release/$version" >> $env:GITHUB_OUTPUT }
Get-ChildItem -Path $out | Select-Object Name,Length
