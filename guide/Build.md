# Build VoxLane from source

Build the Android APK first. The Windows application embeds that exact APK and the native MixDeck microphone effect. Build the Windows executable next, then package the standalone executable with Inno Setup. The [SharedMic SDK](../SDK/README.md) can be built independently.

Use a clean checkout. Run commands from the repository root in PowerShell 7.4 or newer unless the block names a different shell. A first build needs access to Android SDK packages, Maven Central and NuGet.

## Tools

| Component | Required tools |
|---|---|
| Android | JDK 17, Android SDK command-line tools, platform 36 or 36.1, Build Tools 36.0.0 |
| Native audio | Windows x64, Visual Studio 2022 Desktop development with C++, MSVC x64 and Windows SDK 10.0.26100.0 |
| Windows app and SDK | Windows x64 and .NET 10 SDK with Windows desktop support |
| Installer | [Inno Setup 6.7.4](https://jrsoftware.org/inno-setup/downloads) for the wizard, Windows Installer COM, `makecab.exe` and `expand.exe` for legacy MSI updates |
| Integration tests | JDK 17 and Windows Python 3.10+ on `PATH` |

Check `dotnet --version`, `java -version`, `javac -version` and `python --version`. The [CI workflow](../.github/workflows/build.yml) uses Ubuntu for Android and Windows Server 2025 for the remaining jobs.

## 1. Android

Set `ANDROID_HOME` to your SDK directory and add its `cmdline-tools/latest/bin` directory to `PATH`. Install the two packages with [sdkmanager](https://developer.android.com/tools/sdkmanager), or use Android Studio's SDK Manager.

```powershell
sdkmanager "platforms;android-36" "build-tools;36.0.0"
./Build-Android.ps1
```

If platform 36.1 is installed, you can select it explicitly with `-Platform android-36.1`. The script downloads the ZXing Core version from [Android/pom.xml](../Android/pom.xml) into `deps`, verifies its SHA-256, compiles Java and Android resources, aligns the APK, signs it and verifies its signature. The output is `VoxLane.apk` at the repository root. The minimum Android API level is 26.

**Protect your signing files.** The first build generates `voxlane.p12` and `key.pass` in the ignored `private` directory. To use a persistent directory outside the checkout, pass `-KeyFolder`. Retain the matching pair for updates to your own builds. Keep both out of version control and build artifacts. A build signed with a different key cannot update the existing installation in place. See [Android app signing](https://developer.android.com/studio/publish/app-signing).

For a split build, copy only the verified `VoxLane.apk` into the root of the Windows checkout at the same revision. Compare `Get-FileHash ./VoxLane.apk -Algorithm SHA256` on both machines.

## 2. Windows x64

The native build requires the Windows SDK headers `BaseAudioProcessingObject.h` and `audioengineextensionapo.h`. In a normal PowerShell session, the native build script discovers Visual Studio using `vswhere.exe`. With the required SDK already selected, run the full build in one command.

```powershell
./Build-Windows.ps1
```

To select the same Windows SDK as CI, use an **x64 Native Tools Command Prompt for VS 2022** instead. Run this block in `cmd.exe`.

```bat
call "%VSINSTALLDIR%Common7\Tools\VsDevCmd.bat" -no_logo -arch=x64 -host_arch=x64 -winsdk=10.0.26100.0
call native\build.cmd
```

Once the native build and its smoke test succeed, return to PowerShell. These commands reuse `native/MixDeckMic.dll`.

```powershell
./Build-Windows.ps1 -SkipNative
./Build-Windows.ps1 -SkipNative -FrameworkDependent
```

| Output | Use |
|---|---|
| `artifacts/standalone/VoxLane.exe` | Self-contained application with the .NET runtime. Use this file for the installer. |
| `artifacts/framework/VoxLane.exe` | Optional smaller build requiring the x64 .NET 10 Desktop Runtime. |

The native smoke test runs against synthetic audio. Building and testing does not register the effect, select a microphone or modify Windows audio settings. Rebuild the native DLL after changing `native/` sources. Rebuild both Windows variants after changing the APK.

## 3. Optional per-user installer

Run `./Build-Setup.ps1` to create `artifacts/VoxLane-Setup.exe`. Pass `-Compiler` with the full path to `ISCC.exe` if installed elsewhere. The script reads the version from the standalone application. The standard Inno Setup wizard lets each user select a local folder and optionally create a desktop shortcut. It adds a Start menu shortcut and a Windows uninstall entry. In-app updates replace the executable in place. The wizard uses the bundled translations and [Zhenghan Yang’s Simplified Chinese translation](https://github.com/jrsoftware/issrc/blob/09c2c0484f1622b2065786fcab5d7f167dc7c86a/Files/Languages/ChineseSimplified.isl) under the [Inno Setup license](../installer/Inno-LICENSE.txt).

Build the legacy MSI for in-app updates of existing MSI installations only. Keep the product version aligned with `VoxLane/VoxLane.csproj`.

```powershell
$project = [xml](Get-Content -LiteralPath VoxLane/VoxLane.csproj -Raw)
$version = $project.SelectSingleNode('/Project/PropertyGroup/Version').InnerText
./Build-Installer.ps1 -App VoxLane -Version $version `
    -Exe "$PWD/artifacts/standalone/VoxLane.exe" `
    -OutFile "$PWD/artifacts/VoxLane-Setup.msi"
```

The script reads back the generated MSI tables, extracts the embedded cabinet and compares the executable's SHA-256 with the input. It never runs the installer. Installing the package places VoxLane in `%LOCALAPPDATA%\Programs\VoxLane` and adds a Start menu shortcut and a Windows uninstall entry. Microphone effect setup remains a separate choice in the application.

## 4. Verification

To test Android startup, boot and unlock a disposable Android 16 (API 36) emulator. Put `adb` on your path and substitute the serial shown by `adb devices`. This installs the APK, forces a cold start and checks that the same process still shows the main screen. Repeat with the next APK signed by the same key to test an in-place update.

```powershell
./tests/Android-Startup.ps1 -Serial emulator-5554 -Apk ./VoxLane.apk
```

The following tests use temporary buffers, local named pipes and loopback TLS. They require no phone, physical audio input or installed effect. Run the tests under a regular Windows account with access to same-user named pipes. The transport test uses loopback address `127.0.0.23` on TCP port `46781`.

```powershell
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
./tests/Languages.ps1
dotnet run --project tests/hubchecks -c Release
dotnet run --project tests/chaincheck -c Release

Push-Location tests/service-test
try {
    New-Item -ItemType Directory -Force classes | Out-Null
    javac -encoding UTF-8 -d classes ../../Android/src/io/voxlane/mic/VoxTransport.java InteropClient.java
    dotnet run -c Release
} finally {
    Pop-Location
}

dotnet build SDK/samples/Tone -c Release
dotnet run --project SDK/tests/Smoke -c Release -- `
    SDK/samples/Tone/bin/Release/net10.0-windows/Tone.dll SDK/samples/python/tone.py
```

- **Hub** verifies simultaneous clients, level controls, disconnect behavior and clearing the ring.
- **Voice chain** checks processing order, gain, music attenuation, mute and restoration of native microphone ducking.
- **Transport** connects the Android Java networking implementation to the Windows receiver. It checks QR and PIN sessions, mono microphone packets and stereo playback while muted.
- **SDK** checks the packet layout and both example clients against a temporary receiver. Running the examples separately with `--tone` would send sound to a live hub.

A physical device test is still needed for a particular headset, game, Windows capture device or Android vendor's background power management.

## 5. SDK and checksums

```powershell
dotnet pack SDK/src/SharedMic -c Release -o artifacts/sdk/dist
$lib = 'SDK/src/SharedMic/bin/Release/net10.0-windows'
Copy-Item -LiteralPath "$lib/SharedMic.dll","$lib/SharedMic.xml" -Destination artifacts/sdk/dist
```

This creates a local NuGet package, a standalone library and XML documentation. The [SDK guide](../SDK/README.md) covers installation and the [protocol reference](../SDK/PROTOCOL.md) describes the named pipe. To include source and samples from the checked-out commit, use a fresh staging directory.

```powershell
git archive --format=zip --output=artifacts/sdk-source.zip HEAD:SDK
Expand-Archive -LiteralPath artifacts/sdk-source.zip -DestinationPath artifacts/sdk-source
Copy-Item -LiteralPath artifacts/sdk/dist -Destination artifacts/sdk-source/dist -Recurse
[IO.Compression.ZipFile]::CreateFromDirectory("$PWD/artifacts/sdk-source","$PWD/artifacts/SharedMic-SDK.zip")
```

## CI artifacts

The workflow checks the APK digest before embedding it. It runs the native and managed tests, publishes both Windows variants, checks installation and removal in a temporary directory on a disposable runner and packages the SDK. The download contains the standalone `VoxLane.exe`, `VoxLane-Setup.exe`, `VoxLane-Setup.msi`, `VoxLane.apk`, `SharedMic-SDK.zip`, the versioned NuGet package, third-party notices and `SHA256SUMS.txt`.

**CI uses a fresh, disposable Android signing key on every run.** Both the downloaded APK and the APK inside the Windows application are test builds. The workflow does not publish a release or upload signing credentials. For an update, rebuild with the maintained signing key and regenerate the Windows packages and checksums from that APK.

Check a downloaded file with `Get-FileHash ./VoxLane.exe -Algorithm SHA256` and compare the result with its exact filename in `SHA256SUMS.txt`.
