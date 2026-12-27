"""Windows GPU counters for one running benchmark process, sampled only at phase boundaries."""

import ctypes as ct
import struct
import sys
import time

# Native PDH_RAW_COUNTER_ITEM_W. The name pointer is followed by an 8-byte
# aligned PDH_RAW_COUNTER (status, FILETIME, two 64-bit values, multi-count).
_ITEM = struct.Struct("@P0qIIIqqI0q")
_MORE_DATA = 0x800007D2
_MIB = 1024 * 1024


def _load_pdh():
    if sys.platform != "win32":
        return None
    try:
        pdh = ct.WinDLL("pdh.dll", winmode=0x800)  # LOAD_LIBRARY_SEARCH_SYSTEM32
        handle = ct.c_void_p
        size = ct.POINTER(ct.c_uint32)
        pdh.PdhOpenQueryW.argtypes = [ct.c_wchar_p, ct.c_size_t, ct.POINTER(handle)]
        pdh.PdhAddEnglishCounterW.argtypes = [handle, ct.c_wchar_p, ct.c_size_t, ct.POINTER(handle)]
        pdh.PdhCollectQueryData.argtypes = [handle]
        pdh.PdhGetRawCounterArrayW.argtypes = [handle, size, size, ct.c_void_p]
        pdh.PdhGetRawCounterArrayW.restype = ct.c_uint32
        pdh.PdhCloseQuery.argtypes = [handle]
        return pdh
    except (OSError, AttributeError):
        return None


_PDH = _load_pdh()


def _values(counter, prefix):
    if not counter:
        return None
    size, count = ct.c_uint32(), ct.c_uint32()
    read = _PDH.PdhGetRawCounterArrayW
    status = read(counter, ct.byref(size), ct.byref(count), None)
    if status != _MORE_DATA or not size.value:
        return None
    buffer = ct.create_string_buffer(size.value)
    if read(counter, ct.byref(size), ct.byref(count), buffer) != 0:
        return None

    # Names live in the same allocation. Resolve offsets inside the returned
    # buffer so that even a malformed counter cannot cause an unbounded read.
    base = _ITEM.size * count.value
    if base >= size.value or size.value > len(buffer):
        return None
    names = buffer[base:size.value].decode("utf-16-le", errors="replace")
    values = {}
    for offset in range(0, base, _ITEM.size):
        address, status, _, _, ticks, _, _ = _ITEM.unpack_from(buffer, offset)
        start = (address - ct.addressof(buffer) - base) // 2
        if start < 0 or not names.startswith(prefix, start):
            continue
        end = names.find("\0", start)
        name = names[start:end]
        if end < 0 or status not in (0, 1) or ticks < 0 or name in values:
            return None
        values[name] = ticks
    return values or None


class GpuMeter:
    """Keep the PID alive for both samples. Call close() before releasing it."""

    def __init__(self, pid: int):
        if not isinstance(pid, int) or pid <= 0:
            raise ValueError("Expected a positive process ID")
        self._prefix = f"pid_{pid}_"
        self._query = ct.c_void_p()
        self._counters = {}
        if _PDH is None or _PDH.PdhOpenQueryW(None, 0, ct.byref(self._query)) != 0:
            self._query = None
            return
        for key, group, field in (
            ("engines", "GPU Engine", "Running Time"),
            ("dedicated", "GPU Process Memory", "Dedicated Usage"),
            ("shared", "GPU Process Memory", "Shared Usage"),
        ):
            path = rf"\{group}({self._prefix}*)\{field}"
            counter = ct.c_void_p()
            if _PDH.PdhAddEnglishCounterW(self._query, path, 0, ct.byref(counter)) == 0:
                self._counters[key] = counter

    def snapshot(self) -> dict:
        if not self._query or _PDH.PdhCollectQueryData(self._query) != 0:
            return {}
        sample = {"time_ns": time.perf_counter_ns()}
        for key, counter in self._counters.items():
            sample[key] = _values(counter, self._prefix)
        return sample

    @staticmethod
    def delta(before: dict, after: dict) -> dict:
        def memory(key):
            values = after.get(key)
            return sum(values.values()) / _MIB if values else None

        interval = busy = total = None
        if before and after:
            interval = (after["time_ns"] - before["time_ns"]) / 1_000_000
            left, right = before.get("engines"), after.get("engines")
            # A changed instance set or a counter reset makes a delta unreliable.
            if left and right and left.keys() == right.keys() and interval > 0:
                times = [(right[key] - left[key]) / 10_000 for key in left]  # 100 ns to ms
                if min(times) >= 0:
                    total = sum(times)
                    busy = 100 * max(times) / interval

        return {
            "gpu_interval_ms": interval,
            "gpu_ms": total,  # Summed engine time. Multiple engines can execute in parallel.
            "gpu_busy_pct": busy,  # Busiest single engine over the whole interval.
            "gpu_dedicated_mib": memory("dedicated"),
            "gpu_shared_mib": memory("shared"),
        }

    def close(self):
        if self._query:
            _PDH.PdhCloseQuery(self._query)
            self._query = None
