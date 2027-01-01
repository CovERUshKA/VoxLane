// Offline plug-in host. No Windows capture or playback endpoints are used.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <memory>
#include <bit>
#include "Bridge.h"
using namespace mixdeck;

#define CHECK(expr) do { if (!(expr)) { std::fprintf(stderr, "line %d: %s\n",__LINE__,#expr); std::exit(1); } } while (0)
constexpr int block = 480;
#define SUCCEEDS(expr) do { HRESULT _hr = (expr); if (FAILED(_hr)) { std::fprintf(stderr, "line %d: %s = 0x%08lx\n",__LINE__,#expr,_hr); std::exit(1); } } while (0)
using Entry = HRESULT (WINAPI*)(REFCLSID, REFIID, void**);
using Probe = HRESULT (WINAPI*)();
#pragma warning(disable:4324) // Aligned audio buffers
struct Host {
    IAudioProcessingObject* effect = nullptr;
    IAudioProcessingObjectRT* rt = nullptr;
    IAudioProcessingObjectConfiguration* conf = nullptr;
    IAudioMediaType* type = nullptr;
    UINT32 channels;
    alignas(16) float in[2*block]{}, out[2*block]{};
    Host(Entry entry, int rate=48000, UINT32 count=1) : channels(count) {
        IClassFactory* factory = nullptr;
        SUCCEEDS(entry(__uuidof(MixDeckMic), IID_PPV_ARGS(&factory)));
        SUCCEEDS(factory->CreateInstance(nullptr, IID_PPV_ARGS(&effect)));
        factory->Release();
        SUCCEEDS(effect->QueryInterface(IID_PPV_ARGS(&conf)));
        SUCCEEDS(effect->QueryInterface(IID_PPV_ARGS(&rt)));
        IAudioSystemEffects* fx1 = nullptr;
        IAudioSystemEffects2* fx2 = nullptr;
        SUCCEEDS(effect->QueryInterface(IID_PPV_ARGS(&fx1)));
        SUCCEEDS(effect->QueryInterface(IID_PPV_ARGS(&fx2)));
        if (count == 1) {
            APOInitSystemEffects2 init{};
            init.APOInit = { sizeof(init), __uuidof(MixDeckMic) };
            SUCCEEDS(effect->Initialize(sizeof(init), reinterpret_cast<BYTE*>(&init)));
        } else {
            APOInitSystemEffects init{};
            init.APOInit = { sizeof(init), __uuidof(MixDeckMic) };
            SUCCEEDS(effect->Initialize(sizeof(init), reinterpret_cast<BYTE*>(&init)));
        }
        GUID* list = nullptr;
        UINT num = 0;
        SUCCEEDS(fx2->GetEffectsList(&list, &num, nullptr));
        CHECK(num == 1 && list && *list == __uuidof(MixDeckMic));
        CoTaskMemFree(list);
        fx2->Release();
        fx1->Release();
        APO_REG_PROPERTIES* props = nullptr;
        SUCCEEDS(effect->GetRegistrationProperties(&props));
        CHECK(props && props->clsid == __uuidof(MixDeckMic));
        CoTaskMemFree(props);
        UNCOMPRESSEDAUDIOFORMAT fmt{KSDATAFORMAT_SUBTYPE_IEEE_FLOAT, count, 4, 32, static_cast<float>(rate),
            count == 1 ? static_cast<DWORD>(KSAUDIO_SPEAKER_MONO) : static_cast<DWORD>(KSAUDIO_SPEAKER_STEREO)};
        SUCCEEDS(CreateAudioMediaTypeFromUncompressedAudioFormat(&fmt, &type));
        APO_CONNECTION_DESCRIPTOR a{APO_CONNECTION_BUFFER_TYPE_EXTERNAL,
            reinterpret_cast<UINT_PTR>(in), block, type, APO_CONNECTION_DESCRIPTOR_SIGNATURE};
        APO_CONNECTION_DESCRIPTOR b{APO_CONNECTION_BUFFER_TYPE_EXTERNAL,
            reinterpret_cast<UINT_PTR>(out), block, type, APO_CONNECTION_DESCRIPTOR_SIGNATURE};
        auto* pa=&a; auto* pb=&b;
        SUCCEEDS(conf->LockForProcess(1, &pa, 1, &pb));
        HNSTIME latency = 1;
        SUCCEEDS(effect->GetLatency(&latency));
        CHECK(latency == 0);
        for (int j=0; j<block; ++j) in[j*count] = .125f;
    }
    ~Host() {
        SUCCEEDS(conf->UnlockForProcess());
        type->Release();
        rt->Release();
        conf->Release();
        effect->Release();
    }
    APO_BUFFER_FLAGS render(UINT32 frames = block, APO_BUFFER_FLAGS flag = BUFFER_VALID, bool alias = false) {
        APO_CONNECTION_PROPERTY a{reinterpret_cast<UINT_PTR>(in), frames, flag, APO_CONNECTION_PROPERTY_SIGNATURE};
        APO_CONNECTION_PROPERTY b{reinterpret_cast<UINT_PTR>(alias ? in : out), 0, BUFFER_INVALID, APO_CONNECTION_PROPERTY_SIGNATURE};
        auto* pa = &a; auto* pb = &b;
        rt->APOProcess(1, &pa, 1, &pb);
        CHECK(b.u32ValidFrameCount == (flag == BUFFER_INVALID ? 0u : frames));
        return b.u32BufferFlags;
    }
    void checkDry() {
        CHECK(render() == BUFFER_VALID);
        CHECK(!std::memcmp(in, out, block * channels * sizeof(float)));
    }
};

int main() {
    SUCCEEDS(CoInitializeEx(nullptr,COINIT_MULTITHREADED));
    wchar_t file[MAX_PATH]{};
    const auto len = GetModuleFileNameW(nullptr, file, MAX_PATH);
    CHECK(len > 0 && len + 30 < MAX_PATH);
    auto base = wcsrchr(file, L'\\');
    CHECK(base);
    wcscpy_s(base + 1, MAX_PATH - (base + 1 - file), L"MixDeckMic.dll");
    auto dll = LoadLibraryW(file);
    CHECK(dll);
    auto entry = std::bit_cast<Entry>(GetProcAddress(dll, "DllGetClassObject"));
    auto canUnload = std::bit_cast<Probe>(GetProcAddress(dll, "DllCanUnloadNow"));
    CHECK(entry && canUnload && canUnload() == S_OK);
    CHECK(GetProcAddress(dll, "DllRegisterServer") && GetProcAddress(dll, "DllUnregisterServer"));
    wcscpy_s(base + 1, MAX_PATH - (base + 1 - file), L"MixDeckMic.dat");
    CHECK(GetFileAttributesW(file) == INVALID_FILE_ATTRIBUTES);
    { Host noFile(entry); noFile.checkDry(); }
    // Test only in a clean build folder. Never open an existing data file.
    HANDLE f = CreateFileW(file, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ |
        FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, CREATE_NEW,
        FILE_ATTRIBUTE_TEMPORARY | FILE_FLAG_DELETE_ON_CLOSE, nullptr);
    CHECK(f != INVALID_HANDLE_VALUE);
    HANDLE map = CreateFileMappingW(f, nullptr, PAGE_READWRITE, 0, sizeof(Shared), nullptr);
    CHECK(map);
    auto* p = static_cast<Shared*>(MapViewOfFile(map, FILE_MAP_WRITE, 0, 0, sizeof(Shared)));
    CHECK(p);
    auto reset = [&] {
        p->magic = versionTag;
        p->generation++;
        p->written = 0;
        p->music = p->voice = 1.f;
        p->producerTick = p->startTick = GetTickCount64();
        p->mixedTick = 0;
        p->duckSettings = 0;
    };
    auto append = [&](int count, float sample) {
        for (int i=0; i<count; ++i) p->mono[p->written++ & (ringSize-1)] = sample;
        p->producerTick = GetTickCount64();
    };
    {
        Host h(entry);
        h.checkDry();
        CHECK(p->consumerTick && p->rate == 48000 && p->peak == .125f);
        reset();
        append(4*block,.5f);
        p->music = .5f;
        for (int k=0;k<4;++k) {
            h.render();
            for (int j=0;j<block;++j) {
                CHECK(h.out[j] == .375f);

            }
        }
        CHECK(p->mixedTick && p->peak == .375f);
        h.checkDry(); // must not replay old data
        reset();
        append(8,.125f);
        p->producerTick -= 48;
        p->startTick = p->producerTick;
        h.render();
        CHECK(h.out[0] == .25f && h.out[7] == .25f && h.out[8] == .125f);
        h.checkDry();
        reset();
        append(4*block,1.f);
        h.render();
        CHECK(p->peak <= 1.f && p->peak > .9f);
        p->magic = 0;
        h.checkDry();
        reset();
        append(4*block,.25f);
        p->producerTick -= 501;
        p->startTick = p->producerTick;
        h.checkDry();
        reset();
        append(4*block,.25f);
        p->voice = 0.f;
        h.render();
        CHECK(h.out[479] == .25f);
        p->voice = NAN;
        h.checkDry();
        reset();
        append(4*block,.25f);
        CHECK(canUnload() == S_FALSE);
        CHECK(h.render(block, BUFFER_SILENT) == BUFFER_VALID);
        CHECK(h.out[0] == .25f);
        CHECK(h.render(block, BUFFER_VALID, true) == BUFFER_VALID);
        CHECK(h.in[0] == .375f);
        p->magic = 0;
        CHECK(h.render(block, BUFFER_SILENT) == BUFFER_SILENT && h.out[0] == 0.f);
        CHECK(h.render(block, BUFFER_INVALID) == BUFFER_INVALID);
        std::puts("OK: COM, SFX, mono, heartbeat, mix, gain, limiter, short tail, invalid/stale, silent, in-place");
    }
    {
        Host h(entry,48000,2);
        reset();
        append(4*block,.25f);
        CHECK(h.render() == BUFFER_VALID);
        for (int j=0; j<block; ++j) {
            CHECK(h.out[2*j] == .375f && h.out[2*j+1] == .25f);
        }
        std::puts("OK: LFX, stereo interleaved");
    }
    for (int rate : {8000,16000,32000,44100,48000,96000}) {
        Host h(entry, rate);
        reset();
        const int frames = rate / 200;
        const uint32_t settings = 75u | (38u << 8);
        p->duckSettings = settings;
        append(1680, .25f);
        int cursor = 0;
        auto render = [&](float amplitude, bool silent = false) {
            for (int j = 0; j < frames; ++j) {
                const double t = (cursor++) * 6.283185307179586 / rate;
                h.in[j] = amplitude * static_cast<float>(std::sin(190*t) + .36*std::sin(570*t));
            }
            append(240, .25f);
            CHECK(h.render(frames, silent ? BUFFER_SILENT : BUFFER_VALID) == BUFFER_VALID);
            CHECK(p->duckGain >= 0.f && p->duckGain <= 1.f);
            // The mic itself must not be reduced. Subtract it to recover the music gain.
            const float mic = silent ? 0.f : h.in[frames-1];
            CHECK(std::abs(h.out[frames-1] - mic - .25f * p->duckGain) < .0001f);
        };
        for (int k = 0; k < 30; ++k) render(.1f, true);
        CHECK(p->duckGain == 1.f); // music alone must not trigger the detector
        for (int k = 0; k < 20; ++k) render(.003f);
        CHECK(p->duckGain == 1.f);
        p->duckSettings = 75u | (20u << 8);
        for (int k = 0; k < 12; ++k) render(.06f);
        CHECK(p->duckGain == 1.f); // same voice, threshold too high
        p->duckSettings = settings;
        for (int k = 0; k < 4; ++k) render(.06f);
        CHECK(p->duckGain < 1.f && p->duckGain > .25f);
        for (int k = 0; k < 8; ++k) render(.06f);
        CHECK(p->duckGain == .25f);
        for (int k = 0; k < 32; ++k) render(0.f);
        CHECK(p->duckGain == .25f); // short pauses between words
        for (int k = 0; k < 48; ++k) render(0.f);
        CHECK(p->duckGain > .56f && p->duckGain < .68f);
        for (int k = 0; k < 45; ++k) render(0.f);
        CHECK(p->duckGain == 1.f);
        std::printf("OK: ducking threshold, attack, hold, release, dry mic at %d Hz\n",rate);
    }
    {
        Host h(entry,48000,2);
        reset();
        const uint32_t settings = 80u | (38u << 8);
        p->duckSettings = settings;
        append(3*block, .25f);
        auto stereo = [&](float right) {
            for (int j = 0; j < block; ++j) {
                h.in[2*j] = 0.f;
                h.in[2*j+1] = right;
            }
            append(block, .25f);
            CHECK(h.render(block, BUFFER_VALID, true) == BUFFER_VALID);
            CHECK(std::abs(h.in[2*block-2] - .25f * p->duckGain) < .0001f);
        };
        for (int k = 0; k < 6; ++k) stereo(.08f);
        CHECK(p->duckGain == .2f && std::abs(h.in[2*block-1] - .13f) < .0001f);
        p->duckSettings = 0;
        stereo(.08f);
        CHECK(p->duckGain == 1.f);
        for (uint32_t invalid : {101u | (38u<<8), 80u | (61u<<8), 0xffff1234u}) {
            p->duckSettings = invalid;
            for (int k = 0; k < 5; ++k) stereo(.08f);
            CHECK(p->duckGain == 1.f);
        }
        p->duckSettings = settings;
        p->voice = 0.f;
        for (int k = 0; k < 8; ++k) stereo(.08f);
        CHECK(p->duckGain == 1.f && h.in[2*block-1] == .25f);
        p->voice = 1.f;
        for (int k = 0; k < 5; ++k) stereo(.08f);
        CHECK(p->duckGain == .2f);
        reset();
        p->duckSettings = settings;
        append(3*block, .25f);
        stereo(0.f);
        CHECK(p->duckGain == 1.f); // a new stream must not inherit the previous hold
        for (int k = 0; k < 5; ++k) stereo(.08f);
        CHECK(p->duckGain == .2f);
        p->magic = 0;
        h.checkDry();
        CHECK(p->duckGain == 1.f);
        std::puts("OK: ducking stereo in-place, bypass, mute, invalid settings, generation and stop");
    }
    {
        Host h(entry);
        reset();
        for (int k=0; k<10003; ++k) {
            append(block, .0001f * (k % 4000));
            if (k < 3) continue;
            h.render();
            const float ref = .125f + .0001f * ((k - 3) % 4000);
            for (int j=0; j<block; ++j) CHECK(h.out[j] == ref);
        }
        std::puts("OK: 10000 blocks, 4.8 million ordered frames, repeated ring wrap");
    }
    for (int rate : {8000,16000,32000,44100,48000,96000}) {
        Host h(entry, rate);
        reset();
        const int frames = rate / 200;
        append(1680, .25f);
        for (int k=0; k<900; ++k) {
            append(240, .25f);
            h.render(frames);
            CHECK(p->rate == static_cast<unsigned>(rate));
            for (int j=k==0?32:0; j<frames; ++j)
                CHECK(std::abs(h.out[j]-.375f) < .0001f);
        }
        std::printf("OK: %d Hz conversion\n",rate);
    }
    {
        Host h(entry);
        reset();
        append(4*block, .25f);
        for (int k=0; k<12000; ++k) {
            if (k && k%2==0) append(block*2 - (k%4==0), .25f);
            h.render();
            CHECK(std::abs(h.out[0]-.375f) < .0001f);
            CHECK(std::abs(h.out[479]-.375f) < .0001f);
        }
        std::puts("OK: 120 s simulated bursty producer and 521 ppm clock offset");
    }
    CHECK(UnmapViewOfFile(p));
    CloseHandle(map);
    CloseHandle(f);
    CHECK(canUnload() == S_OK);
    FreeLibrary(dll);
    CoUninitialize();
    return 0;
}


