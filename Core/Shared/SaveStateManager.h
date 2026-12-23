#pragma once
#include "pch.h"
#include <ctime>
#include <filesystem>

class Emulator;
struct RenderedFrame;

//Which feature created a save; encoded in its filename or quick-slot directory
enum class SaveStateOrigin
{
	Manual,
	Auto,
	RecentPlay,
	Slot1,
	Slot2
};

struct SaveStateInfo
{
	string filepath;
	string romName;
	time_t timestamp; //Local time of the save, parsed from the filename
	uint32_t fileSize;
	SaveStateOrigin origin = SaveStateOrigin::Manual;
	std::filesystem::file_time_type lastWriteTime;
	bool hasLastWriteTime = false;
};

class SaveStateManager
{
private:
	static constexpr uint32_t MaxIndex = 10;
	static constexpr int QuickSaveSlot = 1; //Slot used by the primary quick save/load shortcuts
	static constexpr uint32_t MaxAutoSaves = 20; //Oldest saves of each origin are deleted beyond these counts
	static constexpr uint32_t MaxRecentPlaySaves = 5;
	static constexpr uint32_t MaxQuickSlotSaves = 10;

	atomic<uint32_t> _lastIndex;
	Emulator* _emu;

	string GetStateFilepath(int stateIndex);
	string GetTimestampedFilepath(const char* prefix = "", const string& folder = "");
	string GetQuickSlotDirectory(int stateIndex);
	string GetOriginDirectory(SaveStateOrigin origin, bool create);
	static void AddStatesFromFolder(vector<SaveStateInfo>& result, const string& directory, const string& romName, SaveStateOrigin origin);
	static void MoveLegacyOriginFiles(const string& directory);
	vector<SaveStateInfo> GetOriginStateList(SaveStateOrigin origin);
	void PruneOrigin(SaveStateOrigin origin);
	static time_t ParseTimestampFromFilename(const string& filename);
	void SaveVideoData(ostream& stream);
	bool GetVideoData(vector<uint8_t>& out, RenderedFrame& frame, istream& stream);

	void WriteValue(ostream& stream, uint32_t value);
	uint32_t ReadValue(istream& stream);

public:
	static constexpr uint32_t FileFormatVersion = 4;
	static constexpr uint32_t MinimumSupportedVersion = 3;
	static constexpr uint32_t AutoSaveStateIndex = 11;

	SaveStateManager(Emulator* emu);
	string GetRomSaveStateDirectory();

	void SaveState();
	bool LoadState();

	void GetSaveStateHeader(ostream & stream);

	void SaveState(ostream &stream);
	bool SaveState(string filepath, bool showSuccessMessage = true);
	void SaveState(int stateIndex, bool displayMessage = true);
	bool LoadState(istream &stream);
	bool LoadState(string filepath, bool showSuccessMessage = true);
	bool LoadState(int stateIndex);

	void SaveRecentGame(string romName, string romPath, string patchPath);
	void LoadRecentGame(string filename, bool resetGame);

	int32_t GetSaveStatePreview(string saveStatePath, uint8_t* pngData, uint32_t maxSize);

	void SelectSaveSlot(int slotIndex);
	void MoveToNextSlot();
	void MoveToPreviousSlot();

	//Timestamped (unlimited) saves, stored under {SaveStates}/{RomName}/Manual.
	string SaveTimestampedState();
	string SaveOriginState(SaveStateOrigin origin);
	static const char* GetOriginPrefix(SaveStateOrigin origin);
	static SaveStateOrigin GetOrigin(const string& filepath);
	vector<SaveStateInfo> GetSaveStateList();
	static vector<SaveStateInfo> GetSaveStateListForDirectory(const string& directory);
	bool DeleteSaveState(const string& filepath);
	uint32_t GetSaveStateCount();
};