# PowerShell 7, JDK 17+ and Android SDK. Release key material stays outside git.
param(
    [string] $Sdk = $env:ANDROID_HOME,
    [string] $KeyFolder = "$PSScriptRoot/private",
    [string] $Platform = 'android-36',
    [string] $Tools = '36.0.0'
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
if (!$Sdk) { throw 'Set ANDROID_HOME or specify -Sdk.' }
$bin = Join-Path $Sdk "build-tools/$Tools"
$jar = Join-Path $Sdk "platforms/$Platform/android.jar"
$zxing = "$PSScriptRoot/deps/zxing.jar"
$src = "$PSScriptRoot/Android"
$tmp = "$PSScriptRoot/android-build/$([Guid]::NewGuid().ToString('N'))"
$out = "$PSScriptRoot/VoxLane.apk"
$ext = if ($IsWindows) { '.exe' } else { '' }
$sep = [IO.Path]::PathSeparator
if (!(Test-Path $jar) -and $Platform -eq 'android-36') { $jar = Join-Path $Sdk "platforms/android-36.1/android.jar" }
if (!(Test-Path $jar) -or !(Test-Path "$bin/aapt2$ext")) { throw 'Install Android platform 36 or 36.1 and build tools 36.0.0.' }
New-Item -ItemType Directory -Force $tmp,"$tmp/gen","$tmp/classes","$tmp/dex","$PSScriptRoot/deps",$KeyFolder | Out-Null
if (!(Test-Path $zxing)) {
    Invoke-WebRequest 'https://repo.maven.apache.org/maven2/com/google/zxing/core/3.5.3/core-3.5.3.jar' -OutFile $zxing
}
if ((Get-FileHash $zxing).Hash -ne '8D8064C1636FDAEF7189DD9055C7D59950A8940A12F2293956446EC3C109FD82') { throw 'Unexpected ZXing checksum' }
& "$bin/aapt2$ext" compile --dir "$src/res" -o "$tmp/resources.zip"
& "$bin/aapt2$ext" link -I $jar --manifest "$src/AndroidManifest.xml" --java "$tmp/gen" -o "$tmp/unsigned.apk" "$tmp/resources.zip"
$sources = @(Get-ChildItem "$src/src","$tmp/gen" -Filter '*.java' -Recurse -File | Select-Object -ExpandProperty FullName)
& javac -encoding UTF-8 -source 8 -target 8 -bootclasspath "$bin/core-lambda-stubs.jar$sep$jar" -classpath $zxing -d "$tmp/classes" @sources
& jar cf "$tmp/app.jar" -C "$tmp/classes" .
& java -cp "$bin/lib/d8.jar" com.android.tools.r8.D8 --release --min-api 26 --lib $jar --output "$tmp/dex" "$tmp/app.jar" $zxing
& jar uf "$tmp/unsigned.apk" -C "$tmp/dex" classes.dex -C "$PSScriptRoot/licenses" ZXing.txt
& "$bin/zipalign$ext" -f -p 4 "$tmp/unsigned.apk" "$tmp/aligned.apk"
$keystore = Join-Path $KeyFolder 'voxlane.p12'
$password = Join-Path $KeyFolder 'key.pass'
if (!(Test-Path -LiteralPath $keystore)) {
    if (Test-Path $password) { throw 'Keystore missing. Refusing to overwrite an existing password.' }
    $pw = [Security.Cryptography.RandomNumberGenerator]::GetBytes(32)
    [IO.File]::WriteAllText($password, [Convert]::ToBase64String($pw))
    & keytool -genkeypair -keystore $keystore -storetype PKCS12 -storepass:file $password -alias voxlane -keyalg RSA -keysize 3072 -validity 10000 -dname "CN=VoxLane Local Build" -noprompt
}
& java -jar "$bin/lib/apksigner.jar" sign --ks $keystore --ks-key-alias voxlane --ks-pass "file:$password" --v4-signing-enabled false --out $out "$tmp/aligned.apk"
& java -jar "$bin/lib/apksigner.jar" verify --verbose --print-certs $out
