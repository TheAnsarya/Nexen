#include "pch.h"
#include <ctime>
#include <filesystem>
#include "Utilities/FolderUtilities.h"
#include "Utilities/ZipWriter.h"
#include "Utilities/ZipReader.h"
#include "Utilities/PNGHelper.h"
#include "Shared/SaveStateManager.h"
#include "Shared/MessageManager.h"
#include "Shared/Emulator.h"
#include "Shared/EmuSettings.h"
#include "Shared/Movies/MovieManager.h"
#include "Shared/RenderedFrame.h"
#include "Shared/EventType.h"
#include "Debugger/Debugger.h"
#include "Netplay/GameClient.h"
#include "Shared/Video/VideoDecoder.h"
#include "Shared/Video/VideoRenderer.h"
#include "Shared/Video/BaseVideoFilter.h"

SaveStateManager::SaveStateManager(Emulator* emu)
{
	_emu = emu;
	_lastIndex = 1;
}

string SaveStateManager::GetStateFilepath(int stateIndex)
{
	string romFile = _emu->GetRomInfo().RomFile.GetFileName();
	string folder = FolderUtilities::GetSaveStateFolder();
	string filename = FolderUtilities::GetFilename(romFile, false) + "_" + std::to_string(stateIndex) + ".nexen-save";
	return FolderUtilities::CombinePath(folder, filename);
}

void SaveStateManager::SelectSaveSlot(int slotIndex)
{
	_lastIndex = slotIndex;
	MessageManager::DisplayMessage("SaveStates", "SaveStateSlotSelected", std::to_string(_lastIndex));
}

void SaveStateManager::MoveToNextSlot()
{
	_lastIndex = (_lastIndex % MaxIndex) + 1;
	MessageManager::DisplayMessage("SaveStates", "SaveStateSlotSelected", std::to_string(_lastIndex));
}

void SaveStateManager::MoveToPreviousSlot()
{
	_lastIndex = (_lastIndex == 1 ? SaveStateManager::MaxIndex : (_lastIndex - 1));
	MessageManager::DisplayMessage("SaveStates", "SaveStateSlotSelected", std::to_string(_lastIndex));
}

void SaveStateManager::SaveState()
{
	SaveState(QuickSaveSlot);
}

bool SaveStateManager::LoadState()
{
	return LoadState(QuickSaveSlot);
}

void SaveStateManager::GetSaveStateHeader(ostream &stream)
{
	uint32_t emuVersion = _emu->GetSettings()->GetVersion();
	uint32_t formatVersion = SaveStateManager::FileFormatVersion;
	stream.write("MSS", 3);
	WriteValue(stream, emuVersion);
	WriteValue(stream, formatVersion);

	WriteValue(stream, (uint32_t)_emu->GetConsoleType());

	SaveVideoData(stream);

	RomInfo romInfo = _emu->GetRomInfo();
	string romName = FolderUtilities::GetFilename(romInfo.RomFile.GetFileName(), true);
	WriteValue(stream, (uint32_t)romName.size());
	stream.write(romName.c_str(), romName.size());
}

void SaveStateManager::SaveState(ostream &stream)
{
	GetSaveStateHeader(stream);
	_emu->Serialize(stream, false);
}

bool SaveStateManager::SaveState(string filepath, bool showSuccessMessage)
{
	ofstream file(filepath, ios::out | ios::binary);

	if(file) {
		{
			auto lock = _emu->AcquireLock();
			SaveState(file);
			file.flush();
			if(!file) {
				return false;
			}
			_emu->ProcessEvent(EventType::StateSaved);
		}
		file.close();
		if(!file) {
			return false;
		}

		if(showSuccessMessage) {
			MessageManager::DisplayMessage("SaveStates", "SaveStateSavedFile", filepath);
		}
		return true;
	}
	return false;
}

void SaveStateManager::SaveState(int stateIndex, bool displayMessage)
{
	string filepath = stateIndex == 1 || stateIndex == 2
		? GetTimestampedFilepath("", GetQuickSlotDirectory(stateIndex))
		: GetStateFilepath(stateIndex);
	if(SaveState(filepath, false)) {
		if(stateIndex == 1 || stateIndex == 2) {
			SaveStateOrigin origin = stateIndex == 1 ? SaveStateOrigin::Slot1 : SaveStateOrigin::Slot2;
			uint32_t count = 0;
			for(const SaveStateInfo& info : GetOriginStateList(origin)) {
				if(++count > MaxQuickSlotSaves && !DeleteSaveState(info.filepath)) {
					MessageManager::DisplayMessage("Error", "UnexpectedError", "Could not delete old save state: " + info.filepath);
				}
			}
		}
		if(displayMessage) {
			MessageManager::DisplayMessage("SaveStates", "SaveStateSaved", std::to_string(stateIndex));
		}
	} else {
		if(stateIndex == 1 || stateIndex == 2) {
			std::error_code ec;
			std::filesystem::remove(std::filesystem::u8path(filepath), ec);
		}
		MessageManager::DisplayMessage("Error", "UnexpectedError", "Could not save state: " + filepath);
	}
}

void SaveStateManager::SaveVideoData(ostream& stream)
{
	PpuFrameInfo frame = _emu->GetPpuFrame();
	WriteValue(stream, frame.FrameBufferSize);
	WriteValue(stream, frame.Width);
	WriteValue(stream, frame.Height);
	WriteValue(stream, (uint32_t)(_emu->GetVideoDecoder()->GetLastFrameScale() * 100));

	unsigned long compressedSize = compressBound(frame.FrameBufferSize);
	vector<uint8_t> compressedData(compressedSize, 0);
	compress2(compressedData.data(), &compressedSize, (const unsigned char*)frame.FrameBuffer, frame.FrameBufferSize, MZ_DEFAULT_LEVEL);

	WriteValue(stream, (uint32_t)compressedSize);
	stream.write((char*)compressedData.data(), (uint32_t)compressedSize);
}

bool SaveStateManager::GetVideoData(vector<uint8_t>& out, RenderedFrame& frame, istream& stream)
{
	uint32_t frameBufferSize = ReadValue(stream);
	frame.Width = ReadValue(stream);
	frame.Height = ReadValue(stream);
	frame.Scale = ReadValue(stream) / 100.0;

	uint32_t compressedSize = ReadValue(stream);
	if(compressedSize > 1024 * 1024 * 2) {
		//Data is larger than 2mb, this is probably invalid
		return false;
	}

	vector<uint8_t> compressedData(compressedSize, 0);
	stream.read((char*)compressedData.data(), compressedSize);

	out = vector<uint8_t>(frameBufferSize, 0);
	unsigned long decompSize = frameBufferSize;
	if(uncompress(out.data(), &decompSize, compressedData.data(), (unsigned long)compressedData.size()) == MZ_OK) {
		return true;
	}
	return false;
}

bool SaveStateManager::LoadState(istream &stream)
{
	if(!_emu->IsRunning()) {
		//Can't load a state if no game is running
		return false;
	} else if(_emu->GetGameClient()->Connected()) {
		MessageManager::DisplayMessage("Netplay", "NetplayNotAllowed");
		return false;
	}

	char header[3];
	stream.read(header, 3);
	if(memcmp(header, "MSS", 3) == 0) {
		uint32_t emuVersion = ReadValue(stream);
		if(emuVersion > _emu->GetSettings()->GetVersion()) {
			MessageManager::DisplayMessage("SaveStates", "SaveStateNewerVersion");
			return false;
		}

		uint32_t fileFormatVersion = ReadValue(stream);
		if(fileFormatVersion < SaveStateManager::MinimumSupportedVersion) {
			MessageManager::DisplayMessage("SaveStates", "SaveStateIncompatibleVersion");
			return false;
		}
		
		if(fileFormatVersion <= 3) {
			//Skip over old SHA1 field
			stream.seekg(40, ios::cur);
		}

		ConsoleType stateConsoleType = (ConsoleType)ReadValue(stream);

		RenderedFrame frame;
		vector<uint8_t> frameData;
		if(GetVideoData(frameData, frame, stream)) {
			frame.FrameBuffer = frameData.data();
		} else {
			MessageManager::DisplayMessage("SaveStates", "SaveStateInvalidFile");
			return false;
		}

		uint32_t nameLength = ReadValue(stream);
			
		vector<char> nameBuffer(nameLength);
		stream.read(nameBuffer.data(), nameBuffer.size());
		string romName(nameBuffer.data(), nameLength);

		DeserializeResult result = _emu->Deserialize(stream, fileFormatVersion, false, stateConsoleType);

		if(result == DeserializeResult::Success) {
			//Stop any movie that might have been playing/recording if a state is loaded
			//(Note: Loading a state is disabled in the UI while a movie is playing/recording)
			_emu->GetMovieManager()->Stop();

			if(_emu->IsPaused() && !_emu->GetVideoRenderer()->IsRecording()) {
				//Only send the saved frame if the emulation is paused and no avi recording is in progress
				//Otherwise the avi recorder will receive an extra frame that has no sound, which will
				//create a video vs audio desync in the avi file.
				_emu->GetVideoDecoder()->UpdateFrame(frame, true, false);
			}
			return true;
		} else if(result == DeserializeResult::SpecificError) {
			return false;
		}
	}

	MessageManager::DisplayMessage("SaveStates", "SaveStateInvalidFile");
	return false;
}

bool SaveStateManager::LoadState(string filepath, bool showSuccessMessage)
{
	ifstream file(filepath, ios::in | ios::binary);
	bool result = false;

	if(file.good()) {
		{
			auto lock = _emu->AcquireLock();
			result = LoadState(file);
			if(result) {
				_emu->ProcessEvent(EventType::StateLoaded);
			}
		}
		file.close();

		if(result) {
			if(showSuccessMessage) {
				MessageManager::DisplayMessage("SaveStates", "SaveStateLoadedFile", filepath);
			}
		}
	} else {
		MessageManager::DisplayMessage("SaveStates", "SaveStateEmpty");
	}

	return result;
}

bool SaveStateManager::LoadState(int stateIndex)
{
	string filepath = GetStateFilepath(stateIndex);
	if(!std::filesystem::exists(std::filesystem::u8path(filepath))) {
		string legacyPath = filepath.substr(0, filepath.size() - strlen(".nexen-save")) + ".mss";
		if(std::filesystem::exists(std::filesystem::u8path(legacyPath))) {
			filepath = legacyPath;
		}
	}
	if(stateIndex == 1 || stateIndex == 2) {
		SaveStateOrigin origin = stateIndex == 1 ? SaveStateOrigin::Slot1 : SaveStateOrigin::Slot2;
		vector<SaveStateInfo> states = GetOriginStateList(origin);
		if(!states.empty()) {
			filepath = states.front().filepath;
		}
	}
	if(LoadState(filepath, false)) {
		MessageManager::DisplayMessage("SaveStates", "SaveStateLoaded", std::to_string(stateIndex));
		return true;
	}
	return false;
}

void SaveStateManager::SaveRecentGame(string romName, string romPath, string patchPath)
{
	if(_emu->GetSettings()->CheckFlag(EmulationFlags::ConsoleMode) || _emu->GetSettings()->CheckFlag(EmulationFlags::TestMode)) {
		//Skip saving the recent game file when running in testrunner/CLI console mode
		return;
	}

	string filename = FolderUtilities::GetFilename(_emu->GetRomInfo().RomFile.GetFileName(), false) + ".rgd";
	ZipWriter writer;
	writer.Initialize(FolderUtilities::CombinePath(FolderUtilities::GetRecentGamesFolder(), filename));

	std::stringstream pngStream;
	_emu->GetVideoDecoder()->TakeScreenshot(pngStream);
	writer.AddFile(pngStream, "Screenshot.png");

	std::stringstream stateStream;
	SaveStateManager::SaveState(stateStream);
	writer.AddFile(stateStream, "Savestate.mss");

	std::stringstream romInfoStream;
	romInfoStream << romName << std::endl;
	romInfoStream << romPath << std::endl;
	romInfoStream << patchPath << std::endl;

	FrameInfo baseFrameSize = _emu->GetVideoDecoder()->GetBaseFrameInfo(true);
	double aspectRatio = _emu->GetSettings()->GetAspectRatio(_emu->GetRegion(), baseFrameSize);
	if(aspectRatio > 0) {
		romInfoStream << "aspectratio=" << aspectRatio << std::endl;
	}

	writer.AddFile(romInfoStream, "RomInfo.txt");
	writer.Save();
}

void SaveStateManager::LoadRecentGame(string filename, bool resetGame)
{
	VirtualFile file(filename);
	if(!file.IsValid()) {
		MessageManager::DisplayMessage("Error", "CouldNotLoadFile", file.GetFileName());
		return;
	}

	ZipReader reader;
	reader.LoadArchive(filename);

	stringstream romInfoStream, stateStream;
	reader.GetStream("RomInfo.txt", romInfoStream);
	reader.GetStream("Savestate.mss", stateStream);

	string romName, romPath, patchPath;
	std::getline(romInfoStream, romName);
	std::getline(romInfoStream, romPath);
	std::getline(romInfoStream, patchPath);

	try {
		if(_emu->LoadRom(romPath, patchPath)) {
			if(!resetGame) {
				auto lock = _emu->AcquireLock();
				SaveStateManager::LoadState(stateStream);
			}
		}
	} catch(std::exception&) { 
		_emu->Stop(true);
	}
}

int32_t SaveStateManager::GetSaveStatePreview(string saveStatePath, uint8_t* pngData, uint32_t maxSize)
{
	ifstream stream(saveStatePath, ios::binary);

	if(!stream) {
		return -1;
	}

	char header[3];
	stream.read(header, 3);
	if(memcmp(header, "MSS", 3) == 0) {
		uint32_t emuVersion = ReadValue(stream);
		if(emuVersion > _emu->GetSettings()->GetVersion() || emuVersion <= 0x10000) {
			//Prevent loading files created with a newer version of Nexen or with Nexen 0.9.x or lower.
			return -1;
		}

		uint32_t fileFormatVersion = ReadValue(stream);
		if(fileFormatVersion < SaveStateManager::MinimumSupportedVersion) {
			return -1;
		}

		//Skip console type field
		stream.seekg(4, ios::cur);

		vector<uint8_t> frameData;
		RenderedFrame frame;
		if(GetVideoData(frameData, frame, stream)) {
			FrameInfo baseFrameInfo;
			baseFrameInfo.Width = frame.Width;
			baseFrameInfo.Height = frame.Height;
			
			unique_ptr<BaseVideoFilter> filter(_emu->GetVideoFilter(true));
			filter->SetBaseFrameInfo(baseFrameInfo);
			FrameInfo frameInfo = filter->SendFrame((uint16_t*)frameData.data(), 0, 0, nullptr);

			std::stringstream pngStream;
			PNGHelper::WritePNG(pngStream, filter->GetOutputBuffer(), frameInfo.Width, frameInfo.Height);

			string data = pngStream.str();
			if(data.size() > maxSize) {
				return (int32_t)data.size();
			}
			memcpy(pngData, data.c_str(), data.size());

			return (int32_t)data.size();
		}
	}
	return -1;
}

string SaveStateManager::GetRomSaveStateDirectory()
{
	string romName = FolderUtilities::GetFilename(_emu->GetRomInfo().RomFile.GetFileName(), false);
	string folder = FolderUtilities::CombinePath(FolderUtilities::GetSaveStateFolder(), romName);
	FolderUtilities::CreateFolder(folder);
	return folder;
}

string SaveStateManager::GetQuickSlotDirectory(int stateIndex)
{
	string folder = FolderUtilities::CombinePath(GetRomSaveStateDirectory(), "Slot" + std::to_string(stateIndex));
	FolderUtilities::CreateFolder(folder);
	return folder;
}

string SaveStateManager::GetOriginDirectory(SaveStateOrigin origin, bool create)
{
	const char* name = "Manual";
	switch(origin) {
		case SaveStateOrigin::Auto: name = "Auto"; break;
		case SaveStateOrigin::RecentPlay: name = "RecentPlay"; break;
		case SaveStateOrigin::Slot1: name = "Slot1"; break;
		case SaveStateOrigin::Slot2: name = "Slot2"; break;
		default: break;
	}
	string folder = FolderUtilities::CombinePath(GetRomSaveStateDirectory(), name);
	if(create) {
		FolderUtilities::CreateFolder(folder);
	}
	return folder;
}

string SaveStateManager::GetTimestampedFilepath(const char* prefix, const string& directory)
{
	time_t now = std::time(nullptr);
	tm localTime = {};
#ifdef _WIN32
	localtime_s(&localTime, &now);
#else
	localtime_r(&now, &localTime);
#endif

	char buffer[32];
	std::strftime(buffer, sizeof(buffer), "%Y-%m-%d_%H-%M-%S", &localTime);

	string folder = directory.empty() ? GetRomSaveStateDirectory() : directory;
	string base = string(prefix) + buffer;
	uint64_t highest = 0;
	for(const string& file : FolderUtilities::GetFilesInFolder(folder, { ".nexen-save", ".mss" }, false)) {
		string name = FolderUtilities::GetFilename(file, false);
		if(name == base) {
			highest = std::max(highest, uint64_t(1));
		} else if(name.rfind(base + "_", 0) == 0) {
			string suffix = name.substr(base.size() + 1);
			if(!suffix.empty() && std::all_of(suffix.begin(), suffix.end(), [](char c) { return c >= '0' && c <= '9'; })) {
				highest = std::max(highest, (uint64_t)std::strtoull(suffix.c_str(), nullptr, 10));
			}
		}
	}
	if(highest > 0) {
		string suffix = std::to_string(highest + 1);
		if(suffix.size() < 2) {
			suffix.insert(0, 2 - suffix.size(), '0');
		}
		base += "_" + suffix;
	}
	return FolderUtilities::CombinePath(folder, base + ".nexen-save");
}

time_t SaveStateManager::ParseTimestampFromFilename(const string& filename)
{
	string name = FolderUtilities::GetFilename(filename, false);
	for(SaveStateOrigin origin : { SaveStateOrigin::Auto, SaveStateOrigin::RecentPlay }) {
		string prefix = GetOriginPrefix(origin);
		if(name.rfind(prefix, 0) == 0) {
			name = name.substr(prefix.size());
		}
	}

	tm t = {};
#if defined(_MSC_VER)
	if(sscanf_s(name.c_str(), "%4d-%2d-%2d_%2d-%2d-%2d", &t.tm_year, &t.tm_mon, &t.tm_mday, &t.tm_hour, &t.tm_min, &t.tm_sec) != 6) {
#else
	if(sscanf(name.c_str(), "%4d-%2d-%2d_%2d-%2d-%2d", &t.tm_year, &t.tm_mon, &t.tm_mday, &t.tm_hour, &t.tm_min, &t.tm_sec) != 6) {
#endif
		return 0;
	}

	t.tm_year -= 1900;
	t.tm_mon -= 1;
	t.tm_isdst = -1;
	return std::mktime(&t);
}

string SaveStateManager::SaveTimestampedState()
{
	string filepath = GetTimestampedFilepath("", GetOriginDirectory(SaveStateOrigin::Manual, true));
	if(SaveState(filepath, false)) {
		MessageManager::DisplayMessage("SaveStates", "SaveStateSavedFile", FolderUtilities::GetFilename(filepath, true));
		return filepath;
	}
	return "";
}

const char* SaveStateManager::GetOriginPrefix(SaveStateOrigin origin)
{
switch(origin) {
case SaveStateOrigin::Auto: return "auto_";
case SaveStateOrigin::RecentPlay: return "recent_";
default: return "";
}
}

SaveStateOrigin SaveStateManager::GetOrigin(const string& filepath)
{
string name = FolderUtilities::GetFilename(filepath, true);
for(SaveStateOrigin origin : { SaveStateOrigin::Auto, SaveStateOrigin::RecentPlay }) {
if(name.rfind(GetOriginPrefix(origin), 0) == 0) {
return origin;
}
}
return SaveStateOrigin::Manual;
}

string SaveStateManager::SaveOriginState(SaveStateOrigin origin)
{
string filepath = GetTimestampedFilepath(GetOriginPrefix(origin), GetOriginDirectory(origin, true));
if(SaveState(filepath, false)) {
PruneOrigin(origin);
return filepath;
}
return "";
}

void SaveStateManager::PruneOrigin(SaveStateOrigin origin)
{
if(origin == SaveStateOrigin::Manual) {
return;
}

uint32_t maxCount = origin == SaveStateOrigin::Auto ? MaxAutoSaves : MaxRecentPlaySaves;
uint32_t count = 0;

//List is sorted newest first
for(SaveStateInfo& info : GetOriginStateList(origin)) {
if(++count > maxCount) {
DeleteSaveState(info.filepath);
}
}
}
void SaveStateManager::AddStatesFromFolder(vector<SaveStateInfo>& result, const string& directory, const string& romName, SaveStateOrigin origin)
{
	for(string& file : FolderUtilities::GetFilesInFolder(directory, { ".nexen-save", ".mss" }, false)) {
		SaveStateInfo info;
		info.filepath = file;
		info.romName = romName;
		info.timestamp = ParseTimestampFromFilename(file);
		info.origin = origin == SaveStateOrigin::Manual ? GetOrigin(file) : origin;

		std::error_code sizeError, timeError;
		info.fileSize = (uint32_t)std::filesystem::file_size(std::filesystem::u8path(file), sizeError);
		if(sizeError) {
			info.fileSize = 0;
		}
		info.lastWriteTime = std::filesystem::last_write_time(std::filesystem::u8path(file), timeError);
		info.hasLastWriteTime = !timeError;

		result.push_back(info);
	}
}

//Auto/recent saves used to be stored next to the manual saves, move them to their own folders
void SaveStateManager::MoveLegacyOriginFiles(const string& folder)
{
	for(const string& file : FolderUtilities::GetFilesInFolder(folder, { ".nexen-save", ".mss" }, false)) {
		SaveStateOrigin origin = GetOrigin(file);
		if(origin == SaveStateOrigin::Auto || origin == SaveStateOrigin::RecentPlay) {
			std::error_code ec;
			string destination = FolderUtilities::CombinePath(folder, origin == SaveStateOrigin::Auto ? "Auto" : "RecentPlay");
			FolderUtilities::CreateFolder(destination);
			string target = FolderUtilities::CombinePath(destination, FolderUtilities::GetFilename(file, true));
			std::filesystem::rename(std::filesystem::u8path(file), std::filesystem::u8path(target), ec);
		}
	}
}

static void SortNewestFirst(vector<SaveStateInfo>& result)
{
	std::sort(result.begin(), result.end(), [](const SaveStateInfo& a, const SaveStateInfo& b) {
		if(a.hasLastWriteTime != b.hasLastWriteTime) {
			return a.hasLastWriteTime;
		}
		if(a.hasLastWriteTime && a.lastWriteTime != b.lastWriteTime) {
			return a.lastWriteTime > b.lastWriteTime;
		}
		if(a.timestamp != b.timestamp) {
			return a.timestamp > b.timestamp;
		}
		return a.filepath > b.filepath;
	});
}

//Only reads the folder for a single origin, which keeps quick slot and auto save operations fast
vector<SaveStateInfo> SaveStateManager::GetOriginStateList(SaveStateOrigin origin)
{
	vector<SaveStateInfo> result;
	string romName = FolderUtilities::GetFilename(_emu->GetRomInfo().RomFile.GetFileName(), false);
	AddStatesFromFolder(result, GetOriginDirectory(origin, false), romName, origin);
	SortNewestFirst(result);
	return result;
}

vector<SaveStateInfo> SaveStateManager::GetSaveStateList()
{
	return GetSaveStateListForDirectory(GetRomSaveStateDirectory());
}

vector<SaveStateInfo> SaveStateManager::GetSaveStateListForDirectory(const string& directory)
{
	vector<SaveStateInfo> result;
	MoveLegacyOriginFiles(directory);
	string romName = FolderUtilities::GetFilename(directory, true);

	//Saves in the root folder are numbered/legacy manual saves
	AddStatesFromFolder(result, directory, romName, SaveStateOrigin::Manual);
	for(const auto& item : { std::pair<SaveStateOrigin, const char*>{ SaveStateOrigin::Manual, "Manual" },
		{ SaveStateOrigin::Auto, "Auto" }, { SaveStateOrigin::RecentPlay, "RecentPlay" },
		{ SaveStateOrigin::Slot1, "Slot1" }, { SaveStateOrigin::Slot2, "Slot2" } }) {
		AddStatesFromFolder(result, FolderUtilities::CombinePath(directory, item.second), romName, item.first);
	}

	SortNewestFirst(result);
	return result;
}

bool SaveStateManager::DeleteSaveState(const string& filepath)
{
	std::error_code ec;
	return std::filesystem::remove(std::filesystem::u8path(filepath), ec) && !ec;
}

uint32_t SaveStateManager::GetSaveStateCount()
{
	return (uint32_t)GetSaveStateList().size();
}

void SaveStateManager::WriteValue(ostream& stream, uint32_t value)
{
	stream.put(value & 0xFF);
	stream.put((value >> 8) & 0xFF);
	stream.put((value >> 16) & 0xFF);
	stream.put((value >> 24) & 0xFF);
}

uint32_t SaveStateManager::ReadValue(istream& stream)
{
	char a = 0, b = 0, c = 0, d = 0;
	stream.get(a);
	stream.get(b);
	stream.get(c);
	stream.get(d);
	
	uint32_t result = (uint8_t)a | ((uint8_t)b << 8) | ((uint8_t)c << 16) | ((uint8_t)d << 24);
	return result;
}