import ctypes
import pathlib
import re
import sys
import tempfile
import time

temp = tempfile.TemporaryDirectory(prefix="nexen-quickslots-")
root = pathlib.Path(temp.name)
rom = root / "quickslot-test.nes"
prg = bytearray([0xEA] * 16384)
prg[0:3] = bytes([0x4C, 0x00, 0x80])
prg[-6:] = bytes([0, 0x80, 0, 0x80, 0, 0x80])
rom.write_bytes(b"NES\x1a" + bytes([1, 0]) + bytes(10) + prg)

dll_path = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else pathlib.Path(__file__).resolve().parent.parent / "bin" / "win-x64" / "Release" / "NexenCore.dll"
dll = ctypes.WinDLL(str(dll_path.resolve()))
dll.InitializeEmu.argtypes = [ctypes.c_char_p, ctypes.c_void_p, ctypes.c_void_p, ctypes.c_bool, ctypes.c_bool, ctypes.c_bool, ctypes.c_bool]
dll.LoadRom.argtypes = [ctypes.c_char_p, ctypes.c_char_p]
dll.LoadRom.restype = ctypes.c_bool
dll.SetMemoryValue.argtypes = [ctypes.c_int, ctypes.c_uint32, ctypes.c_uint8]
dll.GetMemoryValue.argtypes = [ctypes.c_int, ctypes.c_uint32]
dll.GetMemoryValue.restype = ctypes.c_uint8
dll.SaveState.argtypes = [ctypes.c_uint32]
dll.LoadState.argtypes = [ctypes.c_uint32]
dll.LoadStateFile.argtypes = [ctypes.c_char_p]
dll.SaveStateFile.argtypes = [ctypes.c_char_p]
dll.DeleteSaveState.argtypes = [ctypes.c_char_p]
dll.DeleteSaveState.restype = ctypes.c_bool
dll.SaveTimestampedState.argtypes = [ctypes.c_char_p, ctypes.c_int32]

class State(ctypes.Structure):
    _fields_ = [("path", ctypes.c_char * 2000), ("rom", ctypes.c_char * 256),
                ("timestamp", ctypes.c_int64), ("size", ctypes.c_uint32), ("origin", ctypes.c_uint32)]

dll.GetSaveStateList.argtypes = [ctypes.POINTER(State), ctypes.c_uint32]
dll.GetSaveStateList.restype = ctypes.c_uint32

def states():
    buffer = (State * 100)()
    return list(buffer[:dll.GetSaveStateList(buffer, 100)])

dll.InitializeEmu(str(root).encode(), None, None, True, True, True, True)
dll.InitDll()
assert dll.LoadRom(str(rom).encode(), None)
time.sleep(0.2)
dll.Pause()
time.sleep(0.2)

# NES internal RAM index from Core/Shared/MemoryType.h.
ram = 46
dll.SetMemoryValue(ram, 0x20, 7)
assert dll.GetMemoryValue(ram, 0x20) == 7
legacy = root / "SaveStates" / "quickslot-test_1.mss"
legacy.parent.mkdir(exist_ok=True)
dll.SaveStateFile(str(legacy).encode())
dll.SetMemoryValue(ram, 0x20, 0)
dll.LoadState(1)
assert dll.GetMemoryValue(ram, 0x20) == 7

created = {1: [], 2: []}
for slot in (1, 2):
    folder = root / "SaveStates" / "quickslot-test" / f"Slot{slot}"
    for i in range(25):
        before = set(folder.iterdir()) if folder.exists() else set()
        dll.SetMemoryValue(ram, 0x20, slot * 40 + i)
        dll.SaveState(slot)
        new_files = set(folder.iterdir()) - before
        assert len(new_files) == 1, new_files
        created[slot].append(new_files.pop().name)

for names in created.values():
    per_second = {}
    for name in names:
        match = re.fullmatch(r"(\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d)(?:_(\d+))?\.nexen-save", name)
        assert match, name
        stamp, suffix = match.groups()
        per_second[stamp] = per_second.get(stamp, 0) + 1
        expected = per_second[stamp]
        assert suffix == (None if expected == 1 else f"{expected:02d}"), name
    assert max(per_second.values()) >= 3, names

items = states()
assert len(items) == 20, len(items)
assert sum(s.origin == 3 for s in items) == 10
assert sum(s.origin == 4 for s in items) == 10
for slot in (1, 2):
    slot_states = [s for s in items if s.origin == slot + 2]
    assert all(f"Slot{slot}".encode() in s.path for s in slot_states)
    dll.SetMemoryValue(ram, 0x20, 0)
    dll.LoadState(slot)
    assert dll.GetMemoryValue(ram, 0x20) == slot * 40 + 24
    dll.LoadStateFile(slot_states[-1].path)
    assert dll.GetMemoryValue(ram, 0x20) == slot * 40 + 15
    assert dll.DeleteSaveState(slot_states[0].path)
    dll.LoadState(slot)
    assert dll.GetMemoryValue(ram, 0x20) == slot * 40 + 23

for state in states():
    if state.origin == 3:
        assert dll.DeleteSaveState(state.path)
dll.LoadState(1)
assert dll.GetMemoryValue(ram, 0x20) == 7

manual_path = ctypes.create_string_buffer(2048)
dll.SaveTimestampedState(manual_path, len(manual_path))
assert manual_path.value
assert manual_path.value.endswith(b".nexen-save")
assert sum(s.origin == 0 for s in states()) == 1
legacy_manual = pathlib.Path(manual_path.value.decode()).with_name("2000-01-01_00-00-00.mss")
legacy_manual.write_bytes(pathlib.Path(manual_path.value.decode()).read_bytes())
assert sum(s.origin == 0 for s in states()) == 2

dll.ReleaseDebugger()
dll.Release()
temp.cleanup()
print("PASS: save naming, legacy compatibility, independent queues, and load/delete fallback")
