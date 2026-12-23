param([string]$TestPair)
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot/.."
$base=Join-Path $PWD 'artifacts/android'
$cp="$base/robo/*;$base/jsoup.jar;$base/ui-test"
$files=(Get-ChildItem android/app/src -Recurse -Filter '*.java').FullName
& "$env:JAVA_HOME/bin/javac.exe" -encoding UTF-8 -cp "$env:ANDROID_HOME/platforms/android-35/android.jar;$cp" -d "$base/ui-test" $files
if ($LASTEXITCODE){throw 'Android test compilation failed'}
$options=@('-Djava.awt.headless=true','-Drobolectric.offline=true',"-Drobolectric.dependency.dir=$base/robo")
if ($TestPair) { $options+="-Dfloatread.testPair=$TestPair" }
& "$env:JAVA_HOME/bin/java.exe" @options -cp $cp org.junit.runner.JUnitCore com.floatread.reader.ReaderActivityTest
if ($LASTEXITCODE){throw 'Android tests failed'}
