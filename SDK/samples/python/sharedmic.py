"""SharedMic V1 example for Windows. Synchronous, single-threaded, no external packages."""

from ctypes import WinDLL, WinError, byref, c_void_p, cast, create_string_buffer, get_last_error
from ctypes.wintypes import DWORD, HANDLE
from dataclasses import dataclass
import math
import msvcrt
import os
import struct
import time

kernel = WinDLL("kernel32", use_last_error=True)
security = WinDLL("advapi32", use_last_error=True)
kernel.CreateFileW.restype = HANDLE
kernel.OpenProcess.restype = HANDLE
kernel.LocalFree.restype = HANDLE
GENERAL, VOICE, MIXDECK = 0, 0x40000000, 0x20000000


def _check(ok):
    if not ok:
        raise WinError(get_last_error())


def _token_info(token, field):
    length = DWORD()
    security.GetTokenInformation(token, field, None, 0, byref(length))
    if not length.value:
        raise WinError(get_last_error())
    info = create_string_buffer(length.value)
    _check(security.GetTokenInformation(token, field, info, length, byref(length)))
    return info


def _verify_owner(handle, session):
    server_session = DWORD()
    _check(kernel.GetNamedPipeServerSessionId(handle, byref(server_session)))
    if session != server_session.value:
        raise PermissionError("The hub is in another Windows session")
    owner, descriptor = c_void_p(), c_void_p()
    # SE_KERNEL_OBJECT, OWNER_SECURITY_INFORMATION
    rc = security.GetSecurityInfo(handle, 6, 1, byref(owner), None, None, None, byref(descriptor))
    if rc:
        raise WinError(rc)
    try:
        # A Windows service or elevated process may have a group as its default
        # object owner. Compare the actual server user and elevation as well.
        pid = DWORD()
        _check(kernel.GetNamedPipeServerProcessId(handle, byref(pid)))
        process = HANDLE(kernel.OpenProcess(0x1000, False, pid))  # QUERY_LIMITED_INFORMATION
        if not process.value:
            raise WinError(get_last_error())
        token = HANDLE()
        try:
            _check(security.OpenProcessToken(process, 8, byref(token)))  # TOKEN_QUERY
            current = HANDLE(-4)  # GetCurrentProcessToken()
            client_user = c_void_p.from_buffer(_token_info(current, 1))  # TokenUser
            server_user = c_void_p.from_buffer(_token_info(token, 1))
            server_owner = c_void_p.from_buffer(_token_info(token, 4))   # TokenOwner
            if not security.EqualSid(client_user, server_user):
                raise PermissionError("The hub belongs to another Windows account")
            if not owner.value or not (security.EqualSid(owner, server_user)
                                       or security.EqualSid(owner, server_owner)):
                raise PermissionError("Unexpected pipe owner")
            if _token_info(token, 20).raw != _token_info(current, 20).raw:
                raise PermissionError("Run both apps at the same elevation level")
        finally:
            if token.value:
                kernel.CloseHandle(token)
            kernel.CloseHandle(process)
    finally:
        kernel.LocalFree(descriptor)


@dataclass(frozen=True)
class Status:
    active: bool
    mixing: bool
    voice_active: bool
    voice_peak: float
    peak: float
    duck_gain: float


class Client:
    """Connect to an existing local hub. Use one worker thread for all calls."""

    def __init__(self, pipe_name=None):
        session = DWORD()
        _check(kernel.ProcessIdToSessionId(os.getpid(), byref(session)))
        name = pipe_name or f"MixDeck.Shared.V1.{session.value}"
        if any(c in name for c in "/\\\0"):
            raise ValueError("Supply the local pipe name only")
        path = "\\\\.\\pipe\\" + name
        deadline = time.monotonic() + 2.2
        while True:
            # OPEN_EXISTING, SECURITY_SQOS_PRESENT | SECURITY_IDENTIFICATION
            raw = kernel.CreateFileW(path, 0xC0000000, 0, None, 3, 0x110000, None)
            if raw != HANDLE(-1).value:
                break
            err = get_last_error()
            if err not in (2, 231) or time.monotonic() >= deadline:
                raise WinError(err)
            time.sleep(.025)
        self.handle = HANDLE(raw)
        try:
            _verify_owner(self.handle, session.value)
            self.fd = msvcrt.open_osfhandle(raw, os.O_RDWR | os.O_BINARY | os.O_NOINHERIT)
        except BaseException:
            kernel.CloseHandle(self.handle)
            raise
        self.status = None
        self.last = time.monotonic()
        try:
            while self.poll() is None:
                if time.monotonic() >= deadline:
                    raise TimeoutError("SharedMic greeting timed out")
                time.sleep(.005)
        except BaseException:
            self.close()
            raise

    def poll(self):
        """Read available 16-byte status records. Call regularly even if idle."""
        if self.fd is None:
            raise ValueError("Closed SharedMic client")
        available = DWORD()
        while True:
            _check(kernel.PeekNamedPipe(self.handle, None, 0, None, byref(available), None))
            if available.value < 16:
                if time.monotonic() - self.last > 2:
                    raise TimeoutError("No status from SharedMic")
                return self.status
            data = bytearray()
            while len(data) < 16:
                part = os.read(self.fd, 16 - len(data))
                if not part:
                    raise BrokenPipeError("Disconnected from SharedMic")
                data.extend(part)
            tag, flags, peak, duck = struct.unpack("<IIff", data)
            if tag != 0x3148554D:
                raise ValueError("Unexpected SharedMic protocol")
            self.last = time.monotonic()
            self.status = Status(bool(flags & 1), bool(flags & 2), bool(flags & 4),
                                 (flags >> 16) / 65535, peak, duck)

    def push(self, samples, *, gain=1.0, dry=1.0, role=GENERAL, reduction=0, threshold=-36):
        """Send 1..4800 mono samples. An empty sequence requests a flush."""
        if not 0 <= gain <= 1 or not 0 <= dry <= 1:
            raise ValueError("Gain and dry must be within [0, 1]")
        if role not in (GENERAL, VOICE, MIXDECK):
            raise ValueError("Invalid source role")
        if not 0 <= reduction <= 100 or not -60 <= threshold <= -20:
            raise ValueError("Reduction 0..100, threshold -60..-20")
        if len(samples) > 4800:
            raise ValueError("Split input into blocks of 4800 samples or less")
        self.poll()
        controls = role | ((int(reduction) | (-int(threshold) << 8)) if reduction else 0)
        pcm = [max(-1., min(1., x)) if math.isfinite(x) else 0. for x in samples]
        data = struct.pack("<iffI", len(pcm), gain, dry, controls) + struct.pack(f"<{len(pcm)}f", *pcm)
        while data:
            written = os.write(self.fd, data)
            if not written:
                raise BrokenPipeError("Could not write to SharedMic")
            data = data[written:]

    def flush(self):
        self.push(())

    def close(self):
        if self.fd is not None:
            os.close(self.fd)
            self.fd = None

    def __enter__(self):
        return self

    def __exit__(self, *exc):
        self.close()
