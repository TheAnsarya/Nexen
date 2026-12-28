#include "pch.h"
#include "Core/Shared/LightweightCdlRecorder.h"
#include "Core/Shared/Interfaces/IConsole.h"
#include "Core/Shared/MemoryOperationType.h"
#include "Core/Debugger/DebugUtilities.h"
#include "Core/NES/NesConsole.h"
#include "Core/NES/BaseMapper.h"
#include "Core/SNES/SnesConsole.h"
#include "Core/SNES/SnesCpu.h"
#include "Core/SNES/SnesMemoryManager.h"

LightweightCdlRecorder::LightweightCdlRecorder(IConsole* console, CpuType cpuType, MemoryType prgRomType, uint32_t prgRomSize)
{
	_cpuType = cpuType;
	_prgRomType = prgRomType;
	SetConsole(console);
	_cpuMemType = DebugUtilities::GetCpuMemoryType(cpuType);
	_size = prgRomSize;
	_cdl.resize(prgRomSize);
	_xrefKeys.resize(XrefCapacity);
	_xrefTypes.resize(XrefCapacity);
	_xrefSlots.resize(XrefMaxFill);
	if(cpuType == CpuType::Snes) {
		_snesStateHead = _snesStateTail = new SnesStateBlock();
		_snesStatePages = std::make_unique<atomic<uint32_t*>[]>(SnesStatePageCount);
		for(uint32_t i = 0; i < SnesStatePageCount; i++) {
			_snesStatePages[i].store(nullptr, std::memory_order_relaxed);
		}
	}
	BuildOpcodeTable();
}

LightweightCdlRecorder::~LightweightCdlRecorder()
{
	if(_snesStatePages) {
		for(uint32_t i = 0; i < SnesStatePageCount; i++) {
			delete[] _snesStatePages[i].load(std::memory_order_relaxed);
		}
	}
	while(_snesStateHead) {
		SnesStateBlock* next = _snesStateHead->Next.load(std::memory_order_relaxed);
		delete _snesStateHead;
		_snesStateHead = next;
	}
}

void LightweightCdlRecorder::SetConsole(IConsole* console)
{
	_console = console;
	_nesMapper = console && _cpuType == CpuType::Nes && _prgRomType == MemoryType::NesPrgRom
		? static_cast<NesConsole*>(console)->GetMapper() : nullptr;
	_snesCpu = console && _cpuType == CpuType::Snes ? static_cast<SnesConsole*>(console)->GetCpu() : nullptr;
	_snesMemory = console && _cpuType == CpuType::Snes && _prgRomType == MemoryType::SnesPrgRom
		? static_cast<SnesConsole*>(console)->GetMemoryManager() : nullptr;
}

void LightweightCdlRecorder::BuildOpcodeTable()
{
	auto set = [&](std::initializer_list<int> ops, uint8_t cls) {
		for(int op : ops) {
			_opClass[op] = cls;
		}
	};
	auto setMasked = [&](uint8_t mask, uint8_t value, uint8_t cls) {
		for(int i = 0; i < 256; i++) {
			if((i & mask) == value) {
				_opClass[i] = cls;
			}
		}
	};

	switch(_cpuType) {
		case CpuType::Nes:
			set({ 0x20 }, 1);
			set({ 0x4C, 0x6C }, 2);
			setMasked(0x1F, 0x10, 3);
			break;

		case CpuType::Snes:
			set({ 0x20, 0xFC, 0x22 }, 1);
			set({ 0x4C, 0x5C, 0x6C, 0x7C, 0xDC }, 2);
			setMasked(0x1F, 0x10, 3);
			set({ 0x80, 0x82 }, 3);
			break;

		case CpuType::Pce:
			set({ 0x20, 0x44 }, 1);
			set({ 0x4C, 0x6C, 0x7C }, 2);
			setMasked(0x1F, 0x10, 3);
			set({ 0x80 }, 3);
			break;

		case CpuType::Gameboy:
			set({ 0xCD, 0xC4, 0xCC, 0xD4, 0xDC }, 1);
			setMasked(0xC7, 0xC7, 1);
			set({ 0xC3, 0xC2, 0xCA, 0xD2, 0xDA, 0xE9 }, 2);
			set({ 0x18, 0x20, 0x28, 0x30, 0x38 }, 3);
			break;

		case CpuType::Sms:
			set({ 0xCD }, 1);
			setMasked(0xC7, 0xC4, 1);
			setMasked(0xC7, 0xC7, 1);
			set({ 0xC3, 0xE9 }, 2);
			setMasked(0xC7, 0xC2, 2);
			set({ 0x18, 0x20, 0x28, 0x30, 0x38, 0x10 }, 3);
			break;

		default:
			//GBA/WS: control flow can't be classified from a single opcode byte, only data cross-refs are recorded
			break;
	}
}

bool LightweightCdlRecorder::ResolveRom(uint32_t addr, uint32_t& romOffset)
{
	//The mapping is resolved on every access (no cache) so bank switching is always handled correctly
	if(_nesMapper) {
		return _nesMapper->TryGetPrgRomOffset((uint16_t)addr, romOffset);
	}
	AddressInfo abs;
	if(_snesMemory) {
		abs = _snesMemory->GetRomAddressForRecording(addr);
	} else {
		AddressInfo rel = { (int32_t)addr, _cpuMemType };
		abs = _console->GetAbsoluteAddress(rel);
	}
	if(abs.Type == _prgRomType && abs.Address >= 0 && (uint32_t)abs.Address < _size) {
		romOffset = (uint32_t)abs.Address;
		return true;
	}
	return false;
}

void LightweightCdlRecorder::AddXref(uint32_t from, uint32_t to, PansyXrefType type)
{
	uint64_t key = ((uint64_t)(from + 1) << 32) | to;
	uint64_t hash = (key ^ ((uint64_t)type * 0xD6E8FEB86659FD93ull)) * 0x9E3779B97F4A7C15ull;
	uint32_t recentSlot = (uint32_t)(hash >> 52) & (RecentSize - 1);
	if(_recentXrefs[recentSlot] == key && _recentTypes[recentSlot] == (uint8_t)type) {
		return;
	}
	_recentXrefs[recentSlot] = key;
	_recentTypes[recentSlot] = (uint8_t)type;

	uint32_t mask = XrefCapacity - 1;
	uint32_t slot = (uint32_t)(hash >> 40) & mask;

	while(std::atomic_ref<uint64_t>(_xrefKeys[slot]).load(std::memory_order_relaxed) != 0) {
		if(std::atomic_ref<uint64_t>(_xrefKeys[slot]).load(std::memory_order_relaxed) == key && _xrefTypes[slot] == (uint8_t)type) {
			return;
		}
		slot = (slot + 1) & mask;
	}

	uint32_t count = _xrefCount.load(std::memory_order_relaxed);
	if(count >= XrefMaxFill) {
		return;
	}

	_xrefTypes[slot] = (uint8_t)type;
	std::atomic_ref<uint64_t>(_xrefKeys[slot]).store(key, std::memory_order_release);
	_xrefSlots[count] = slot;
	_xrefCount.store(count + 1, std::memory_order_release);
}

void LightweightCdlRecorder::AddFlags(uint32_t offset, uint8_t flags)
{
	auto value = std::atomic_ref<uint8_t>(_cdl[offset]);
	value.store(value.load(std::memory_order_relaxed) | flags, std::memory_order_relaxed);
}

void LightweightCdlRecorder::RecordSnesCpuState(uint32_t addr)
{
	uint32_t pageIndex = addr >> SnesStatePageShift;
	if(pageIndex >= SnesStatePageCount) {
		return;
	}
	uint32_t* page = _snesStatePages[pageIndex].load(std::memory_order_relaxed);
	if(!page) {
		page = new uint32_t[SnesStatePageSize]();
		_snesStatePages[pageIndex].store(page, std::memory_order_release);
	}
	const SnesCpuState& state = _snesCpu->GetState();
	uint32_t packed = 0x80000000u | state.D | ((uint32_t)state.DBR << 16)
		| ((uint32_t)state.EmulationMode << 24) | ((uint32_t)(state.PS & 0x30) << 21);
	auto entry = std::atomic_ref<uint32_t>(page[addr & (SnesStatePageSize - 1)]);
	uint32_t previous = entry.load(std::memory_order_relaxed);
	if(previous != packed) {
		entry.store(packed, std::memory_order_relaxed);
		uint64_t key = ((uint64_t)addr << 32) | packed;
		if(_snesStates.insert(key).second) {
			uint32_t count = _snesStateCount.load(std::memory_order_relaxed);
			uint32_t slot = count % SnesStateBlockSize;
			if(count && slot == 0) {
				SnesStateBlock* next = new SnesStateBlock();
				_snesStateTail->Next.store(next, std::memory_order_release);
				_snesStateTail = next;
			}
			_snesStateTail->Addresses[slot] = addr;
			_snesStateTail->States[slot] = packed;
			_snesStateCount.store(count + 1, std::memory_order_release);
		}
	}
}

uint32_t LightweightCdlRecorder::NextCpuAddress(uint32_t addr)
{
	if(_cpuType == CpuType::Snes) {
		return (addr & 0xFF0000) | ((addr + 1) & 0xFFFF);
	}
	return (addr + 1) & 0xFFFF;
}

void LightweightCdlRecorder::RecordRead(CpuType cpuType, uint32_t addr, uint32_t value, MemoryOperationType opType)
{
	if(cpuType != _cpuType) {
		return;
	}

	switch(opType) {
		case MemoryOperationType::ExecOpCode: {
			uint32_t abs;
			if(!ResolveRom(addr, abs)) {
				_prevValid = false;
				return;
			}
			if(_snesCpu) {
				RecordSnesCpuState(addr);
			}

			uint8_t flags = (uint8_t)CdlFlags::Code | PansyCdlFlags::Opcode;

			//Operand fetches establish the sequential address, including short taken branches.
			if(_prevValid && _prevClass && addr != _nextCpuAddr) {
				PansyXrefType type = (PansyXrefType)_prevClass;
				AddXref(_prevAbs, abs, type);
				flags |= type == PansyXrefType::Jsr ? (uint8_t)CdlFlags::SubEntryPoint : (uint8_t)CdlFlags::JumpTarget;
			}

			AddFlags(abs, flags);
			_prevValid = true;
			_nextCpuAddr = NextCpuAddress(addr);
			_prevAbs = abs;
			_prevClass = _opClass[value & 0xFF];
			break;
		}

		case MemoryOperationType::ExecOperand: {
			if(_prevValid) {
				_nextCpuAddr = NextCpuAddress(addr);
			}
			uint32_t abs;
			if(ResolveRom(addr, abs)) {
				AddFlags(abs, (uint8_t)CdlFlags::Code);
			}
			break;
		}

		case MemoryOperationType::Read: {
			uint32_t abs;
			if(ResolveRom(addr, abs)) {
				AddFlags(abs, (uint8_t)CdlFlags::Data | PansyCdlFlags::Read);
				if(_prevValid) {
					AddXref(_prevAbs, abs, PansyXrefType::Read);
				}
			}
			break;
		}

		default:
			break;
	}
}

void LightweightCdlRecorder::RecordWrite(CpuType cpuType, uint32_t addr, MemoryOperationType opType)
{
	if(cpuType == _cpuType && opType == MemoryOperationType::Write && _prevValid) {
		AddXref(_prevAbs, addr, PansyXrefType::Write);
	}
}

uint32_t LightweightCdlRecorder::CopyData(uint8_t* dest, uint32_t maxLength)
{
	uint32_t len = std::min(maxLength, _size);
	for(uint32_t i = 0; i < len; i++) {
		dest[i] = std::atomic_ref<uint8_t>(_cdl[i]).load(std::memory_order_relaxed);
	}
	return len;
}

uint32_t LightweightCdlRecorder::CopyXrefs(uint32_t* fromTo, uint8_t* types, uint32_t maxCount)
{
	uint32_t count = std::min(maxCount, _xrefCount.load(std::memory_order_acquire));
	for(uint32_t i = 0; i < count; i++) {
		uint32_t slot = _xrefSlots[i];
		uint64_t key = std::atomic_ref<uint64_t>(_xrefKeys[slot]).load(std::memory_order_relaxed);
		fromTo[i * 2] = (uint32_t)(key >> 32) - 1;
		fromTo[i * 2 + 1] = (uint32_t)key;
		types[i] = _xrefTypes[slot];
	}
	return count;
}

uint32_t LightweightCdlRecorder::CopySnesStates(uint32_t* addresses, uint32_t* states, uint32_t maxCount)
{
	uint32_t count = std::min(maxCount, _snesStateCount.load(std::memory_order_acquire));
	SnesStateBlock* block = _snesStateHead;
	for(uint32_t i = 0; i < count; i++) {
		uint32_t slot = i % SnesStateBlockSize;
		if(i && slot == 0) {
			block = block->Next.load(std::memory_order_acquire);
		}
		addresses[i] = block->Addresses[slot];
		states[i] = block->States[slot];
	}
	return count;
}
