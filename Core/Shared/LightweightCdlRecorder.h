#pragma once
#include "pch.h"
#include "Core/Debugger/DebugTypes.h"
#include "Core/Shared/CpuType.h"
#include "Core/Shared/MemoryType.h"

class IConsole;
class BaseMapper;
class SnesCpu;
class SnesMemoryManager;
enum class MemoryOperationType;

enum class PansyXrefType : uint8_t
{
	Jsr = 1,
	Jmp = 2,
	Branch = 3,
	Read = 4,
	Write = 5
};

//Pansy CODE_DATA_MAP bits that go beyond CdlFlags (Code=1, Data=2, JumpTarget=4, SubEntryPoint=8)
namespace PansyCdlFlags
{
	constexpr uint8_t Opcode = 0x10;
	constexpr uint8_t Read = 0x40;
}

//Records the data needed for a Pansy export for the main CPU without requiring the debugger:
//  - code/data/opcode/jump-target/sub-entry flags for every PRG ROM byte
//  - cross references (jsr/jmp/branch, ROM reads, memory writes)
//  - SNES CPU state at executed ROM opcode addresses
//Only active when explicitly started: when inactive the Emulator hooks cost a single null check.
//All Record* methods run on the emulation thread only; snapshots may be slightly stale.
//ROM addresses are PRG ROM offsets except SNES CPU states. Write cross-refs use CPU addresses.
class LightweightCdlRecorder
{
private:
	static constexpr uint32_t XrefCapacity = 1 << 20;
	static constexpr uint32_t XrefMaxFill = XrefCapacity / 2;
	static constexpr uint32_t SnesStatePageShift = 10;
	static constexpr uint32_t SnesStatePageSize = 1 << SnesStatePageShift;
	static constexpr uint32_t SnesStatePageCount = 1 << (24 - SnesStatePageShift);
	static constexpr uint32_t SnesStateBlockSize = 1024;
	struct SnesStateBlock {
		uint32_t Addresses[SnesStateBlockSize];
		uint32_t States[SnesStateBlockSize];
		atomic<SnesStateBlock*> Next = nullptr;
	};

	IConsole* _console;
	BaseMapper* _nesMapper = nullptr;
	SnesCpu* _snesCpu = nullptr;
	SnesMemoryManager* _snesMemory = nullptr;
	CpuType _cpuType;
	MemoryType _cpuMemType;
	MemoryType _prgRomType;
	uint32_t _size;
	vector<uint8_t> _cdl;
	unique_ptr<atomic<uint32_t*>[]> _snesStatePages;
	unordered_set<uint64_t> _snesStates;
	SnesStateBlock* _snesStateHead = nullptr;
	SnesStateBlock* _snesStateTail = nullptr;
	atomic<uint32_t> _snesStateCount = 0;

	//Opcode class table (0 = none, 1 = jsr/call, 2 = jmp, 3 = branch), indexed by opcode byte
	uint8_t _opClass[256] = {};
	bool _prevValid = false;
	uint32_t _nextCpuAddr = 0;
	uint32_t _prevAbs = 0;
	uint8_t _prevClass = 0;

	//Open-addressing hash set of edges (key = ((from + 1) << 32) | to), 0 = empty slot
	vector<uint64_t> _xrefKeys;
	vector<uint8_t> _xrefTypes;
	vector<uint32_t> _xrefSlots;
	atomic<uint32_t> _xrefCount = 0;

	//Small direct-mapped filter in front of the hash set: hot loops repeat the same edges thousands of times
	static constexpr uint32_t RecentSize = 4096;
	uint64_t _recentXrefs[RecentSize] = {};
	uint8_t _recentTypes[RecentSize] = {};

	void BuildOpcodeTable();
	void AddXref(uint32_t from, uint32_t to, PansyXrefType type);
	bool ResolveRom(uint32_t addr, uint32_t& romOffset);
	void AddFlags(uint32_t offset, uint8_t flags);
	void RecordSnesCpuState(uint32_t addr);
	uint32_t NextCpuAddress(uint32_t addr);

public:
	LightweightCdlRecorder(IConsole* console, CpuType cpuType, MemoryType prgRomType, uint32_t prgRomSize);
	~LightweightCdlRecorder();

	CpuType GetCpuType() { return _cpuType; }
	uint32_t GetSize() { return _size; }
	void SetConsole(IConsole* console);

	void RecordRead(CpuType cpuType, uint32_t addr, uint32_t value, MemoryOperationType opType);
	void RecordWrite(CpuType cpuType, uint32_t addr, MemoryOperationType opType);

	uint32_t CopyData(uint8_t* dest, uint32_t maxLength);
	uint32_t GetXrefCount() { return _xrefCount.load(std::memory_order_relaxed); }
	uint32_t CopyXrefs(uint32_t* fromTo, uint8_t* types, uint32_t maxCount);
	uint32_t GetSnesStateCount() { return _snesStateCount.load(std::memory_order_acquire); }
	uint32_t CopySnesStates(uint32_t* addresses, uint32_t* states, uint32_t maxCount);
};
