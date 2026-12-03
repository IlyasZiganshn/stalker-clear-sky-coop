#pragma once

#include <array>
#include <cstddef>
#include <cstdint>
#include <string>
#include <vector>

#include "coopnet/net.h"

namespace coopnet {

// UDP NAT traversal & hole-punching helpers sharing the coopnet game socket.
constexpr std::uint8_t kPunchProbeType = 0x18;
constexpr std::size_t kPunchProbeSize = 8;

// Encodes/decodes an 8-byte bidirectional NAT hole-punch probe:
// [u8 0x18]['P']['N']['C'][u32 token].
void encodePunchProbe(std::uint32_t token, std::vector<std::uint8_t>& out);
bool isPunchProbe(const std::uint8_t* data, std::size_t size);
bool decodePunchProbe(const std::uint8_t* data, std::size_t size,
                      std::uint32_t& tokenOut);

// RFC 5389 STUN Binding Request / Response codecs (IPv4 XOR-MAPPED-ADDRESS and
// legacy MAPPED-ADDRESS fallback).
std::vector<std::uint8_t> buildStunBindingRequest(
    const std::array<std::uint8_t, 12>& txId);
bool parseStunBindingResponse(const std::uint8_t* data, std::size_t size,
                              const std::array<std::uint8_t, 12>& expectedTxId,
                              Endpoint& outMapped);

// Queries a STUN server (numeric IPv4 + UDP port) over a temporary socket or a
// caller-provided local UDP port to learn the external NAT-mapped endpoint.
bool discoverPublicEndpoint(const std::string& stunIp, std::uint16_t stunPort,
                            std::uint16_t localBindPort, Endpoint& outMapped,
                            std::uint32_t timeoutMs = 1500);

}  // namespace coopnet
