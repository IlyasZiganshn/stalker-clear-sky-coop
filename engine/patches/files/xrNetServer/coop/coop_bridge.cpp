#include "stdafx.h"

#include "coop/coop_bridge.h"

#include <cmath>
#include <cstdio>
#include <cstring>
#include <deque>
#include <memory>
#include <string>
#include <vector>

#include "coopnet/app_message.h"
#include "coopnet/coop_event.h"
#include "coopnet/input.h"
#include "coopnet/nat_punch.h"
#include "coopnet/net.h"
#include "coopnet/peer.h"
#include "coopnet/player_interp.h"
#include "coopnet/player_state.h"
#include "coopnet/server.h"
#include "coopnet/spawn.h"
#include "coopnet/spawn_registry.h"
#include "coopnet/world_info.h"

namespace
{
constexpr u32 kBuildHash = 0x43534B59; // "CSKY"
constexpr u32 kHostNetId = 1;
constexpr u32 kPublishIntervalMs = 25;
constexpr u32 kInputIntervalMs = 16;
constexpr u32 kWorldBroadcastMs = 1000;
constexpr u32 kRemoteTimeoutMs = 2000;
// Spawn blobs are repeated slowly so a reloaded level gets its dolls back.
constexpr u32 kSpawnResendMs = 2000;
// Input is sent at 60 Hz: half a second of silence means the stream is dead.
constexpr u32 kInputTimeoutMs = 500;
// A client that hears nothing for this long gets one warning in the log.
constexpr u32 kHandshakeWarnMs = 5000;
// Remote players are rendered this far in the past, across multiple 40 Hz samples.
constexpr u32 kPlayerInterpDelayMs = 70;
constexpr u32 kMaxRemotes = 8;

struct Bridge
{
    std::unique_ptr<coopnet::NetworkScope> network;
    std::unique_ptr<coopnet::UdpSocket> socket;
    std::unique_ptr<coopnet::NetServer> server;
    std::unique_ptr<coopnet::ClientPeer> client;
    coopnet::Endpoint serverEndpoint;
    u16 port = 0;
    char status[192] = "coop: off";
    char lastChat[256] = "";
    char playerName[coopnet::kMaxNameBytes + 1] = "player";
    bool clientJoinedLogged = false;
    bool clientEndLogged = false;
    bool clientNoAnswerLogged = false;
    u32 clientSinceMs = 0;
    coopnet::PeerState lastClientState = coopnet::PeerState::Idle;
    std::size_t lastPeerCount = 0;
    coopnet::PlayerState local;
    u32 localPublishMs = 0;
    u32 nowMs = 0;
    coopnet::PlayerInterpolator remotePlayers;
    coop::PlayerInput remoteInputs[kMaxRemotes];
    u32 remoteInputMs[kMaxRemotes] = {};
    u32 localInputMs = 0;
    u32 inputTick = 0;
    coopnet::WorldInfo localWorld;
    bool hasLocalWorld = false;
    u32 worldBroadcastMs = 0;
    bool worldSent = false;
    coopnet::WorldInfo serverWorld;
    bool serverWorldKnown = false;
    u64 serverClockOffsetMs = 0;
    bool levelMismatch = false;
    char levelMismatchText[128] = "";
    std::vector<std::uint8_t> localSpawn;
    bool localSpawnSent = false;
    u32 spawnResendMs = 0;
    coopnet::SpawnRegistry knownSpawns;
    std::vector<coopnet::Spawn> pendingSpawns;
    std::vector<u32> pendingDespawns;
    std::deque<std::string> incomingRpcs;
    char debugDrive[256] = "";
    u32 debugTraceMs = 0;
    u32 autoDumpLimit = 0;
    char targetLevel[64] = "";
    bool hasTargetLevel = false;
    coopnet::PlayerStatus localStatus;
    u32 localStatusSentMs = 0;
    bool localStatusDirty = false;
    std::vector<coopnet::PlayerStatus> peerStatuses;
    std::deque<coopnet::CoopEvent> incomingEvents;
    struct PunchTarget
    {
        coopnet::Endpoint endpoint;
        u32 expiresAtMs = 0;
        u32 lastSentMs = 0;
    };
    std::vector<PunchTarget> punchTargets;
};

static_assert(coop::kCoopSpawnBlobMax == coopnet::kMaxSpawnBytes,
    "bridge blob limit must match the protocol limit");

static_assert(coop::kInputButtonFire == coopnet::kButtonFire &&
        coop::kInputButtonAim == coopnet::kButtonAim &&
        coop::kInputButtonJump == coopnet::kButtonJump &&
        coop::kInputButtonCrouch == coopnet::kButtonCrouch &&
        coop::kInputButtonSprint == coopnet::kButtonSprint &&
        coop::kInputButtonUse == coopnet::kButtonUse &&
        coop::kInputButtonReload == coopnet::kButtonReload,
    "bridge button mask must match the protocol");

Bridge& state()
{
    static Bridge instance;
    return instance;
}

// Level-scoped state: game ids and spawn blobs die with the level, and remote
// transforms from the old level must not leak into the new one.
void resetLevelState(Bridge& b)
{
    b.local = coopnet::PlayerState{};
    b.localPublishMs = 0;
    b.localSpawn.clear();
    b.localSpawnSent = false;
    b.spawnResendMs = 0;
    b.knownSpawns.clear();
    b.pendingSpawns.clear();
    b.pendingDespawns.clear();
    b.remotePlayers.clear();
    for (u32 i = 0; i < kMaxRemotes; ++i)
    {
        b.remoteInputs[i] = coop::PlayerInput{};
        b.remoteInputMs[i] = 0;
    }
    b.worldSent = false;
}

void rememberChat(const coopnet::AppMessage& message)
{
    Bridge& b = state();
    if (message.sender == 0)
    {
        std::snprintf(b.lastChat, sizeof(b.lastChat), "host: %s", message.text.c_str());
        return;
    }

    // Lookup peer name from known statuses first (works on both host and clients).
    std::string name;
    for (const auto& st : b.peerStatuses)
    {
        if (st.netId == message.sender && !st.name.empty())
        {
            name = st.name;
            break;
        }
    }
    if (name.empty() && b.server)
        name = b.server->nameOfNetId(message.sender);
    if (!name.empty())
        std::snprintf(b.lastChat, sizeof(b.lastChat), "%s: %s", name.c_str(), message.text.c_str());
    else
        std::snprintf(b.lastChat, sizeof(b.lastChat), "player %u: %s",
            unsigned(message.sender), message.text.c_str());
}

void upsertPeerStatus(Bridge& b, const coopnet::PlayerStatus& status)
{
    for (auto& existing : b.peerStatuses)
    {
        if (existing.netId == status.netId)
        {
            existing = status;
            return;
        }
    }
    b.peerStatuses.push_back(status);
}

void forgetPeerStatus(Bridge& b, u32 netId)
{
    for (auto it = b.peerStatuses.begin(); it != b.peerStatuses.end();)
        it = (it->netId == netId) ? b.peerStatuses.erase(it) : it + 1;
}

void enqueueIncomingEvent(Bridge& b, coopnet::CoopEvent ev)
{
    b.incomingEvents.push_back(std::move(ev));
    while (b.incomingEvents.size() > 2048)
        b.incomingEvents.pop_front();
}

coopnet::PlayerStatus makeSelfStatus(const Bridge& b)
{
    coopnet::PlayerStatus st = b.localStatus;
    if (b.server)
    {
        st.netId = kHostNetId;
        st.slot = 0;
    }
    else if (b.client && b.client->state() == coopnet::PeerState::Joined)
    {
        st.netId = b.client->netId();
    }
    st.name = b.playerName;
    return st;
}

void rememberRemote(Bridge& b, const coopnet::PlayerState& state, u32 nowMs)
{
    // The interpolator ignores repeats and out-of-order samples on its own.
    b.remotePlayers.push(state, nowMs);
}

void forgetRemote(Bridge& b, u32 netId)
{
    b.remotePlayers.forget(netId);
}

void rememberInput(Bridge& b, const coopnet::InputState& input, u32 netId, u32 nowMs)
{
    coop::PlayerInput sample;
    sample.netId = netId;
    sample.moveX = input.moveX;
    sample.moveY = input.moveY;
    sample.yaw = input.viewYaw;
    sample.pitch = input.viewPitch;
    sample.buttons = input.buttons;
    sample.weaponSlot = input.weaponSlot;

    for (u32 i = 0; i < kMaxRemotes; ++i)
    {
        if (b.remoteInputs[i].netId == netId)
        {
            b.remoteInputs[i] = sample;
            b.remoteInputMs[i] = nowMs;
            return;
        }
    }
    for (u32 i = 0; i < kMaxRemotes; ++i)
    {
        if (b.remoteInputs[i].netId == 0)
        {
            b.remoteInputs[i] = sample;
            b.remoteInputMs[i] = nowMs;
            return;
        }
    }
    u32 oldest = 0;
    for (u32 i = 1; i < kMaxRemotes; ++i)
        if (b.remoteInputMs[i] < b.remoteInputMs[oldest])
            oldest = i;
    b.remoteInputs[oldest] = sample;
    b.remoteInputMs[oldest] = nowMs;
}

void forgetInput(Bridge& b, u32 netId)
{
    for (u32 i = 0; i < kMaxRemotes; ++i)
    {
        if (b.remoteInputs[i].netId == netId)
        {
            b.remoteInputs[i] = coop::PlayerInput{};
            b.remoteInputMs[i] = 0;
        }
    }
}

bool hasRemoteInput(const Bridge& b, u32 netId, u32 nowMs)
{
    for (u32 i = 0; i < kMaxRemotes; ++i)
        if (b.remoteInputs[i].netId == netId && nowMs - b.remoteInputMs[i] <= kInputTimeoutMs)
            return true;
    return false;
}

void removeKnownSpawn(Bridge& b, u32 netId)
{
    b.knownSpawns.remove(netId);
}

// Game side has not seen this spawn yet: keep one copy per player.
void queueSpawn(Bridge& b, const coopnet::Spawn& spawn)
{
    for (auto& pending : b.pendingSpawns)
    {
        if (pending.netId == spawn.netId)
        {
            pending = spawn;
            return;
        }
    }
    b.pendingSpawns.push_back(spawn);
}

void queueDespawn(Bridge& b, u32 netId)
{
    for (auto it = b.pendingSpawns.begin(); it != b.pendingSpawns.end();)
        it = it->netId == netId ? b.pendingSpawns.erase(it) : it + 1;
    b.pendingDespawns.push_back(netId);
}

// Decodes application messages the peer handed over after the handshake.
void handleAppMessage(Bridge& b, const coopnet::Session::Delivery& delivery,
    const coopnet::Endpoint* from, u32 nowMs)
{
    // Input comes on its own unreliable channel and only matters to the host:
    // it is simulated there, never relayed to other peers.
    if (delivery.channel == coopnet::Channel::Input)
    {
        coopnet::InputState input;
        if (b.server != nullptr && from != nullptr &&
            coopnet::decodeInput(delivery.payload.data(), delivery.payload.size(), input))
        {
            const u32 netId = b.server->netIdOf(*from);
            if (netId != 0)
                rememberInput(b, input, netId, nowMs);
        }
        return;
    }

    if (delivery.channel != coopnet::Channel::Control)
        return;

    coopnet::AppMessage message;
    if (coopnet::decodeAppMessage(delivery.payload.data(), delivery.payload.size(), message))
    {
        if (b.server && from != nullptr)
        {
            message.sender = b.server->netIdOf(*from);
            if (message.sender == 0)
                return;
            std::vector<std::uint8_t> wire;
            if (coopnet::encodeAppMessage(message, wire))
                b.server->broadcastExcept(*from, coopnet::Channel::Control, wire);
        }
        rememberChat(message);
        b.incomingRpcs.push_back(message.text);
        while (b.incomingRpcs.size() > 4096)
            b.incomingRpcs.pop_front();
        return;
    }

    coopnet::WorldInfo world;
    if (coopnet::decodeWorldInfo(delivery.payload.data(), delivery.payload.size(), world))
    {
        b.serverWorld = world;
        b.serverWorldKnown = true;
        b.serverClockOffsetMs = world.gameTimeMs - nowMs;
        if (b.hasLocalWorld && b.localWorld.levelName != world.levelName)
        {
            if (b.client != nullptr)
            {
                std::snprintf(b.targetLevel, sizeof(b.targetLevel), "%s", world.levelName.c_str());
                b.hasTargetLevel = true;
            }
            else
            {
                b.levelMismatch = true;
            }
        }
        return;
    }

    coopnet::PlayerState playerState;
    if (coopnet::decodePlayerState(delivery.payload.data(), delivery.payload.size(), playerState))
    {
        if (b.server && from != nullptr)
        {
            playerState.netId = b.server->netIdOf(*from);
            if (playerState.netId == 0)
                return;
            rememberRemote(b, playerState, nowMs);
            // A peer with a live input stream is simulated by the host; relaying
            // its own transform would race with the authority.
            if (!hasRemoteInput(b, playerState.netId, nowMs))
            {
                std::vector<std::uint8_t> wire;
                if (coopnet::encodePlayerState(playerState, wire))
                    b.server->broadcastExcept(*from, coopnet::Channel::Control, wire);
            }
            return;
        }
        rememberRemote(b, playerState, nowMs);
        return;
    }

    u32 goneNetId = 0;
    if (coopnet::decodePlayerGone(delivery.payload.data(), delivery.payload.size(), goneNetId))
    {
        forgetRemote(b, goneNetId);
        forgetPeerStatus(b, goneNetId);
        return;
    }

    coopnet::Spawn spawn;
    if (coopnet::decodeSpawn(delivery.payload.data(), delivery.payload.size(), spawn))
    {
        if (b.server && from != nullptr)
        {
            spawn.netId = b.server->netIdOf(*from);
            if (spawn.netId == 0)
                return;
        }
        else if (b.client && spawn.netId == b.client->netId())
            return;

        // A peer that reloaded the level publishes a fresh blob under the same
        // net_id: the old doll belongs to the previous world and must go.
        const coopnet::SpawnRegistry::Change change = b.knownSpawns.observe(spawn);
        if (change == coopnet::SpawnRegistry::Change::Unchanged)
            return;

        Msg("* coop: spawn blob for player %u (%u bytes)", unsigned(spawn.netId),
            unsigned(spawn.data.size()));

        if (b.server && from != nullptr)
        {
            std::vector<std::uint8_t> wire;
            if (coopnet::encodeSpawn(spawn, wire))
                b.server->broadcastExcept(*from, coopnet::Channel::Control, wire);
        }

        if (change == coopnet::SpawnRegistry::Change::Replaced)
            queueDespawn(b, spawn.netId);
        queueSpawn(b, spawn);
        return;
    }

    if (coopnet::decodeSpawnGone(delivery.payload.data(), delivery.payload.size(), goneNetId))
    {
        forgetRemote(b, goneNetId);
        removeKnownSpawn(b, goneNetId);
        queueDespawn(b, goneNetId);
        return;
    }

    coopnet::CoopEvent scriptEvent;
    if (coopnet::decodeCoopEvent(delivery.payload.data(), delivery.payload.size(), scriptEvent))
    {
        if (b.server && from != nullptr)
        {
            const u32 senderId = b.server->netIdOf(*from);
            if (senderId == 0)
                return;
            scriptEvent.senderNetId = senderId;
            std::vector<std::uint8_t> wire;
            if (coopnet::encodeCoopEvent(scriptEvent, wire))
                b.server->broadcastExcept(*from, coopnet::Channel::Control, wire);
            enqueueIncomingEvent(b, std::move(scriptEvent));
            return;
        }
        if (b.client && scriptEvent.senderNetId == b.client->netId())
            return;
        enqueueIncomingEvent(b, std::move(scriptEvent));
        return;
    }

    coopnet::PlayerStatus peerStatus;
    if (coopnet::decodePlayerStatus(delivery.payload.data(), delivery.payload.size(), peerStatus))
    {
        if (b.server && from != nullptr)
        {
            const u32 senderId = b.server->netIdOf(*from);
            if (senderId == 0)
                return;
            peerStatus.netId = senderId;
            const u8 rawSlot = b.server->slotOfNetId(senderId);
            peerStatus.slot = (rawSlot == 0xFF) ? 0 : static_cast<u8>(rawSlot + 1);
            if (peerStatus.name.empty())
                peerStatus.name = b.server->nameOfNetId(senderId);
            upsertPeerStatus(b, peerStatus);
            std::vector<std::uint8_t> wire;
            if (coopnet::encodePlayerStatus(peerStatus, wire))
                b.server->broadcast(coopnet::Channel::Control, wire);
            return;
        }
        if (b.client)
        {
            if (peerStatus.netId == b.client->netId())
            {
                b.localStatus.slot = peerStatus.slot;
                return;
            }
            upsertPeerStatus(b, peerStatus);
        }
        return;
    }
}

coopnet::PeerConfig makePeerConfig()
{
    coopnet::PeerConfig config;
    config.buildHash = kBuildHash;
    config.maxPlayers = 4;
    config.session.timeoutMs = 60000;
    return config;
}

pcstr clientStateName(coopnet::PeerState peerState)
{
    switch (peerState)
    {
    case coopnet::PeerState::Idle: return "idle";
    case coopnet::PeerState::HelloSent: return "connecting";
    case coopnet::PeerState::Acked: return "joining";
    case coopnet::PeerState::HelloReceived: return "handshake";
    case coopnet::PeerState::Joined: return "joined";
    case coopnet::PeerState::Denied: return "denied";
    }
    return "unknown";
}
} // namespace

namespace coop
{
void BridgeStop()
{
    Bridge& b = state();
    b.client.reset();
    b.server.reset();
    b.socket.reset();
    b.network.reset();
    b.port = 0;
    b.lastChat[0] = 0;
    b.local = coopnet::PlayerState{};
    b.localPublishMs = 0;
    b.localInputMs = 0;
    b.inputTick = 0;
    b.localWorld = coopnet::WorldInfo{};
    b.hasLocalWorld = false;
    b.worldBroadcastMs = 0;
    b.worldSent = false;
    b.serverWorld = coopnet::WorldInfo{};
    b.serverWorldKnown = false;
    b.serverClockOffsetMs = 0;
    b.levelMismatch = false;
    b.levelMismatchText[0] = 0;
    b.clientJoinedLogged = false;
    b.clientEndLogged = false;
    b.clientNoAnswerLogged = false;
    b.clientSinceMs = 0;
    b.lastClientState = coopnet::PeerState::Idle;
    b.lastPeerCount = 0;
    b.debugDrive[0] = 0;
    b.debugTraceMs = 0;
    b.autoDumpLimit = 0;
    b.targetLevel[0] = 0;
    b.hasTargetLevel = false;
    b.localStatus = coopnet::PlayerStatus{};
    b.localStatusSentMs = 0;
    b.localStatusDirty = false;
    b.peerStatuses.clear();
    b.incomingEvents.clear();
    b.punchTargets.clear();
    resetLevelState(b);
    std::snprintf(b.status, sizeof(b.status), "coop: off");
}

void BridgeSetPlayerName(pcstr name)
{
    Bridge& b = state();
    if (name == nullptr || name[0] == 0)
    {
        xr_strcpy(b.playerName, "player");
        return;
    }

    std::size_t length = xr_strlen(name);
    if (length > coopnet::kMaxNameBytes)
        length = coopnet::kMaxNameBytes;
    std::memcpy(b.playerName, name, length);
    b.playerName[length] = 0;
}

bool BridgeStartServer(u16 port)
{
    BridgeStop();

    Bridge& b = state();
    b.network = std::make_unique<coopnet::NetworkScope>();
    if (!b.network->ok())
    {
        std::snprintf(b.status, sizeof(b.status), "coop: network init failed");
        return false;
    }

    b.socket = std::make_unique<coopnet::UdpSocket>();
    if (!b.socket->open(port))
    {
        BridgeStop();
        std::snprintf(b.status, sizeof(b.status), "coop: cannot bind port %u", unsigned(port));
        return false;
    }

    coopnet::NetServerConfig config;
    config.peer = makePeerConfig();
    b.server = std::make_unique<coopnet::NetServer>(config);
    b.port = b.socket->localPort();
    std::snprintf(b.status, sizeof(b.status), "coop: hosting on port %u", unsigned(b.port));
    return true;
}

bool BridgeStartClient(pcstr host, u16 port)
{
    BridgeStop();

    Bridge& b = state();
    coopnet::Endpoint endpoint;
    const bool loopback = host != nullptr && xr_stricmp(host, "localhost") == 0;
    if (host == nullptr || (!loopback && !coopnet::Endpoint::parse(host, port, endpoint)))
    {
        std::snprintf(b.status, sizeof(b.status), "coop: bad address '%s'", host ? host : "");
        return false;
    }
    if (loopback)
        endpoint = coopnet::Endpoint::loopback(port);

    b.network = std::make_unique<coopnet::NetworkScope>();
    if (!b.network->ok())
    {
        std::snprintf(b.status, sizeof(b.status), "coop: network init failed");
        return false;
    }

    b.socket = std::make_unique<coopnet::UdpSocket>();
    if (!b.socket->open())
    {
        BridgeStop();
        std::snprintf(b.status, sizeof(b.status), "coop: cannot open client socket");
        return false;
    }

    b.client = std::make_unique<coopnet::ClientPeer>(makePeerConfig());
    if (!b.client->start(b.playerName))
    {
        BridgeStop();
        std::snprintf(b.status, sizeof(b.status), "coop: cannot start handshake");
        return false;
    }

    b.serverEndpoint = endpoint;
    std::vector<std::uint8_t> punch;
    coopnet::encodePunchProbe(kBuildHash, punch);
    b.socket->sendTo(endpoint, punch.data(), punch.size());
    std::snprintf(b.status, sizeof(b.status), "coop: connecting to %s", endpoint.toString().c_str());
    return true;
}

void BridgeTick(u32 nowMs)
{
    Bridge& b = state();
    if (!b.socket)
        return;
    b.nowMs = nowMs;

    std::uint8_t buffer[2048];
    for (;;)
    {
        coopnet::Endpoint from;
        const std::int32_t received = b.socket->receiveFrom(buffer, sizeof(buffer), from);
        if (received < 0)
            break;
        if (coopnet::isPunchProbe(buffer, static_cast<std::size_t>(received)))
        {
            if (b.server && !b.server->isJoined(from))
            {
                std::vector<std::uint8_t> ackPunch;
                coopnet::encodePunchProbe(kBuildHash, ackPunch);
                b.socket->sendTo(from, ackPunch.data(), ackPunch.size());
            }
            continue;
        }
        if (b.server)
            b.server->onDatagram(from, buffer, static_cast<std::size_t>(received), nowMs);
        else if (b.client)
            b.client->onDatagram(buffer, static_cast<std::size_t>(received), nowMs);
    }

    if (!b.punchTargets.empty())
    {
        std::vector<std::uint8_t> punch;
        coopnet::encodePunchProbe(kBuildHash, punch);
        for (auto it = b.punchTargets.begin(); it != b.punchTargets.end();)
        {
            const bool expired = static_cast<s32>(it->expiresAtMs - nowMs) <= 0;
            const bool alreadyJoined = b.server && b.server->isJoined(it->endpoint);
            if (expired || alreadyJoined)
            {
                it = b.punchTargets.erase(it);
                continue;
            }
            if (it->lastSentMs == 0 || (nowMs - it->lastSentMs) >= 150)
            {
                b.socket->sendTo(it->endpoint, punch.data(), punch.size());
                it->lastSentMs = nowMs;
            }
            ++it;
        }
    }

    if (b.server)
    {
        for (const auto& outgoing : b.server->poll(nowMs))
            b.socket->sendTo(outgoing.to, outgoing.data.data(), outgoing.data.size());
        for (const auto& delivery : b.server->takeDelivered())
            handleAppMessage(b, delivery.delivery, &delivery.from, nowMs);
        for (const auto& event : b.server->takeEvents())
        {
            if (event.type == coopnet::NetServer::ServerEvent::Type::Left)
            {
                Msg("* coop: peer %u left", event.netId);
                forgetRemote(b, event.netId);
                forgetPeerStatus(b, event.netId);
                forgetInput(b, event.netId);
                removeKnownSpawn(b, event.netId);
                queueDespawn(b, event.netId);
                std::vector<std::uint8_t> wire;
                if (coopnet::encodePlayerGone(event.netId, wire))
                    b.server->broadcast(coopnet::Channel::Control, wire);
                if (coopnet::encodeSpawnGone(event.netId, wire))
                    b.server->broadcast(coopnet::Channel::Control, wire);
                continue;
            }
            // A fresh peer gets the level, clock and every known spawn right
            // away, so a late joiner sees players who were already in world.
            const std::string name = b.server->nameOfNetId(event.netId);
            const u8 rawSlot = b.server->slotOfNetId(event.netId);
            const u8 assignedSlot = (rawSlot == 0xFF) ? 0 : static_cast<u8>(rawSlot + 1);
            Msg("* coop: peer %u ('%s') joined in slot %u", event.netId,
                name.empty() ? "?" : name.c_str(), unsigned(assignedSlot));
            std::vector<std::uint8_t> wire;
            if (b.hasLocalWorld && coopnet::encodeWorldInfo(b.localWorld, wire))
                b.server->send(event.endpoint, coopnet::Channel::Control, wire);
            if (!b.localSpawn.empty())
            {
                coopnet::Spawn hostSpawn;
                hostSpawn.netId = kHostNetId;
                hostSpawn.data = b.localSpawn;
                if (coopnet::encodeSpawn(hostSpawn, wire))
                    b.server->send(event.endpoint, coopnet::Channel::Control, wire);
            }
            for (const auto& known : b.knownSpawns.all())
            {
                if (coopnet::encodeSpawn(known, wire))
                    b.server->send(event.endpoint, coopnet::Channel::Control, wire);
            }
            // Sync host & existing peer statuses so everyone learns names, slots & skins immediately.
            coopnet::PlayerStatus hostStatus = makeSelfStatus(b);
            if (coopnet::encodePlayerStatus(hostStatus, wire))
                b.server->send(event.endpoint, coopnet::Channel::Control, wire);
            for (const auto& peerSt : b.peerStatuses)
            {
                if (coopnet::encodePlayerStatus(peerSt, wire))
                    b.server->send(event.endpoint, coopnet::Channel::Control, wire);
            }
            coopnet::PlayerStatus joinedStatus;
            joinedStatus.netId = event.netId;
            joinedStatus.slot = assignedSlot;
            joinedStatus.name = name;
            upsertPeerStatus(b, joinedStatus);
            if (coopnet::encodePlayerStatus(joinedStatus, wire))
                b.server->broadcast(coopnet::Channel::Control, wire);
        }

        if (b.localStatusDirty || b.localStatusSentMs == 0 || nowMs - b.localStatusSentMs >= 1000)
        {
            coopnet::PlayerStatus hostStatus = makeSelfStatus(b);
            std::vector<std::uint8_t> wire;
            if (coopnet::encodePlayerStatus(hostStatus, wire))
            {
                b.server->broadcast(coopnet::Channel::Control, wire);
                b.localStatusSentMs = nowMs;
                b.localStatusDirty = false;
            }
        }

        if (b.hasLocalWorld &&
            (b.worldBroadcastMs == 0 || nowMs - b.worldBroadcastMs >= kWorldBroadcastMs))
        {
            std::vector<std::uint8_t> wire;
            if (coopnet::encodeWorldInfo(b.localWorld, wire))
            {
                b.server->broadcast(coopnet::Channel::Control, wire);
                b.worldBroadcastMs = nowMs;
            }
        }

        // A peer that vanishes mid-handshake is otherwise invisible: nothing is
        // joined yet, so no join/leave event is ever reported for it.
        const std::size_t peers = b.server->peerCount();
        if (peers != b.lastPeerCount)
        {
            Msg("* coop: handshake peers %u -> %u", unsigned(b.lastPeerCount), unsigned(peers));
            b.lastPeerCount = peers;
        }

        if (b.hasLocalWorld)
        {
            std::snprintf(b.status, sizeof(b.status),
                "coop: hosting on port %u, peers %llu, joined %llu, level %s",
                unsigned(b.port),
                static_cast<unsigned long long>(b.server->peerCount()),
                static_cast<unsigned long long>(b.server->joinedCount()),
                b.localWorld.levelName.c_str());
        }
        else
        {
            std::snprintf(b.status, sizeof(b.status),
                "coop: hosting on port %u, peers %llu, joined %llu",
                unsigned(b.port),
                static_cast<unsigned long long>(b.server->peerCount()),
                static_cast<unsigned long long>(b.server->joinedCount()));
        }
        return;
    }

    if (b.client)
    {
        for (const auto& datagram : b.client->poll(nowMs))
            b.socket->sendTo(b.serverEndpoint, datagram.data(), datagram.size());
        for (const auto& delivery : b.client->takeDelivered())
            handleAppMessage(b, delivery, nullptr, nowMs);

        if (b.clientSinceMs == 0)
            b.clientSinceMs = nowMs;

        // Handshake progress is invisible otherwise: a client that sits in one
        // state forever looks exactly like a hung game in the log.
        const coopnet::PeerState peerState = b.client->state();
        if (peerState != b.lastClientState)
        {
            Msg("* coop: handshake %s (tx %llu, rx %llu datagrams)",
                clientStateName(peerState),
                static_cast<unsigned long long>(b.client->session().stats().sentDatagrams),
                static_cast<unsigned long long>(b.client->session().stats().receivedDatagrams));
            b.lastClientState = peerState;
        }

        // A host that never answers is the most common bring-up problem, so the
        // silence is reported once instead of leaving the client hanging.
        if (!b.client->session().hasReceived() && !b.clientNoAnswerLogged &&
            nowMs - b.clientSinceMs >= kHandshakeWarnMs)
        {
            Msg("! coop: no answer from %s after %u ms",
                b.serverEndpoint.toString().c_str(),
                unsigned(nowMs - b.clientSinceMs));
            b.clientNoAnswerLogged = true;
        }

        if (b.client->timedOut(nowMs))
        {
            if (!b.clientEndLogged)
            {
                Msg("! coop: connection timed out");
                b.clientEndLogged = true;
            }
            std::snprintf(b.status, sizeof(b.status), "coop: connection timed out");
        }
        else if (b.client->state() == coopnet::PeerState::Joined)
        {
            if (!b.clientJoinedLogged)
            {
                Msg("* coop: joined %s", b.serverEndpoint.toString().c_str());
                b.clientJoinedLogged = true;
            }
            // The spawn is resent at a low rate: a peer that reloaded its level
            // loses every doll, and only a fresh blob restores them.
            const bool resendDue = b.spawnResendMs == 0 ||
                nowMs - b.spawnResendMs >= kSpawnResendMs;
            if (!b.localSpawn.empty() && b.client->netId() != 0 &&
                (!b.localSpawnSent || resendDue))
            {
                coopnet::Spawn spawn;
                spawn.netId = b.client->netId();
                spawn.data = b.localSpawn;
                std::vector<std::uint8_t> wire;
                if (coopnet::encodeSpawn(spawn, wire) &&
                    b.client->send(coopnet::Channel::Control, wire))
                {
                    b.localSpawnSent = true;
                    if (resendDue)
                        b.spawnResendMs = nowMs;
                }
            }

            if (!b.worldSent && b.hasLocalWorld)
            {
                std::vector<std::uint8_t> wire;
                if (coopnet::encodeWorldInfo(b.localWorld, wire) &&
                    b.client->send(coopnet::Channel::Control, wire))
                    b.worldSent = true;
            }

            if (b.localStatusDirty || b.localStatusSentMs == 0 || nowMs - b.localStatusSentMs >= 1000)
            {
                coopnet::PlayerStatus st = makeSelfStatus(b);
                std::vector<std::uint8_t> wire;
                if (st.netId != 0 && coopnet::encodePlayerStatus(st, wire) &&
                    b.client->send(coopnet::Channel::Control, wire))
                {
                    b.localStatusSentMs = nowMs;
                    b.localStatusDirty = false;
                }
            }

            if (b.levelMismatch)
            {
                std::snprintf(b.levelMismatchText, sizeof(b.levelMismatchText),
                    "coop: level mismatch ('%s' local, '%s' server)",
                    b.localWorld.levelName.c_str(),
                    b.serverWorld.levelName.c_str());
                BridgeStop();
                std::snprintf(b.status, sizeof(b.status), "%s", b.levelMismatchText);
                return;
            }

            if (b.serverWorldKnown)
                std::snprintf(b.status, sizeof(b.status),
                    "coop: joined %s, rtt %u ms, level %s",
                    b.serverEndpoint.toString().c_str(),
                    unsigned(b.client->session().rttMs()),
                    b.serverWorld.levelName.c_str());
            else
                std::snprintf(b.status, sizeof(b.status), "coop: joined %s, rtt %u ms",
                    b.serverEndpoint.toString().c_str(), unsigned(b.client->session().rttMs()));
        }
        else if (b.client->state() == coopnet::PeerState::Denied)
        {
            if (!b.clientEndLogged)
            {
                Msg("! coop: join denied, reason %u", unsigned(b.client->denyReason()));
                b.clientEndLogged = true;
            }
            std::snprintf(b.status, sizeof(b.status), "coop: denied %s",
                b.serverEndpoint.toString().c_str());
        }
        else
            std::snprintf(b.status, sizeof(b.status), "coop: %s %s",
                clientStateName(b.client->state()), b.serverEndpoint.toString().c_str());
    }
}

bool BridgeActive()
{
    Bridge& b = state();
    return b.server != nullptr || b.client != nullptr;
}

bool BridgeIsServer()
{
    Bridge& b = state();
    return b.server != nullptr;
}

bool BridgeSay(pcstr text)
{
    Bridge& b = state();
    if (!text || !text[0])
        return false;

    coopnet::AppMessage message;
    message.text = text;
    std::vector<std::uint8_t> wire;
    if (!coopnet::encodeAppMessage(message, wire))
        return false;

    if (b.client)
    {
        if (b.client->state() != coopnet::PeerState::Joined)
            return false;
        return b.client->send(coopnet::Channel::Control, wire);
    }

    if (b.server)
    {
        rememberChat(message);
        b.server->broadcast(coopnet::Channel::Control, wire);
        return true;
    }
    return false;
}

pcstr BridgeLastChat()
{
    return state().lastChat;
}

bool BridgeTakeRpc(char* out, u32 maxLen)
{
    Bridge& b = state();
    if (out == nullptr || maxLen == 0 || b.incomingRpcs.empty())
        return false;
    xr_strcpy(out, maxLen, b.incomingRpcs.front().c_str());
    b.incomingRpcs.pop_front();
    return true;
}

void BridgePublishLocalPlayer(float x, float y, float z, float yaw, float pitch,
    u16 bodyState)
{
    Bridge& b = state();
    if (!b.socket)
        return;
    if (b.nowMs - b.localPublishMs < kPublishIntervalMs)
        return;

    coopnet::PlayerState sample;
    sample.x = x;
    sample.y = y;
    sample.z = z;
    sample.yaw = yaw;
    sample.pitch = pitch;
    sample.bodyState = static_cast<std::uint16_t>(bodyState & 0x7FFF);

    std::vector<std::uint8_t> wire;
    if (b.client)
    {
        if (b.client->state() != coopnet::PeerState::Joined)
            return;
        sample.netId = b.client->netId();
        if (!coopnet::encodePlayerState(sample, wire))
            return;
        b.client->send(coopnet::Channel::Control, wire);
    }
    else if (b.server)
    {
        // Peers never get a net_id of their own from a headless host, so the
        // host transform travels under a reserved id outside 1000..1003.
        sample.netId = kHostNetId;
        if (!coopnet::encodePlayerState(sample, wire))
            return;
        b.server->broadcast(coopnet::Channel::Control, wire);
    }
    else
        return;

    b.local = sample;
    b.localPublishMs = b.nowMs;
}

u32 BridgeRemotePlayers(RemotePlayer* out, u32 capacity)
{
    Bridge& b = state();
    if (out == nullptr || capacity == 0)
        return 0;

    coopnet::PlayerState players[kMaxRemotes];
    const u32 count = b.remotePlayers.sample(b.nowMs, kPlayerInterpDelayMs,
        kRemoteTimeoutMs, players, kMaxRemotes);
    for (u32 i = 0; i < count && i < capacity; ++i)
    {
        RemotePlayer& player = out[i];
        player.netId = players[i].netId;
        player.x = players[i].x;
        player.y = players[i].y;
        player.z = players[i].z;
        player.yaw = players[i].yaw;
        player.pitch = players[i].pitch;
        player.bodyState = players[i].bodyState;
    }
    return count < capacity ? count : capacity;
}

void BridgePublishLocalInput(float moveX, float moveY, float yaw, float pitch,
    u16 buttons, u8 weaponSlot)
{
    Bridge& b = state();
    // The host's own actor already runs from local input.
    if (!b.client || b.client->state() != coopnet::PeerState::Joined)
        return;
    if (b.nowMs - b.localInputMs < kInputIntervalMs)
        return;

    coopnet::InputState input;
    input.tick = b.inputTick + 1;
    input.moveX = moveX;
    input.moveY = moveY;
    input.viewYaw = yaw;
    input.viewPitch = pitch;
    input.buttons = buttons;
    input.weaponSlot = weaponSlot;

    const std::vector<std::uint8_t> wire = coopnet::encodeInput(input);
    if (!b.client->send(coopnet::Channel::Input, wire))
        return;
    b.inputTick = input.tick;
    b.localInputMs = b.nowMs;
}

u32 BridgeRemoteInputs(PlayerInput* out, u32 capacity)
{
    Bridge& b = state();
    if (out == nullptr || capacity == 0)
        return 0;

    u32 written = 0;
    for (u32 i = 0; i < kMaxRemotes && written < capacity; ++i)
    {
        if (b.remoteInputs[i].netId == 0)
            continue;
        if (b.nowMs - b.remoteInputMs[i] > kInputTimeoutMs)
            continue;
        out[written++] = b.remoteInputs[i];
    }
    return written;
}

void BridgePublishRemoteState(u32 netId, float x, float y, float z, float yaw,
    float pitch, u16 bodyState)
{
    Bridge& b = state();
    if (b.server == nullptr || netId == 0)
        return;

    coopnet::PlayerState sample;
    sample.netId = netId;
    sample.x = x;
    sample.y = y;
    sample.z = z;
    sample.yaw = yaw;
    sample.pitch = pitch;
    sample.bodyState = static_cast<std::uint16_t>(bodyState & 0x7FFF);

    std::vector<std::uint8_t> wire;
    if (coopnet::encodePlayerState(sample, wire))
        b.server->broadcast(coopnet::Channel::Control, wire);
}

bool BridgeSetLocalSpawn(const void* data, u32 size)
{
    Bridge& b = state();
    if (data == nullptr || size == 0 || size > kCoopSpawnBlobMax)
        return false;

    const auto* bytes = static_cast<const std::uint8_t*>(data);
    if (b.localSpawn.size() == size &&
        std::equal(b.localSpawn.begin(), b.localSpawn.end(), bytes))
        return true;

    b.localSpawn.assign(bytes, bytes + size);
    b.localSpawnSent = false;
    b.spawnResendMs = 0;

    // A host may have peers already: the client branch below picks the blob up
    // on its own once it is joined.
    if (b.server)
    {
        coopnet::Spawn hostSpawn;
        hostSpawn.netId = kHostNetId;
        hostSpawn.data = b.localSpawn;
        std::vector<std::uint8_t> wire;
        if (coopnet::encodeSpawn(hostSpawn, wire))
            b.server->broadcast(coopnet::Channel::Control, wire);
    }
    return true;
}

u32 BridgeTakeSpawns(SpawnInfo* out, u32 capacity)
{
    Bridge& b = state();
    if (out == nullptr || capacity == 0)
        return 0;

    u32 written = 0;
    while (written < capacity && !b.pendingSpawns.empty())
    {
        const coopnet::Spawn& spawn = b.pendingSpawns.front();
        if (spawn.data.size() > coop::kCoopSpawnBlobMax)
        {
            Msg("! coop: pending spawn blob for %u exceeds max limit (%u > %u), dropping",
                unsigned(spawn.netId), unsigned(spawn.data.size()), unsigned(coop::kCoopSpawnBlobMax));
            b.pendingSpawns.erase(b.pendingSpawns.begin());
            continue;
        }
        SpawnInfo& info = out[written++];
        info.netId = spawn.netId;
        info.size = static_cast<u32>(spawn.data.size());
        std::memcpy(info.data, spawn.data.data(), spawn.data.size());
        b.pendingSpawns.erase(b.pendingSpawns.begin());
    }
    if (written > 0)
        Msg("* coop: handing %u spawn(s) to the game", written);
    return written;
}

u32 BridgeTakeDespawns(u32* out, u32 capacity)
{
    Bridge& b = state();
    if (out == nullptr || capacity == 0)
        return 0;

    u32 written = 0;
    while (written < capacity && !b.pendingDespawns.empty())
    {
        out[written++] = b.pendingDespawns.front();
        b.pendingDespawns.erase(b.pendingDespawns.begin());
    }
    return written;
}

u32 BridgeLocalSpawnSize()
{
    return static_cast<u32>(state().localSpawn.size());
}

u32 BridgeKnownSpawnCount()
{
    return static_cast<u32>(state().knownSpawns.size());
}

void BridgeSetDebugDrive(pcstr script)
{
    Bridge& b = state();
    if (script == nullptr)
        b.debugDrive[0] = 0;
    else
        std::snprintf(b.debugDrive, sizeof(b.debugDrive), "%s", script);
}

pcstr BridgeDebugDrive()
{
    return state().debugDrive;
}

void BridgeSetDebugTraceMs(u32 intervalMs)
{
    state().debugTraceMs = intervalMs;
}

u32 BridgeDebugTraceMs()
{
    return state().debugTraceMs;
}

void BridgeSetAutoDump(u32 limit)
{
    state().autoDumpLimit = limit;
}

u32 BridgeTakeAutoDump()
{
    Bridge& b = state();
    const u32 limit = b.autoDumpLimit;
    b.autoDumpLimit = 0;
    return limit;
}

void BridgeSetWorldInfo(pcstr levelName, u64 gameTimeMs)
{
    Bridge& b = state();
    if (levelName == nullptr || levelName[0] == 0)
        return;

    if (b.hasLocalWorld && b.localWorld.levelName != levelName)
        resetLevelState(b);

    b.localWorld.gameTimeMs = gameTimeMs;
    b.localWorld.levelName = levelName;
    b.hasLocalWorld = true;
    if (b.localWorld.levelName == b.targetLevel)
    {
        b.hasTargetLevel = false;
        b.targetLevel[0] = 0;
    }
}

void BridgeOnLevelStop()
{
    resetLevelState(state());
}

bool BridgeTakeLevelChange(char* out, u32 capacity)
{
    Bridge& b = state();
    if (!b.hasTargetLevel || out == nullptr || capacity == 0)
        return false;
    std::snprintf(out, capacity, "%s", b.targetLevel);
    b.hasTargetLevel = false;
    b.targetLevel[0] = 0;
    return true;
}

u64 BridgeServerGameTime()
{
    Bridge& b = state();
    if (!b.serverWorldKnown)
        return 0;
    return b.serverClockOffsetMs + b.nowMs;
}

u32 BridgePeerCount()
{
    Bridge& b = state();
    if (b.server)
        return static_cast<u32>(b.server->joinedCount());
    if (b.client && b.client->state() == coopnet::PeerState::Joined)
        return 1;
    return 0;
}

bool BridgePeerName(u32 netId, char* out, u32 capacity)
{
    Bridge& b = state();
    if (out == nullptr || capacity == 0)
        return false;
    out[0] = 0;
    for (const auto& st : b.peerStatuses)
    {
        if (st.netId == netId && !st.name.empty())
        {
            std::snprintf(out, capacity, "%s", st.name.c_str());
            return true;
        }
    }
    if (b.server == nullptr)
        return false;

    const std::string name = b.server->nameOfNetId(netId);
    if (name.empty())
        return false;
    std::snprintf(out, capacity, "%s", name.c_str());
    return true;
}

pcstr BridgeStatus()
{
    return state().status;
}

u32 BridgeLocalNetId()
{
    Bridge& b = state();
    if (b.server)
        return kHostNetId;
    if (b.client && b.client->state() == coopnet::PeerState::Joined)
        return b.client->netId();
    return 0;
}

pcstr BridgeLocalPlayerName()
{
    return state().playerName;
}

u8 BridgeLocalSlot()
{
    Bridge& b = state();
    if (b.server)
        return 0;
    return b.localStatus.slot;
}

void BridgeSetLocalStatus(float health, bool downed, pcstr skinVisual)
{
    Bridge& b = state();
    const float clampedHp = health < 0.f ? 0.f : (health > 1.f ? 1.f : health);
    const std::uint8_t downedByte = downed ? 1 : 0;
    const std::string nextSkin = (skinVisual != nullptr) ? skinVisual : b.localStatus.skinVisual;

    if (std::abs(b.localStatus.health - clampedHp) > 0.01f ||
        b.localStatus.downed != downedByte ||
        b.localStatus.skinVisual != nextSkin)
    {
        b.localStatus.health = clampedHp;
        b.localStatus.downed = downedByte;
        if (nextSkin.size() <= coopnet::kMaxSkinVisualBytes)
            b.localStatus.skinVisual = nextSkin;
        b.localStatusDirty = true;
    }
}

u32 BridgeGetPeerStatuses(RemotePeerStatus* out, u32 capacity)
{
    Bridge& b = state();
    if (out == nullptr || capacity == 0)
        return 0;

    u32 written = 0;
    for (const auto& st : b.peerStatuses)
    {
        if (written >= capacity)
            break;
        RemotePeerStatus& dst = out[written++];
        dst = RemotePeerStatus{};
        dst.netId = st.netId;
        dst.slot = st.slot;
        dst.health = st.health;
        dst.downed = (st.downed != 0);
        std::snprintf(dst.name, sizeof(dst.name), "%s", st.name.c_str());
        std::snprintf(dst.skinVisual, sizeof(dst.skinVisual), "%s", st.skinVisual.c_str());
    }
    return written;
}

bool BridgeGetPeerStatus(u32 netId, RemotePeerStatus* out)
{
    Bridge& b = state();
    if (netId == 0 || out == nullptr)
        return false;
    for (const auto& st : b.peerStatuses)
    {
        if (st.netId == netId)
        {
            *out = RemotePeerStatus{};
            out->netId = st.netId;
            out->slot = st.slot;
            out->health = st.health;
            out->downed = (st.downed != 0);
            std::snprintf(out->name, sizeof(out->name), "%s", st.name.c_str());
            std::snprintf(out->skinVisual, sizeof(out->skinVisual), "%s", st.skinVisual.c_str());
            return true;
        }
    }
    return false;
}

bool BridgeSendEvent(u8 opcode, const void* payload, u32 payloadLen)
{
    Bridge& b = state();
    if (payloadLen > kCoopEventPayloadMax)
        return false;
    if (payloadLen > 0 && payload == nullptr)
        return false;

    coopnet::CoopEvent ev;
    ev.opcode = opcode;
    if (payloadLen > 0)
    {
        const auto* bytes = static_cast<const std::uint8_t*>(payload);
        ev.payload.assign(bytes, bytes + payloadLen);
    }

    if (b.client)
    {
        if (b.client->state() != coopnet::PeerState::Joined)
            return false;
        ev.senderNetId = b.client->netId();
        std::vector<std::uint8_t> wire;
        if (!coopnet::encodeCoopEvent(ev, wire))
            return false;
        return b.client->send(coopnet::Channel::Control, wire);
    }

    if (b.server)
    {
        ev.senderNetId = kHostNetId;
        std::vector<std::uint8_t> wire;
        if (!coopnet::encodeCoopEvent(ev, wire))
            return false;
        b.server->broadcast(coopnet::Channel::Control, wire);
        return true;
    }

    return false;
}

bool BridgeTakeEvent(CoopScriptEvent* out)
{
    Bridge& b = state();
    if (out == nullptr || b.incomingEvents.empty())
        return false;
    const coopnet::CoopEvent& front = b.incomingEvents.front();
    *out = CoopScriptEvent{};
    out->opcode = front.opcode;
    out->senderNetId = front.senderNetId;
    const u32 len = static_cast<u32>(front.payload.size());
    out->payloadLen = len <= kCoopEventPayloadMax ? len : kCoopEventPayloadMax;
    if (out->payloadLen > 0)
        std::memcpy(out->payload, front.payload.data(), out->payloadLen);
    out->payload[out->payloadLen] = 0;
    b.incomingEvents.pop_front();
    return true;
}

bool BridgePunchPeer(pcstr host, u16 port)
{
    Bridge& b = state();
    if (!b.socket || !host || !host[0] || port == 0)
        return false;

    coopnet::Endpoint ep;
    if (xr_stricmp(host, "localhost") == 0)
        ep = coopnet::Endpoint::loopback(port);
    else if (!coopnet::Endpoint::parse(host, port, ep))
        return false;

    std::vector<std::uint8_t> punch;
    coopnet::encodePunchProbe(kBuildHash, punch);
    b.socket->sendTo(ep, punch.data(), punch.size());

    const u32 expires = b.nowMs + 10000;
    for (auto& existing : b.punchTargets)
    {
        if (existing.endpoint == ep)
        {
            existing.expiresAtMs = expires;
            existing.lastSentMs = b.nowMs;
            return true;
        }
    }
    b.punchTargets.push_back({ ep, expires, b.nowMs });
    return true;
}

bool BridgeDiscoverPublicEndpoint(pcstr stunIp, u16 stunPort,
    char* outEndpoint, u32 capacity, u32 timeoutMs)
{
    if (!stunIp || !stunIp[0] || stunPort == 0 || !outEndpoint || capacity == 0)
        return false;
    outEndpoint[0] = 0;

    coopnet::NetworkScope netScope;
    if (!netScope.ok())
        return false;

    coopnet::Endpoint mapped{};
    if (!coopnet::discoverPublicEndpoint(stunIp, stunPort, 0, mapped,
            timeoutMs > 0 ? timeoutMs : 1500))
        return false;

    std::snprintf(outEndpoint, capacity, "%s", mapped.toString().c_str());
    return true;
}
} // namespace coop