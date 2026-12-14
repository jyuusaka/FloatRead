$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/.."
$version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
if ($env:GITHUB_REF_TYPE -eq 'tag' -and $env:GITHUB_REF_NAME -ne "v$version") {
    throw "Tag must match v$version"
}
$out = Join-Path $PWD 'artifacts/release'
$stage = Join-Path $PWD 'artifacts/single'
New-Item -ItemType Directory -Path $out -Force | Out-Null
dotnet publish src/FloatRead.App/FloatRead.App.csproj -c Release -r win-x64 --self-contained true -o $stage --nologo `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }
$name = "FloatRead-$version-win-x64"
$exe = Join-Path $out "$name.exe"
$zip = Join-Path $out "$name-portable.zip"
Copy-Item -LiteralPath "$stage/FloatRead.exe" -Destination $exe -Force
if ((Get-Item $exe).VersionInfo.ProductVersion.Split('+')[0] -ne $version) { throw 'Product version mismatch' }
Set-Content -Path "$stage/portable.flag" -Value 'Store settings and history in ./Data' -Encoding utf8
Compress-Archive -LiteralPath "$stage/FloatRead.exe","$stage/portable.flag","LICENSE","README.md","docs" -DestinationPath $zip -Force
$hashes = Get-FileHash -Algorithm SHA256 -LiteralPath $exe,$zip
$hashes | ForEach-Object { "$($_.Hash)  $(Split-Path $_.Path -Leaf)" } | Set-Content "$out/SHA256SUMS.txt" -Encoding ascii
Get-ChildItem -Path $out | Select-Object Name,Length
