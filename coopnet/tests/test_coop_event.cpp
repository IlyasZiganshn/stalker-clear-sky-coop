#include "coopnet/coop_event.h"

#include <limits>
#include <string>
#include <vector>

#include "test_framework.h"

COOP_TEST(coop_event_roundtrip_and_limits) {
    coopnet::CoopEvent original;
    original.opcode = static_cast<std::uint8_t>(coopnet::CoopEventOpcode::PstorStore);
    original.senderNetId = 1002;
    const std::string text = "esc_story_flag=1|timer=42";
    original.payload.assign(text.begin(), text.end());

    std::vector<std::uint8_t> wire;
    CHECK(coopnet::encodeCoopEvent(original, wire));
    CHECK_EQ(wire[0], coopnet::kScriptEventType);

    coopnet::CoopEvent decoded;
    CHECK(coopnet::decodeCoopEvent(wire.data(), wire.size(), decoded));
    CHECK_EQ(decoded.opcode, original.opcode);
    CHECK_EQ(decoded.senderNetId, original.senderNetId);
    CHECK(decoded.payload == original.payload);

    // Empty payload is allowed cleanly.
    coopnet::CoopEvent empty;
    empty.opcode = static_cast<std::uint8_t>(coopnet::CoopEventOpcode::SkipCutscene);
    empty.senderNetId = 1;
    CHECK(coopnet::encodeCoopEvent(empty, wire));
    CHECK(coopnet::decodeCoopEvent(wire.data(), wire.size(), decoded));
    CHECK(decoded.payload.empty());

    // Oversized payload is rejected.
    coopnet::CoopEvent huge;
    huge.payload.resize(coopnet::kMaxScriptEventPayloadBytes + 1, 0x41);
    CHECK(!coopnet::encodeCoopEvent(huge, wire));
}

COOP_TEST(coop_event_rejects_malformed_input) {
    coopnet::CoopEvent original;
    original.opcode = 7;
    original.senderNetId = 1;
    original.payload = {'a', 'b', 'c'};

    std::vector<std::uint8_t> wire;
    CHECK(coopnet::encodeCoopEvent(original, wire));

    coopnet::CoopEvent decoded;
    CHECK(!coopnet::decodeCoopEvent(nullptr, wire.size(), decoded));
    CHECK(!coopnet::decodeCoopEvent(wire.data(), 4, decoded));

    auto truncated = wire;
    truncated.pop_back();
    CHECK(!coopnet::decodeCoopEvent(truncated.data(), truncated.size(), decoded));

    auto trailing = wire;
    trailing.push_back(0);
    CHECK(!coopnet::decodeCoopEvent(trailing.data(), trailing.size(), decoded));

    auto wrongType = wire;
    wrongType[0] = 0x10;
    CHECK(!coopnet::decodeCoopEvent(wrongType.data(), wrongType.size(), decoded));
}

COOP_TEST(player_status_roundtrip_and_validation) {
    coopnet::PlayerStatus status;
    status.netId = 1001;
    status.health = 0.65f;
    status.downed = 1;
    status.slot = 2;
    status.name = "ScarCoop";
    status.skinVisual = "actors\\stalker_nebo\\stalker_nebo_seva";

    std::vector<std::uint8_t> wire;
    CHECK(coopnet::encodePlayerStatus(status, wire));
    CHECK_EQ(wire[0], coopnet::kPlayerStatusType);

    coopnet::PlayerStatus decoded;
    CHECK(coopnet::decodePlayerStatus(wire.data(), wire.size(), decoded));
    CHECK_EQ(decoded.netId, status.netId);
    CHECK(decoded.health == status.health);
    CHECK_EQ(decoded.downed, status.downed);
    CHECK_EQ(decoded.slot, status.slot);
    CHECK(decoded.name == status.name);
    CHECK(decoded.skinVisual == status.skinVisual);

    // Invalid inputs rejected.
    coopnet::PlayerStatus bad = status;
    bad.netId = 0;
    CHECK(!coopnet::encodePlayerStatus(bad, wire));

    bad = status;
    bad.health = std::numeric_limits<float>::quiet_NaN();
    CHECK(!coopnet::encodePlayerStatus(bad, wire));

    bad = status;
    bad.name = std::string(coopnet::kMaxPlayerNameWireBytes + 1, 'a');
    CHECK(!coopnet::encodePlayerStatus(bad, wire));

    bad = status;
    bad.skinVisual = std::string(coopnet::kMaxSkinVisualBytes + 1, 'x');
    CHECK(!coopnet::encodePlayerStatus(bad, wire));

    // Malformed wire bytes rejected.
    CHECK(coopnet::encodePlayerStatus(status, wire));
    auto trailing = wire;
    trailing.push_back(0);
    CHECK(!coopnet::decodePlayerStatus(trailing.data(), trailing.size(), decoded));
    auto truncated = wire;
    truncated.pop_back();
    CHECK(!coopnet::decodePlayerStatus(truncated.data(), truncated.size(), decoded));
}

static_assert(coopnet::kScriptEventType != 0x10 &&
                  coopnet::kScriptEventType != 0x11 &&
                  coopnet::kScriptEventType != 0x12 &&
                  coopnet::kScriptEventType != 0x13 &&
                  coopnet::kScriptEventType != 0x14 &&
                  coopnet::kScriptEventType != 0x15 &&
                  coopnet::kScriptEventType != coopnet::kPlayerStatusType,
              "event and status opcodes must be distinct");
