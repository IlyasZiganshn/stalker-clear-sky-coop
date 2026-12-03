#pragma once

#include <cstddef>
#include <cstdint>
#include <string>
#include <vector>

namespace coopnet {

// Well-known reliable script/gameplay event opcodes shared across C++ and Lua.
enum class CoopEventOpcode : std::uint8_t {
    ScriptFlag = 0,
    VoiceDialog = 1,
    NpcTrade = 2,
    UpdateSquad = 3,
    SpawnEntity = 4,
    UpdateLogic = 5,
    PstorStore = 6,
    TaskMapSpot = 7,
    StopSound = 8,
    SwitchSection = 9,
    SkipCutscene = 10,
    Surge = 11,
    AnimObject = 12,
    CollectFlags = 13,
    Sleep = 14,
    UpdateStatistic = 15,
    RemoveTaskSpot = 16,
    SaveVoiceDialog = 17,
    LobbyState = 18,
    LobbyChat = 19,
    ReviveProgress = 20,
    ReviveComplete = 21,
    WorldMarker = 22,
    Gesture = 23,
    DoorState = 24,
    LevelGate = 25,
    PartyWipe = 26,
    CustomString = 32,
};

constexpr std::uint8_t kScriptEventType = 0x16;
constexpr std::uint8_t kPlayerStatusType = 0x17;

constexpr std::size_t kMaxScriptEventPayloadBytes = 2048;
constexpr std::size_t kMaxPlayerNameWireBytes = 32;
constexpr std::size_t kMaxSkinVisualBytes = 128;

// Typed reliable RPC/event routed on Channel::Control.
// Wire format: [u8 0x16][u8 opcode][u32 sender_net_id][u16 len][u8 payload[len]].
struct CoopEvent {
    std::uint8_t opcode = 0;
    std::uint32_t senderNetId = 0;
    std::vector<std::uint8_t> payload;
};

// Replicated per-player status (HP, downed state, slot, display name, visual).
// Wire format:
//   [u8 0x17][u32 net_id][f32 health][u8 downed][u8 slot]
//   [u8 name_len][name_bytes][u16 skin_len][skin_bytes]
struct PlayerStatus {
    std::uint32_t netId = 0;
    float health = 1.0f;
    std::uint8_t downed = 0;
    std::uint8_t slot = 0;
    std::string name;
    std::string skinVisual;
};

bool encodeCoopEvent(const CoopEvent& ev, std::vector<std::uint8_t>& out);
bool decodeCoopEvent(const std::uint8_t* data, std::size_t size, CoopEvent& out);

bool encodePlayerStatus(const PlayerStatus& status,
                        std::vector<std::uint8_t>& out);
bool decodePlayerStatus(const std::uint8_t* data, std::size_t size,
                        PlayerStatus& out);

}  // namespace coopnet
