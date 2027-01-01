#pragma once
#include <cstddef>
#include <cstdint>

#include <BaseAudioProcessingObject.h>
#include <audioengineextensionapo.h>

namespace mixdeck {
class __declspec(uuid("4499E87F-C614-4F0C-B551-211641044D54")) MixDeckMic;

constexpr uint32_t versionTag = 0x4D445831;
constexpr uint32_t ringSize = 16384;
constexpr uint32_t sourceRate = 48000;

// Bridge protocol. The sender publishes the index after writing the audio.
// The plug-in writes offsets 32-55 and duckGain. V2 appends the two
// ducking fields without moving any audio data or exposing voice samples.
struct Shared {
    uint32_t magic, generation;
    uint64_t written, producerTick;
    float music, voice;
    uint64_t consumerTick;
    float peak;
    uint32_t rate;
    uint64_t mixedTick, startTick;
    float mono[ringSize];
    uint32_t duckSettings; // bits 0..7 reduction %, 8..15 magnitude of negative dBFS
    float duckGain;        // 1 = normal music level
};
static_assert(offsetof(Shared, consumerTick) == 32 && offsetof(Shared, mixedTick) == 48);
static_assert(offsetof(Shared, mono) == 64 && offsetof(Shared, duckSettings) == 65600);
static_assert(offsetof(Shared, duckGain) == 65604 && sizeof(Shared) == 65608);

}

