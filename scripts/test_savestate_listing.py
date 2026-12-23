import ctypes
import os
import pathlib
import sys
import tempfile
import time

dll_path = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else pathlib.Path(__file__).resolve().parent.parent / "bin" / "win-x64" / "Release" / "NexenCore.dll"
dll = ctypes.WinDLL(str(dll_path.resolve()))
dll.InitializeEmu.argtypes = [ctypes.c_char_p, ctypes.c_void_p, ctypes.c_void_p, ctypes.c_bool, ctypes.c_bool, ctypes.c_bool, ctypes.c_bool]
dll.LoadRom.argtypes = [ctypes.c_char_p, ctypes.c_char_p]
dll.LoadRom.restype = ctypes.c_bool
dll.GetSaveStateCount.restype = ctypes.c_uint32

class State(ctypes.Structure):
    _fields_ = [("path", ctypes.c_char * 2000), ("rom", ctypes.c_char * 256),
                ("timestamp", ctypes.c_int64), ("size", ctypes.c_uint32), ("origin", ctypes.c_uint32)]

dll.GetSaveStateList.argtypes = [ctypes.POINTER(State), ctypes.c_uint32]
dll.GetSaveStateList.restype = ctypes.c_uint32
dll.GetSaveStateListSnapshot.argtypes = [ctypes.POINTER(ctypes.c_uint32)]
dll.GetSaveStateListSnapshot.restype = ctypes.POINTER(State)
dll.GetSaveStateListSnapshotForDirectory.argtypes = [ctypes.c_char_p, ctypes.POINTER(ctypes.c_uint32)]
dll.GetSaveStateListSnapshotForDirectory.restype = ctypes.POINTER(State)
dll.ReleaseSaveStateListSnapshot.argtypes = [ctypes.POINTER(State)]

def snapshot(directory=None):
    count = ctypes.c_uint32()
    pointer = (dll.GetSaveStateListSnapshot(ctypes.byref(count)) if directory is None else
               dll.GetSaveStateListSnapshotForDirectory(os.fsencode(directory), ctypes.byref(count)))
    try:
        return [State.from_buffer_copy(pointer[i]) for i in range(count.value)]
    finally:
        dll.ReleaseSaveStateListSnapshot(pointer)

with tempfile.TemporaryDirectory(prefix="nexen-state-list-") as temp:
    root = pathlib.Path(temp)
    rom = root / "listing.nes"
    prg = bytearray([0xEA] * 16384)
    prg[0:3] = bytes([0x4C, 0x00, 0x80])
    prg[-6:] = bytes([0, 0x80, 0, 0x80, 0, 0x80])
    rom.write_bytes(b"NES\x1a" + bytes([1, 0]) + bytes(10) + prg)
    folder = root / "SaveStates" / "listing"
    manual = folder / "Manual"
    manual.mkdir(parents=True)
    for i in range(1500):
        state = manual / f"2026-01-01_00-{i // 60:02}-{i % 60:02}.nexen-save"
        state.write_bytes(b"test")
        os.utime(state, (1_700_000_000 + i, 1_700_000_000 + i))
    legacy = folder / "auto_2026-01-02_00-00-00.mss"
    legacy.write_bytes(b"legacy")
    os.utime(legacy, (1_700_100_000, 1_700_100_000))

    dll.InitializeEmu(str(root).encode(), None, None, True, True, True, True)
    dll.InitDll()
    assert dll.LoadRom(str(rom).encode(), None)
    dll.Pause()
    times = []
    for _ in range(3):
        start = time.perf_counter()
        states = snapshot()
        times.append((time.perf_counter() - start) * 1000)
        assert len(states) == 1501, len(states)
        assert states[0].origin == 1 and states[0].size == 6
        assert pathlib.Path(os.fsdecode(states[0].path)).parent.name == "Auto"
        assert all(state.origin == 0 and state.size == 4 for state in states[1:])
        assert pathlib.Path(os.fsdecode(states[1].path)).name == "2026-01-01_00-24-59.nexen-save"
    extra = manual / "2026-01-03_00-00-00.nexen-save"
    extra.write_bytes(b"new")
    assert len(snapshot()) == 1502
    extra.unlink()
    assert len(snapshot()) == 1501
    modified = manual / "2026-01-01_00-00-00.nexen-save"
    modified.write_bytes(b"updated")
    os.utime(modified, (1_700_200_000, 1_700_200_000))
    changed = snapshot()
    assert pathlib.Path(os.fsdecode(changed[0].path)) == modified
    assert changed[0].size == 7
    by_directory = snapshot(folder)
    for a, b in zip(by_directory, changed):
        assert (pathlib.Path(os.fsdecode(a.path)), a.rom, a.timestamp, a.size, a.origin) == (
            pathlib.Path(os.fsdecode(b.path)), b.rom, b.timestamp, b.size, b.origin
        ), (
            a.path, b.path, a.rom, b.rom, a.timestamp, b.timestamp, a.size, b.size, a.origin, b.origin
        )
    assert len(by_directory) == len(changed)
    dll.ReleaseDebugger()
    dll.Release()
    print("Picker snapshot (1501 saves), milliseconds:", ", ".join(f"{t:.1f}" for t in times))
    print("PASS: ordering, origins, sizes and legacy migration")
