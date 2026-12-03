#include "coopnet/coop_event.h"

#include <cmath>
#include <cstring>

namespace coopnet {

namespace {

void putU16(std::uint8_t* out, std::uint16_t value) {
    out[0] = static_cast<std::uint8_t>(value & 0xFF);
    out[1] = static_cast<std::uint8_t>((value >> 8) & 0xFF);
}

void putU32(std::uint8_t* out, std::uint32_t value) {
    out[0] = static_cast<std::uint8_t>(value & 0xFF);
    out[1] = static_cast<std::uint8_t>((value >> 8) & 0xFF);
    out[2] = static_cast<std::uint8_t>((value >> 16) & 0xFF);
    out[3] = static_cast<std::uint8_t>((value >> 24) & 0xFF);
}

void putF32(std::uint8_t* out, float value) {
    std::uint32_t bits = 0;
    std::memcpy(&bits, &value, sizeof(bits));
    putU32(out, bits);
}

std::uint16_t getU16(const std::uint8_t* in) {
    return static_cast<std::uint16_t>(static_cast<std::uint16_t>(in[0]) |
                                      (static_cast<std::uint16_t>(in[1]) << 8));
}

std::uint32_t getU32(const std::uint8_t* in) {
    return static_cast<std::uint32_t>(in[0]) |
           (static_cast<std::uint32_t>(in[1]) << 8) |
           (static_cast<std::uint32_t>(in[2]) << 16) |
           (static_cast<std::uint32_t>(in[3]) << 24);
}

float getF32(const std::uint8_t* in) {
    const std::uint32_t bits = getU32(in);
    float value = 0.f;
    std::memcpy(&value, &bits, sizeof(value));
    return value;
}

}  // namespace

bool encodeCoopEvent(const CoopEvent& ev, std::vector<std::uint8_t>& out) {
    if (ev.payload.size() > kMaxScriptEventPayloadBytes) {
        return false;
    }
    constexpr std::size_t kHeaderSize = 1 + 1 + 4 + 2;
    out.resize(kHeaderSize + ev.payload.size());
    out[0] = kScriptEventType;
    out[1] = ev.opcode;
    putU32(out.data() + 2, ev.senderNetId);
    putU16(out.data() + 6, static_cast<std::uint16_t>(ev.payload.size()));
    if (!ev.payload.empty()) {
        std::memcpy(out.data() + kHeaderSize, ev.payload.data(),
                    ev.payload.size());
    }
    return true;
}

bool decodeCoopEvent(const std::uint8_t* data, std::size_t size, CoopEvent& out) {
    constexpr std::size_t kHeaderSize = 1 + 1 + 4 + 2;
    if (data == nullptr || size < kHeaderSize || data[0] != kScriptEventType) {
        return false;
    }
    const std::uint16_t len = getU16(data + 6);
    if (len > kMaxScriptEventPayloadBytes ||
        size != kHeaderSize + static_cast<std::size_t>(len)) {
        return false;
    }
    out.opcode = data[1];
    out.senderNetId = getU32(data + 2);
    if (len > 0) {
        out.payload.assign(data + kHeaderSize, data + kHeaderSize + len);
    } else {
        out.payload.clear();
    }
    return true;
}

bool encodePlayerStatus(const PlayerStatus& status,
                        std::vector<std::uint8_t>& out) {
    if (status.netId == 0 || !std::isfinite(status.health)) {
        return false;
    }
    if (status.name.size() > kMaxPlayerNameWireBytes ||
        status.skinVisual.size() > kMaxSkinVisualBytes) {
        return false;
    }
    constexpr std::size_t kFixedPrefix = 1 + 4 + 4 + 1 + 1 + 1;
    out.resize(kFixedPrefix + status.name.size() + 2 +
               status.skinVisual.size());
    out[0] = kPlayerStatusType;
    putU32(out.data() + 1, status.netId);
    putF32(out.data() + 5, status.health);
    out[9] = status.downed ? 1 : 0;
    out[10] = status.slot;
    out[11] = static_cast<std::uint8_t>(status.name.size());
    std::size_t pos = kFixedPrefix;
    if (!status.name.empty()) {
        std::memcpy(out.data() + pos, status.name.data(), status.name.size());
        pos += status.name.size();
    }
    putU16(out.data() + pos, static_cast<std::uint16_t>(status.skinVisual.size()));
    pos += 2;
    if (!status.skinVisual.empty()) {
        std::memcpy(out.data() + pos, status.skinVisual.data(),
                    status.skinVisual.size());
    }
    return true;
}

bool decodePlayerStatus(const std::uint8_t* data, std::size_t size,
                        PlayerStatus& out) {
    constexpr std::size_t kFixedPrefix = 1 + 4 + 4 + 1 + 1 + 1;
    if (data == nullptr || size < kFixedPrefix + 2 ||
        data[0] != kPlayerStatusType) {
        return false;
    }
    PlayerStatus parsed;
    parsed.netId = getU32(data + 1);
    parsed.health = getF32(data + 5);
    parsed.downed = data[9] ? 1 : 0;
    parsed.slot = data[10];
    const std::size_t nameLen = data[11];
    if (parsed.netId == 0 || !std::isfinite(parsed.health) ||
        nameLen > kMaxPlayerNameWireBytes) {
        return false;
    }
    if (size < kFixedPrefix + nameLen + 2) {
        return false;
    }
    parsed.name.assign(reinterpret_cast<const char*>(data + kFixedPrefix),
                       nameLen);
    const std::size_t skinOffset = kFixedPrefix + nameLen;
    const std::uint16_t skinLen = getU16(data + skinOffset);
    if (skinLen > kMaxSkinVisualBytes ||
        size != skinOffset + 2 + static_cast<std::size_t>(skinLen)) {
        return false;
    }
    parsed.skinVisual.assign(
        reinterpret_cast<const char*>(data + skinOffset + 2), skinLen);
    out = std::move(parsed);
    return true;
}

}  // namespace coopnet
