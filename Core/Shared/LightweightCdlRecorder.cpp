#include "pch.h"
#include "Core/Shared/LightweightCdlRecorder.h"
#include "Core/Shared/Interfaces/IConsole.h"
#include "Core/Shared/MemoryOperationType.h"
#include "Core/Debugger/DebugUtilities.h"

LightweightCdlRecorder::LightweightCdlRecorder(IConsole* console, CpuType cpuType, MemoryType prgRomType, uint32_t prgRomSize)
{
	_console = console;
	_cpuType = cpuType;
	_cpuMemType = DebugUtilities::GetCpuMemoryType(cpuType);
	_prgRomType = prgRomType;
	_size = prgRomSize;
	_cdl.resize(prgRomSize);
	_xrefKeys.resize(XrefCapacity);
	_xrefTypes.resize(XrefCapacity);
	BuildOpcodeTable();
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
			_maxInstrLength = 3;
			set({ 0x20 }, 1);
			set({ 0x4C, 0x6C }, 2);
			setMasked(0x1F, 0x10, 3);
			break;

		case CpuType::Snes:
			_maxInstrLength = 4;
			set({ 0x20, 0xFC, 0x22 }, 1);
			set({ 0x4C, 0x5C, 0x6C, 0x7C, 0xDC }, 2);
			setMasked(0x1F, 0x10, 3);
			set({ 0x80, 0x82 }, 3);
			break;

		case CpuType::Pce:
			_maxInstrLength = 7;
			set({ 0x20, 0x44 }, 1);
			set({ 0x4C, 0x6C, 0x7C }, 2);
			setMasked(0x1F, 0x10, 3);
			set({ 0x80 }, 3);
			break;

		case CpuType::Gameboy:
			_maxInstrLength = 3;
			set({ 0xCD, 0xC4, 0xCC, 0xD4, 0xDC }, 1);
			setMasked(0xC7, 0xC7, 1);
			set({ 0xC3, 0xC2, 0xCA, 0xD2, 0xDA, 0xE9 }, 2);
			set({ 0x18, 0x20, 0x28, 0x30, 0x38 }, 3);
			break;

		case CpuType::Sms:
			_maxInstrLength = 4;
			set({ 0xCD }, 1);
			setMasked(0xC7, 0xC4, 1);
			setMasked(0xC7, 0xC7, 1);
			set({ 0xC3, 0xE9 }, 2);
			setMasked(0xC7, 0xC2, 2);
			set({ 0x18, 0x20, 0x28, 0x30, 0x38, 0x10 }, 3);
			break;

		default:
			//GBA/WS: control flow can't be classified from a single opcode byte, only data cross-refs are recorded
			_maxInstrLength = 0;
			break;
	}
}

bool LightweightCdlRecorder::ResolveRom(uint32_t addr, uint32_t& romOffset)
{
	//The mapping is resolved on every access (no cache) so bank switching is always handled correctly
	AddressInfo rel = { (int32_t)addr, _cpuMemType };
	AddressInfo abs = _console->GetAbsoluteAddress(rel);
	if(abs.Type == _prgRomType && abs.Address >= 0 && (uint32_t)abs.Address < _size) {
		romOffset = (uint32_t)abs.Address;
		return true;
	}
	return false;
}

void LightweightCdlRecorder::AddXref(uint32_t from, uint32_t to, PansyXrefType type)
{
	uint64_t key = ((uint64_t)(from + 1) << 32) | to;
	uint64_t hash = key * 0x9E3779B97F4A7C15ull;
	uint32_t recentSlot = (uint32_t)(hash >> 52) & (RecentSize - 1);
	if(_recentXrefs[recentSlot] == key) {
		return;
	}
	_recentXrefs[recentSlot] = key;

	uint32_t mask = XrefCapacity - 1;
	uint32_t slot = (uint32_t)(hash >> 40) & mask;

	while(_xrefKeys[slot] != 0) {
		if(_xrefKeys[slot] == key) {
			return;
		}
		slot = (slot + 1) & mask;
	}

	if(_xrefCount >= XrefMaxFill) {
		return;
	}

	_xrefTypes[slot] = (uint8_t)type;
	_xrefKeys[slot] = key;
	_xrefCount++;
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

			uint8_t flags = (uint8_t)CdlFlags::Code | PansyCdlFlags::Opcode;

			//A jump/call/branch followed by an opcode fetch outside the instruction's own bytes is a taken transfer
			if(_prevValid && _prevClass && (addr <= _prevCpuAddr || addr > _prevCpuAddr + _maxInstrLength)) {
				PansyXrefType type = (PansyXrefType)_prevClass;
				AddXref(_prevAbs, abs, type);
				flags |= type == PansyXrefType::Jsr ? (uint8_t)CdlFlags::SubEntryPoint : (uint8_t)CdlFlags::JumpTarget;
			}

			_cdl[abs] |= flags;
			_prevValid = true;
			_prevCpuAddr = addr;
			_prevAbs = abs;
			_prevClass = _opClass[value & 0xFF];
			break;
		}

		case MemoryOperationType::ExecOperand: {
			uint32_t abs;
			if(ResolveRom(addr, abs)) {
				_cdl[abs] |= (uint8_t)CdlFlags::Code;
			}
			break;
		}

		case MemoryOperationType::Read: {
			uint32_t abs;
			if(ResolveRom(addr, abs)) {
				_cdl[abs] |= (uint8_t)CdlFlags::Data;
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
	memcpy(dest, _cdl.data(), len);
	return len;
}

uint32_t LightweightCdlRecorder::CopyXrefs(uint32_t* fromTo, uint8_t* types, uint32_t maxCount)
{
	uint32_t count = 0;
	for(uint32_t i = 0; i < XrefCapacity && count < maxCount; i++) {
		uint64_t key = _xrefKeys[i];
		if(key != 0) {
			fromTo[count * 2] = (uint32_t)(key >> 32) - 1;
			fromTo[count * 2 + 1] = (uint32_t)key;
			types[count] = _xrefTypes[i];
			count++;
		}
	}
	return count;
}

void LightweightCdlRecorder::Reset()
{
	std::fill(_cdl.begin(), _cdl.end(), 0);
	std::fill(_xrefKeys.begin(), _xrefKeys.end(), 0);
	std::fill(std::begin(_recentXrefs), std::end(_recentXrefs), 0);
	_xrefCount = 0;
	_prevValid = false;
}
