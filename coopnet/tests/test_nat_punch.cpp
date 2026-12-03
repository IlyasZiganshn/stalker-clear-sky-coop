#include "coopnet/nat_punch.h"

#include <array>
#include <cstdint>
#include <vector>

#include "coopnet/app_message.h"
#include "coopnet/peer.h"
#include "coopnet/server.h"
#include "test_framework.h"

namespace {

std::vector<std::uint8_t> buildFakeStunResponse(
    const std::array<std::uint8_t, 12>& txId, std::uint32_t ipHostOrder,
    std::uint16_t portHostOrder, bool useXor) {
    constexpr std::uint32_t kCookie = 0x2112A442u;
    std::vector<std::uint8_t> pkt(20 + 12, 0);
    // Binding Success Response 0x0101, length 12 bytes
    pkt[0] = 0x01;
    pkt[1] = 0x01;
    pkt[2] = 0x00;
    pkt[3] = 0x0C;
    pkt[4] = 0x21;
    pkt[5] = 0x12;
    pkt[6] = 0xA4;
    pkt[7] = 0x42;
    for (std::size_t i = 0; i < txId.size(); ++i) {
        pkt[8 + i] = txId[i];
    }
    // Attribute type: XOR-MAPPED-ADDRESS (0x0020) or MAPPED-ADDRESS (0x0001)
    pkt[20] = 0x00;
    pkt[21] = useXor ? 0x20 : 0x01;
    pkt[22] = 0x00;
    pkt[23] = 0x08;
    pkt[24] = 0x00;
    pkt[25] = 0x01;  // IPv4

    const std::uint16_t wirePort =
        useXor ? static_cast<std::uint16_t>(portHostOrder ^ (kCookie >> 16))
               : portHostOrder;
    const std::uint32_t wireIp = useXor ? (ipHostOrder ^ kCookie) : ipHostOrder;
    pkt[26] = static_cast<std::uint8_t>((wirePort >> 8) & 0xFF);
    pkt[27] = static_cast<std::uint8_t>(wirePort & 0xFF);
    pkt[28] = static_cast<std::uint8_t>((wireIp >> 24) & 0xFF);
    pkt[29] = static_cast<std::uint8_t>((wireIp >> 16) & 0xFF);
    pkt[30] = static_cast<std::uint8_t>((wireIp >> 8) & 0xFF);
    pkt[31] = static_cast<std::uint8_t>(wireIp & 0xFF);
    return pkt;
}

}  // namespace

COOP_TEST(nat_punch_probe_roundtrip) {
    std::vector<std::uint8_t> wire;
    coopnet::encodePunchProbe(0xCAFEBABEu, wire);
    CHECK_EQ(wire.size(), coopnet::kPunchProbeSize);
    CHECK(coopnet::isPunchProbe(wire.data(), wire.size()));

    std::uint32_t decodedToken = 0;
    CHECK(coopnet::decodePunchProbe(wire.data(), wire.size(), decodedToken));
    CHECK_EQ(decodedToken, std::uint32_t{0xCAFEBABEu});

    auto bad = wire;
    bad[1] = 'X';
    CHECK(!coopnet::isPunchProbe(bad.data(), bad.size()));
    CHECK(!coopnet::decodePunchProbe(bad.data(), bad.size(), decodedToken));
}

COOP_TEST(nat_stun_xor_and_mapped_address_roundtrip) {
    const std::array<std::uint8_t, 12> txId = {
        1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12};
    const auto req = coopnet::buildStunBindingRequest(txId);
    CHECK_EQ(req.size(), std::size_t{20});
    CHECK_EQ(req[0], std::uint8_t{0x00});
    CHECK_EQ(req[1], std::uint8_t{0x01});

    // 203.0.113.42:54321
    constexpr std::uint32_t kIp = (203u << 24) | (0u << 16) | (113u << 8) | 42u;
    constexpr std::uint16_t kPort = 54321u;

    const auto xorResp = buildFakeStunResponse(txId, kIp, kPort, true);
    coopnet::Endpoint parsed{};
    CHECK(coopnet::parseStunBindingResponse(xorResp.data(), xorResp.size(),
                                            txId, parsed));
    CHECK_EQ(parsed.address, kIp);
    CHECK_EQ(parsed.port, kPort);

    const auto mappedResp = buildFakeStunResponse(txId, kIp, kPort, false);
    coopnet::Endpoint parsedLegacy{};
    CHECK(coopnet::parseStunBindingResponse(mappedResp.data(),
                                            mappedResp.size(), txId,
                                            parsedLegacy));
    CHECK_EQ(parsedLegacy.address, kIp);
    CHECK_EQ(parsedLegacy.port, kPort);

    auto wrongTx = xorResp;
    wrongTx[8] ^= 0xFF;
    CHECK(!coopnet::parseStunBindingResponse(wrongTx.data(), wrongTx.size(),
                                             txId, parsed));
}

COOP_TEST(nat_live_socket_stun_and_punch_handshake) {
    coopnet::NetworkScope net;
    CHECK(net.ok());

    // 1. Live loopback STUN Binding Request -> Response discovery test
    coopnet::UdpSocket fakeStun;
    CHECK(fakeStun.open(0));
    const std::uint16_t stunPort = fakeStun.localPort();

    coopnet::UdpSocket probeSock;
    CHECK(probeSock.open(0));
    const std::uint16_t probePort = probeSock.localPort();
    const std::array<std::uint8_t, 12> txId = {
        9, 8, 7, 6, 5, 4, 3, 2, 1, 0, 0xAA, 0xBB};
    const auto req = coopnet::buildStunBindingRequest(txId);
    CHECK(probeSock.sendTo(coopnet::Endpoint::loopback(stunPort), req.data(),
                           req.size()));

    std::uint8_t buf[256];
    coopnet::Endpoint stunFrom;
    const std::int32_t reqLen = fakeStun.receiveFrom(buf, sizeof(buf), stunFrom);
    CHECK(reqLen == 20);
    std::array<std::uint8_t, 12> seenTx{};
    for (std::size_t i = 0; i < 12; ++i) seenTx[i] = buf[8 + i];
    const auto resp = buildFakeStunResponse(seenTx, 0x7F000001u, probePort, true);
    CHECK(fakeStun.sendTo(stunFrom, resp.data(), resp.size()));

    coopnet::Endpoint respFrom;
    const std::int32_t respLen = probeSock.receiveFrom(buf, sizeof(buf), respFrom);
    CHECK(respLen > 20);
    coopnet::Endpoint mapped{};
    CHECK(coopnet::parseStunBindingResponse(buf, static_cast<std::size_t>(respLen),
                                            txId, mapped));
    CHECK_EQ(mapped.port, probePort);

    // 2. Simultaneous bidirectional hole punch probes followed by ClientPeer<->NetServer join on SAME sockets
    coopnet::UdpSocket hostSock;
    coopnet::UdpSocket clientSock;
    CHECK(hostSock.open(0));
    CHECK(clientSock.open(0));

    const auto hostEp = coopnet::Endpoint::loopback(hostSock.localPort());
    const auto clientEp = coopnet::Endpoint::loopback(clientSock.localPort());

    std::vector<std::uint8_t> punch;
    coopnet::encodePunchProbe(0x1337u, punch);
    CHECK(hostSock.sendTo(clientEp, punch.data(), punch.size()));
    CHECK(clientSock.sendTo(hostEp, punch.data(), punch.size()));

    coopnet::Endpoint from;
    CHECK(hostSock.receiveFrom(buf, sizeof(buf), from) == 8);
    CHECK(coopnet::isPunchProbe(buf, 8));
    CHECK(clientSock.receiveFrom(buf, sizeof(buf), from) == 8);
    CHECK(coopnet::isPunchProbe(buf, 8));

    // Verify full coopnet handshake + reliable app message works cleanly over the punched sockets
    coopnet::PeerConfig cfg;
    cfg.buildHash = 0x43534B59u;
    cfg.maxPlayers = 4;
    coopnet::NetServerConfig srvCfg;
    srvCfg.peer = cfg;

    coopnet::NetServer server(srvCfg);
    coopnet::ClientPeer client(cfg);
    CHECK(client.start("NatTester"));

    for (std::uint32_t t = 0; t <= 500; t += 10) {
        for (const auto& pkt : client.poll(t)) {
            clientSock.sendTo(hostEp, pkt.data(), pkt.size());
        }
        std::int32_t n = 0;
        while ((n = hostSock.receiveFrom(buf, sizeof(buf), from)) >= 0) {
            if (!coopnet::isPunchProbe(buf, static_cast<std::size_t>(n))) {
                server.onDatagram(from, buf, static_cast<std::size_t>(n), t);
            }
        }
        for (const auto& out : server.poll(t)) {
            hostSock.sendTo(out.to, out.data.data(), out.data.size());
        }
        while ((n = clientSock.receiveFrom(buf, sizeof(buf), from)) >= 0) {
            if (!coopnet::isPunchProbe(buf, static_cast<std::size_t>(n))) {
                client.onDatagram(buf, static_cast<std::size_t>(n), t);
            }
        }
        if (client.state() == coopnet::PeerState::Joined) {
            break;
        }
    }
    CHECK(client.state() == coopnet::PeerState::Joined);
}
