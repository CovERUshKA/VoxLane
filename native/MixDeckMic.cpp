// Windows capture APO derived from the supplied MinimalAPO project.
// Its original public domain dedication is in MinimalAPO-License.txt.
#include "Mixer.h"
#include <new>
#include <limits>

namespace mixdeck {
static LONG liveObjects = 0, serverLocks = 0;
#pragma warning(push)
#pragma warning(disable:4815) // SDK CRegAPOProperties<1> uses zero extra IIDs.
const CRegAPOProperties<1> properties(__uuidof(MixDeckMic), L"MixDeck Mic", L"MixDeck", 1, 0,
    __uuidof(IAudioProcessingObject), static_cast<APO_FLAG>(APO_FLAG_DEFAULT | APO_FLAG_INPLACE));
#pragma warning(pop)

// Support both normal COM activation and aggregation. The factory initially
// exposes the non-delegating identity to an outer COM controller.
class MixDeckMic final : public CBaseAudioProcessingObject, public IAudioSystemEffects2 {
    class Identity final : public IUnknown {
        MixDeckMic* owner;
        LONG refs = 1;
    public:
        explicit Identity(MixDeckMic* instance) : owner(instance) {}
        STDMETHODIMP QueryInterface(REFIID iid, void** result) override {
            if (!result) return E_POINTER;
            *result = nullptr;
            if (iid == __uuidof(IUnknown)) {
                *result = static_cast<IUnknown*>(this);
                AddRef();
                return S_OK;
            }
            if (iid == __uuidof(IAudioProcessingObject))
                *result = static_cast<IAudioProcessingObject*>(owner);
            else if (iid == __uuidof(IAudioProcessingObjectRT))
                *result = static_cast<IAudioProcessingObjectRT*>(owner);
            else if (iid == __uuidof(IAudioProcessingObjectConfiguration))
                *result = static_cast<IAudioProcessingObjectConfiguration*>(owner);
            else if (iid == __uuidof(IAudioSystemEffects))
                *result = static_cast<IAudioSystemEffects*>(owner);
            else if (iid == __uuidof(IAudioSystemEffects2))
                *result = static_cast<IAudioSystemEffects2*>(owner);
            else return E_NOINTERFACE;
            owner->AddRef();
            return S_OK;
        }
        STDMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&refs); }
        STDMETHODIMP_(ULONG) Release() override {
            const LONG r = InterlockedDecrement(&refs);
            if (!r) {
                MixDeckMic* instance = owner;
                instance->~MixDeckMic();
                AERT_Free(instance);
                InterlockedDecrement(&liveObjects);
            }
            return r;
        }
    };
    Identity identity{this};
    IUnknown* outer;
    UINT32 channels = 0, maxFrames = 0;
    Mixer mixer;
    bool discovery = false;
    explicit MixDeckMic(IUnknown* controller) :
        CBaseAudioProcessingObject(properties), outer(controller ? controller : &identity) {
        InterlockedIncrement(&liveObjects);
    }
public:
    static HRESULT create(IUnknown* controller, REFIID iid, void** result) {
        if (!result) return E_POINTER;
        *result = nullptr;
        if (controller && iid != __uuidof(IUnknown)) return CLASS_E_NOAGGREGATION;
        void* storage = nullptr;
        HRESULT hr = AERT_Allocate(sizeof(MixDeckMic), &storage);
        if (FAILED(hr)) return hr;
        auto* instance = new (storage) MixDeckMic(controller);
        hr = instance->identity.QueryInterface(iid, result);
        instance->identity.Release();
        return hr;
    }
    STDMETHODIMP QueryInterface(REFIID iid, void** result) override { return outer->QueryInterface(iid, result); }
    STDMETHODIMP_(ULONG) AddRef() override { return outer->AddRef(); }
    STDMETHODIMP_(ULONG) Release() override { return outer->Release(); }

    STDMETHODIMP GetLatency(HNSTIME* time) override {
        if (!time) return E_POINTER;
        *time = 0; // the microphone path is never buffered
        return m_bIsLocked ? S_OK : APOERR_ALREADY_UNLOCKED;
    }
    STDMETHODIMP GetEffectsList(LPGUID* effects, UINT* count, HANDLE) override {
        // This effect has a fixed identity for its entire lifetime.
        if (!effects || !count) return E_POINTER;
        *count = 0;
        *effects = static_cast<GUID*>(CoTaskMemAlloc(sizeof(GUID)));
        if (!*effects) return E_OUTOFMEMORY;
        **effects = __uuidof(MixDeckMic);
        *count = 1;
        return S_OK;
    }
    STDMETHODIMP Initialize(UINT32 bytes, BYTE* data) override {
        if (m_bIsInitialized) return APOERR_ALREADY_INITIALIZED;
        if (!data) return E_POINTER;
        if (bytes == sizeof(APOInitSystemEffects2)) {
            discovery = reinterpret_cast<const APOInitSystemEffects2*>(data)->InitializeForDiscoveryOnly != FALSE;
        } else if (bytes == sizeof(APOInitSystemEffects3)) {
            discovery = reinterpret_cast<const APOInitSystemEffects3*>(data)->InitializeForDiscoveryOnly != FALSE;
        } else if (bytes != sizeof(APOInitSystemEffects)) return E_INVALIDARG;
        m_bIsInitialized = true;
        return S_OK;
    }

    STDMETHODIMP LockForProcess(UINT32 nIn, APO_CONNECTION_DESCRIPTOR** in,
                               UINT32 nOut, APO_CONNECTION_DESCRIPTOR** out) override {
        if (!m_bIsInitialized) return APOERR_NOT_INITIALIZED;
        if (m_bIsLocked) return APOERR_APO_LOCKED;
        if (nIn != 1 || nOut != 1) return APOERR_NUM_CONNECTIONS_INVALID;
        if (!in || !in[0] || !out || !out[0] || !in[0]->pFormat || !out[0]->pFormat)
            return E_POINTER;
        UNCOMPRESSEDAUDIOFORMAT fmt{};
        HRESULT hr = out[0]->pFormat->GetUncompressedAudioFormat(&fmt);
        if (FAILED(hr)) return hr;
        if (fmt.dwBytesPerSampleContainer != sizeof(float) || fmt.dwValidBitsPerSample != 32 ||
            fmt.guidFormatType != KSDATAFORMAT_SUBTYPE_IEEE_FLOAT || fmt.dwSamplesPerFrame == 0 ||
            !(fmt.fFramesPerSecond >= 8000.f && fmt.fFramesPerSecond <= 384000.f))
            return APOERR_INVALID_CONNECTION_FORMAT;
        hr = CBaseAudioProcessingObject::LockForProcess(nIn, in, nOut, out);
        if (FAILED(hr)) return hr;
        channels = fmt.dwSamplesPerFrame;
        maxFrames = std::min(in[0]->u32MaxFrameCount, out[0]->u32MaxFrameCount);
        if (!discovery) mixer.connect(fmt.fFramesPerSecond);
        return S_OK;
    }
#pragma AVRT_CODE_BEGIN
    STDMETHODIMP_(void) APOProcess(UINT32 nIn, APO_CONNECTION_PROPERTY** in,
                                   UINT32 nOut, APO_CONNECTION_PROPERTY** out) override {
        if (nOut != 1 || !out || !out[0]) return;
        auto& dst = *out[0];
        if (!m_bIsLocked || nIn != 1 || !in || !in[0] || !dst.pBuffer ||
            in[0]->u32ValidFrameCount > maxFrames || in[0]->u32ValidFrameCount > INT_MAX ||
            (in[0]->u32BufferFlags != BUFFER_VALID && in[0]->u32BufferFlags != BUFFER_SILENT)) {
            dst.u32BufferFlags = BUFFER_INVALID;
            dst.u32ValidFrameCount = 0;
            return;
        }
        const unsigned n = in[0]->u32ValidFrameCount;
        const bool silent = in[0]->u32BufferFlags == BUFFER_SILENT;
        const float* src = silent ? nullptr : reinterpret_cast<const float*>(in[0]->pBuffer);
        // Input and output buffers may alias. An input marked SILENT need
        // not contain zeros, so never read it when constructing the mix.
        bool audible = mixer.process(src, reinterpret_cast<float*>(dst.pBuffer),
                                     static_cast<int>(n), channels);
        dst.u32ValidFrameCount = n;
        dst.u32BufferFlags = (src || audible) ? BUFFER_VALID : BUFFER_SILENT;
    }
#pragma AVRT_CODE_END
};

class ClassFactory final : public IClassFactory {
    LONG refs = 1;
public:
    ClassFactory() { InterlockedIncrement(&liveObjects); }
    STDMETHODIMP QueryInterface(REFIID iid, void** result) override {
        if (!result) return E_POINTER;
        *result = nullptr;
        if (iid != __uuidof(IUnknown) && iid != __uuidof(IClassFactory)) return E_NOINTERFACE;
        *result = static_cast<IClassFactory*>(this);
        AddRef();
        return S_OK;
    }
    STDMETHODIMP_(ULONG) AddRef() override { return InterlockedIncrement(&refs); }
    STDMETHODIMP_(ULONG) Release() override {
        const LONG r = InterlockedDecrement(&refs);
        if (!r) {
            delete this;
            InterlockedDecrement(&liveObjects);
        }
        return r;
    }
    STDMETHODIMP CreateInstance(IUnknown* outer, REFIID iid, void** result) override {
        return MixDeckMic::create(outer, iid, result);
    }
    STDMETHODIMP LockServer(BOOL lock) override {
        if (lock) InterlockedIncrement(&serverLocks);
        else InterlockedDecrement(&serverLocks);
        return S_OK;
    }
};
}

using namespace mixdeck;
STDAPI DllCanUnloadNow() {
    return InterlockedCompareExchange(&liveObjects, 0, 0) == 0 &&
           InterlockedCompareExchange(&serverLocks, 0, 0) == 0 ? S_OK : S_FALSE;
}
STDAPI DllGetClassObject(REFCLSID clsid, REFIID iid, void** result) {
    if (!result) return E_POINTER;
    *result = nullptr;
    if (clsid != __uuidof(MixDeckMic)) return CLASS_E_CLASSNOTAVAILABLE;
    auto* factory = new (std::nothrow) ClassFactory;
    if (!factory) return E_OUTOFMEMORY;
    HRESULT hr = factory->QueryInterface(iid, result);
    factory->Release();
    return hr;
}

#include "Registration.h"
