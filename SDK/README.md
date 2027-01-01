# SharedMic SDK 1.0.0

[Русская версия](README.ru.md) · [Wire format](PROTOCOL.md) · [Source and samples](https://github.com/CovERUshKA/VoxLane/tree/main/SDK)

Send audio from a Windows app to the same microphone that VoxLane and MixDeck use in games and voice chat. The hub combines up to 16 local sources and publishes one stream to the existing MixDeck microphone effect. Clients receive level meters and activity flags. Microphone samples stay on the capture side.

## First connection

1. On Windows, use an active capture device with the MixDeck v2 effect already configured. Keep audio effects enabled for this device. The SDK does not install an effect or change Windows settings.
2. Close older single-client versions of MixDeck. Open [MixDeck 1.3.0 or later](https://github.com/CovERUshKA/MixDeck/releases/latest) or [VoxLane.exe](https://github.com/CovERUshKA/VoxLane/releases) and enable its MixDeck microphone output. The host starts the shared hub when it opens this output. Keep that output open.
3. Run your app under the **same account, Windows session and elevation level** as the host. Normal user mode is recommended. Choose the capture device with the MixDeck effect in the game.

A standalone launcher can explicitly start `VoxLane.exe --mix-hub` or `MixDeck.exe --mix-hub`. Connect promptly from another process. The hub exits about four seconds after its last client leaves. The SDK only connects to an existing hub and never launches a process.

## C# integration

The library targets `net10.0-windows` and has no external package dependencies. Extract `SharedMic-SDK.zip` and install from the local folder, adjusting both paths to match your project.

```powershell
dotnet add .\YourApp.csproj package SharedMic --version 1.0.0 --source C:\SharedMic-SDK\dist
```

You can also reference `dist/SharedMic.dll` with its XML file alongside, or reference [the library project](src/SharedMic/SharedMic.csproj) directly.

```csharp
using SharedMic;

// Construct once on a worker thread. Keep this instance for the stream.
using var source = new MixClient { Role = MixRole.General };
source.SetLevels(toMic: 0.6f, dry: 1f);

// Each block contains 480 mono float samples from your own 48 kHz audio callback.
foreach (float[] block in GetRealtimeAudioBlocks())
{
    if (source.Error is string error) throw new IOException(error);
    source.Push(block);
}
```

`GetRealtimeAudioBlocks()` represents your audio source. See [the complete C# example](samples/Tone/Program.cs) for a runnable version. Feed audio at playback speed, typically 480 samples every 10 ms. The queue holds at most 200 ms and drops the oldest samples on overflow. A complete file pushed at once will be truncated.

| Call or property | Behavior |
|---|---|
| `new MixClient()` | Synchronous connection and first status, with a 2.2 s budget. Failure throws `InvalidOperationException`. |
| `Push(samples)` | Copies mono 48 kHz float32 samples. The sender clamps values to [−1, 1] and replaces non-finite values with zero. |
| `SetLevels(toMic, dry)` | Both gains default to 1. Leave `dry` at 1 to preserve existing microphone audio. |
| `SetDucking(true, 70, -36)` | Reduce a General or MixDeck source by 70% on speech above −36 dBFS. |
| `Flush()` | Clear this source and keep the pipe open. Other sources keep playing. |
| `Active`, `Mixing`, `Peak` | Capture effect activity, recent mixing and output level. An idle game may have its microphone closed. |
| `VoiceActive`, `VoicePeak`, `DuckGain` | Shared speech activity, pre-fader speech peak and remaining music gain. |
| `Error`, `Dispose()` | After connection loss, dispose and create a fresh client. Closing discards queued samples. |

Settings apply to subsequent packets. Allow the last block to drain before disposing if the entire ending should play.

### Choose a role

- **General** adds an independent sound source at its own level. Use it for most integrations. Call `SetDucking` to opt into speech-triggered attenuation.
- **Voice** sends processed speech to the shared voice bus. The hub measures speech after your gain and before MixDeck adjusts voice volume.
- **MixDeck** is for music or soundboards that also control voice volume. Its `dry` scales the voice bus.

With ducking enabled, processed speech above the threshold turns down the selected background sources. During silence the installed effect can resume ducking from the original microphone.

All active `dry` gains multiply together on the original microphone. Use a separate client for each independently controlled source.

## Python and working examples

The [Python client](samples/python/sharedmic.py) uses only the Windows Python standard library. Run it on a worker thread. Calls are synchronous. Each `push` accepts at most 4,800 samples and drains pending status records. Call `poll()` about every 100 ms while idle.

The following commands send a quiet, half-second test tone into the **live shared microphone**. Leave calls and game voice chat before testing. Run from the SDK directory.

```powershell
dotnet run --project samples/Tone -- --tone
python samples/python/tone.py --tone
```

## Test without a microphone

These tests use randomly named local pipes, an in-memory receiver and synthetic samples. No running host or installed effect is required. The first command checks the wire format, levels, meters and flush. The last two also exercise both examples.

```powershell
dotnet run --project tests/Smoke
dotnet build samples/Tone -c Release
dotnet run --project tests/Smoke -- samples/Tone/bin/Release/net10.0-windows/Tone.dll samples/python/tone.py
```

## Build and package

```powershell
dotnet pack src/SharedMic -c Release -o dist
```

This creates a local NuGet package. The DLL and XML documentation are also available under `src/SharedMic/bin/Release/net10.0-windows/`. The SDK is distributed under the [MIT license](LICENSE).
