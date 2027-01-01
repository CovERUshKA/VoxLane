#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstring>
#include <cwchar>
#include <new>
#include <numbers>
#include "Bridge.h"

extern "C" IMAGE_DOS_HEADER __ImageBase;

namespace mixdeck {

// Aligned, lock-free stores/loads to a single file-backed mapping on Windows x64.
template<class T> T read(T& slot) noexcept {
    static_assert(std::atomic_ref<T>::is_always_lock_free);
    return std::atomic_ref<T>{slot}.load(std::memory_order_acquire);
}
template<class T> void write(T& slot, T value) noexcept {
    static_assert(std::atomic_ref<T>::is_always_lock_free);
    std::atomic_ref<T>{slot}.store(value, std::memory_order_release);
}

static Shared* openBridge() noexcept {
    wchar_t file[MAX_PATH]{};
    DWORD len = GetModuleFileNameW(reinterpret_cast<HMODULE>(&__ImageBase), file, MAX_PATH);
    if (!len || len >= MAX_PATH) return nullptr;
    auto base = wcsrchr(file, L'\\');
    constexpr wchar_t data[] = L"MixDeckMic.dat";
    if (!base || (base + 1 - file) + _countof(data) > MAX_PATH) return nullptr;
    memcpy(base + 1, data, sizeof(data));

    HANDLE f = CreateFileW(file, GENERIC_READ | GENERIC_WRITE,
        FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr,
        OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT, nullptr);
    if (f == INVALID_HANDLE_VALUE) return nullptr;
    BY_HANDLE_FILE_INFORMATION info{};
    HANDLE mapping = nullptr;
    if (GetFileInformationByHandle(f, &info) && info.nNumberOfLinks == 1 &&
        !(info.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) &&
        !info.nFileSizeHigh && info.nFileSizeLow == sizeof(Shared)) {
        mapping = CreateFileMappingW(f, nullptr, PAGE_READWRITE, 0, 0, nullptr);
    }
    CloseHandle(f);
    if (!mapping) return nullptr;
    auto* p = static_cast<Shared*>(MapViewOfFile(mapping, FILE_MAP_WRITE, 0, 0, sizeof(Shared)));
    CloseHandle(mapping);
    if (p && !VirtualLock(p, sizeof(Shared))) {
        UnmapViewOfFile(p);
        return nullptr;
    }
    return p;
}

#pragma AVRT_CODE_BEGIN
static float limit(float x) noexcept {
    if (!std::isfinite(x)) return 0.f;
    const float d = std::abs(x) - .9f;
    return d <= 0.f ? x : std::copysign(.9f + d / (1.f + 10.f * d), x);
}

// Level detector for the original mic, before the voice fader and the mix.
// Keep the envelope in frames so it is independent of the host's block size.
class Ducker {
    float energyThreshold[41]{};
    uint32_t window = 0, attack = 0, hold = 0, release = 0;
    uint32_t elapsed = 0, held = 0, remaining = 0;
    float energy = 0, threshold = 0, reduced = 1.f;
    float gain = 1.f, target = 1.f, step = 0;
    bool above = false;

    void ramp(float to, uint32_t frames) noexcept {
        if (target == to) return;
        target = to;
        remaining = frames;
        step = (target - gain) / frames;
    }

    void clearDetector() noexcept {
        above = false;
        elapsed = held = 0;
        energy = 0.f;
    }

public:
    void reset() noexcept {
        clearDetector();
        remaining = 0;
        gain = target = 1.f;
    }
#pragma AVRT_CODE_END
    void setRate(uint32_t rate) noexcept {
        reset();
        window = (rate + 100) / 200; // 5 ms
        attack = 24 * rate / 1000;
        hold = rate / 5;
        release = 2 * rate / 5;
        // Compare accumulated squares directly. No log or pow in APOProcess.
        for (int db = 20; db <= 60; ++db)
            energyThreshold[db - 20] = window * std::pow(10.f, -.1f * db);
    }
#pragma AVRT_CODE_BEGIN
    void configure(uint32_t settings) noexcept {
        const auto depth = settings & 255u;
        const auto db = settings >> 8;
        if (depth == 0 || depth > 100 || db < 20 || db > 60) {
            clearDetector();
            reduced = 1.f;
            ramp(1.f, window * 2); // short click-free bypass
            return;
        }
        threshold = energyThreshold[db - 20];
        reduced = (100 - depth) / 100.f;
        if (held) ramp(reduced, attack);
    }

    float next(const float* mic, UINT32 channels) noexcept {
        if (reduced != 1.f) {
            // Read all dry channels before an in-place operation overwrites them.
            float level = 0.f;
            if (mic) {
                for (UINT32 c = 0; c < channels; ++c)
                    if (std::isfinite(mic[c])) level = std::max(level, std::abs(mic[c]));
                level = std::min(level, 1.f);
            }
            energy += level * level;
            if (++elapsed == window) {
                // Require two windows to start, then allow 4 dB of hysteresis.
                const bool loud = energy >= threshold * (held ? .4f : 1.f);
                if (loud && (above || held)) {
                    held = hold;
                    ramp(reduced, attack);
                }
                above = loud;
                elapsed = 0;
                energy = 0.f;
            }
            if (held && !--held) ramp(1.f, release);
        }
        if (remaining) gain = --remaining ? std::clamp(gain + step, 0.f, 1.f) : target;
        return gain;
    }
    float current() const noexcept { return gain; }
};

class Mixer {
    static constexpr int taps = 32, phases = 128;
    static constexpr unsigned mask = ringSize - 1;
    float kernel[phases][taps]{};
    Shared* link = nullptr;
    uint32_t rate = sourceRate;
    uint32_t gen = 0;
    uint64_t start = 0;
    double pos = 0, fill = 0;
    float voice = 1.f, music = 0.f;
    bool running = false;
    Ducker ducker;


#pragma AVRT_CODE_END
    void setRate(float sampleRate) noexcept {
        if (!(sampleRate >= 8000.f && sampleRate <= 384000.f)) return;
        rate = static_cast<uint32_t>(sampleRate + .5f);
        ducker.setRate(rate);
        // Windowed-sinc lookup for conversion to other microphone rates.
        const double cut = std::min(1.0, static_cast<double>(rate) / sourceRate);
        const double pi = std::numbers::pi;
        for (int p = 0; p < phases; ++p) {
            double sum = 0;
            for (int t = 0; t < taps; ++t) {
                double x = t - (taps / 2 - 1) - static_cast<double>(p) / phases;
                double w = .5 + .5 * std::cos(2 * pi * x / taps);
                double a = w * ((x == 0) ? cut : std::sin(pi * cut * x) / (pi * x));
                kernel[p][t] = static_cast<float>(a);
                sum += a;
            }
            for (auto& f : kernel[p]) f = static_cast<float>(f / sum);
        }
    }

#pragma AVRT_CODE_BEGIN
    float sample(uint64_t end) const noexcept {
        const auto center = static_cast<uint64_t>(pos);
        const int phase = std::clamp(static_cast<int>((pos - center) * phases), 0, phases-1);
        if (phase == 0 && rate >= sourceRate) return read(link->mono[center & mask]);
        float s = 0;
        for (int i = 0; i < taps; ++i) {
            // Unsigned wrap also excludes taps before the first frame.
            const uint64_t frame = center + i - (taps / 2 - 1);
            if (frame < end) s += read(link->mono[frame & mask]) * kernel[phase][i];
        }
        return s;
    }

    struct Block {
        uint64_t end = 0;
        double step = 1;
        float song = 0, mic = 1;
    };

    bool prepare(Block& block, int count) noexcept {
        if (!link || read(link->magic) != versionTag) return false;
        const auto generation = read(link->generation);
        const auto end = read(link->written);
        const auto last = read(link->producerTick);
        const auto first = read(link->startTick);
        const auto now = GetTickCount64();
        const auto song = read(link->music), mic = read(link->voice);
        if (!end || end >= (1ULL << 48) || !last || last > now || now - last > 500 ||
            first > last || !(song >= 0 && song <= 1 && mic >= 0 && mic <= 1) ||
            generation != read(link->generation) || read(link->magic) != versionTag) return false;

        const double scale = static_cast<double>(sourceRate) / rate;
        const double target = std::clamp(1440.0 + count * scale, 1920.0, 6000.0);
        if (gen != generation || start != first) {
            gen = generation;
            start = first;
            pos = 0;
            running = false;
        }
        // Late joins skip stale music, never rewind the cursor during a generation.
        if (end - pos > target + 4800) {
            pos = end - target;
            running = false;
        }
        const double ahead = end - pos;
        if (ahead <= 0) return false;
        if (!running) {
            // Start a one-shot even if shorter than the normal jitter buffer.
            if (ahead < target && now - last < 32) return false;
            running = true;
            fill = target;
            music = song;
            voice = 1.f;
            ducker.reset();
        }
        // Ignore packet jitter, then slowly compensate for differing device clocks.
        fill += (ahead - fill) * std::min(1.0, .6 * count / rate);
        const double error = fill - target;
        const double drift = std::copysign(std::clamp((std::abs(error) - 660.0) / 480000.0, 0.0, .002), error);
        block = {end, scale * (1.0 + drift), song, mic};
        return true;
    }

public:
    bool process(const float* ins, float* outs, int n, UINT32 channels) noexcept {
        if (n <= 0 || !outs) return false;
        Block b;
        const bool active = prepare(b, n);
        if (!active) {
            running = false;
            ducker.reset();
        } else {
            ducker.configure(b.mic > 0 && b.song > 0 ? read(link->duckSettings) : 0u);
        }
        const float slew = 1.f / (.002f * rate);
        float peak = 0;
        bool mixed = false;
        for (int i = 0; i < n; ++i) {
            const bool valid = active && pos < b.end;
            size_t index = static_cast<size_t>(i) * channels;
            float s = 0;
            if (valid) {
                s = sample(b.end);
                if (!std::isfinite(s)) s = 0;
                pos += b.step;
                music += std::clamp(b.song - music, -slew, slew);
                voice += std::clamp(b.mic - voice, -slew, slew);
                s *= music * ducker.next(ins ? ins + index : nullptr, channels);
                mixed |= music > 0;
            }
            for (UINT32 c = 0; c < channels; ++c, ++index) {
                float dry = ins ? ins[index] : 0.f;
                float y = valid && (s != 0 || voice != 1.f) ? limit(dry * voice + s) : dry;
                outs[index] = y;
                peak = std::max(peak, std::abs(y));
            }
        }
        if (link) {
            const auto tick = GetTickCount64();
            write(link->rate, rate);
            write(link->peak, std::min(1.f, peak));
            write(link->duckGain, ducker.current());
            if (mixed) write(link->mixedTick, tick);
            write(link->consumerTick, tick);
        }
        return peak > 0;
    }
#pragma AVRT_CODE_END
    void connect(float sampleRate) noexcept {
        setRate(sampleRate);
        if (!link) link = openBridge();
    }
    ~Mixer() {
        if (link) {
            VirtualUnlock(link, sizeof(Shared));
            UnmapViewOfFile(link);
        }
    }
};

}
