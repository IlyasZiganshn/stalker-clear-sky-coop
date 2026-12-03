#include "coopnet/nat_punch.h"

#include <chrono>
#include <cstring>
#include <thread>

namespace coopnet {

namespace {

constexpr std::uint16_t kStunBindingRequest = 0x0001;
constexpr std::uint16_t kStunBindingSuccess = 0x0101;
constexpr std::uint32_t kStunMagicCookie = 0x2112A442u;
constexpr std::uint16_t kAttrMappedAddress = 0x0001;
constexpr std::uint16_t kAttrXorMappedAddress = 0x0020;

void putBe16(std::uint8_t* out, std::uint16_t v) {
    out[0] = static_cast<std::uint8_t>((v >> 8) & 0xFF);
    out[1] = static_cast<std::uint8_t>(v & 0xFF);
}

void putBe32(std::uint8_t* out, std::uint32_t v) {
    out[0] = static_cast<std::uint8_t>((v >> 24) & 0xFF);
    out[1] = static_cast<std::uint8_t>((v >> 16) & 0xFF);
    out[2] = static_cast<std::uint8_t>((v >> 8) & 0xFF);
    out[3] = static_cast<std::uint8_t>(v & 0xFF);
}

std::uint16_t getBe16(const std::uint8_t* in) {
    return static_cast<std::uint16_t>((static_cast<std::uint16_t>(in[0]) << 8) |
                                      static_cast<std::uint16_t>(in[1]));
}

std::uint32_t getBe32(const std::uint8_t* in) {
    return (static_cast<std::uint32_t>(in[0]) << 24) |
           (static_cast<std::uint32_t>(in[1]) << 16) |
           (static_cast<std::uint32_t>(in[2]) << 8) |
           static_cast<std::uint32_t>(in[3]);
}

void putLe32(std::uint8_t* out, std::uint32_t v) {
    out[0] = static_cast<std::uint8_t>(v & 0xFF);
    out[1] = static_cast<std::uint8_t>((v >> 8) & 0xFF);
    out[2] = static_cast<std::uint8_t>((v >> 16) & 0xFF);
    out[3] = static_cast<std::uint8_t>((v >> 24) & 0xFF);
}

std::uint32_t getLe32(const std::uint8_t* in) {
    return static_cast<std::uint32_t>(in[0]) |
           (static_cast<std::uint32_t>(in[1]) << 8) |
           (static_cast<std::uint32_t>(in[2]) << 16) |
           (static_cast<std::uint32_t>(in[3]) << 24);
}

}  // namespace

void encodePunchProbe(std::uint32_t token, std::vector<std::uint8_t>& out) {
    out.resize(kPunchProbeSize);
    out[0] = kPunchProbeType;
    out[1] = 'P';
    out[2] = 'N';
    out[3] = 'C';
    putLe32(out.data() + 4, token);
}

bool isPunchProbe(const std::uint8_t* data, std::size_t size) {
    return data != nullptr && size == kPunchProbeSize &&
           data[0] == kPunchProbeType && data[1] == 'P' && data[2] == 'N' &&
           data[3] == 'C';
}

bool decodePunchProbe(const std::uint8_t* data, std::size_t size,
                      std::uint32_t& tokenOut) {
    if (!isPunchProbe(data, size)) {
        return false;
    }
    tokenOut = getLe32(data + 4);
    return true;
}

std::vector<std::uint8_t> buildStunBindingRequest(
    const std::array<std::uint8_t, 12>& txId) {
    std::vector<std::uint8_t> packet(20, 0);
    putBe16(packet.data(), kStunBindingRequest);
    putBe16(packet.data() + 2, 0);  // attribute length
    putBe32(packet.data() + 4, kStunMagicCookie);
    std::memcpy(packet.data() + 8, txId.data(), txId.size());
    return packet;
}

bool parseStunBindingResponse(const std::uint8_t* data, std::size_t size,
                              const std::array<std::uint8_t, 12>& expectedTxId,
                              Endpoint& outMapped) {
    if (data == nullptr || size < 20) {
        return false;
    }
    const std::uint16_t msgType = getBe16(data);
    const std::uint16_t attrLen = getBe16(data + 2);
    const std::uint32_t cookie = getBe32(data + 4);
    if (msgType != kStunBindingSuccess || cookie != kStunMagicCookie) {
        return false;
    }
    if (std::memcmp(data + 8, expectedTxId.data(), expectedTxId.size()) != 0) {
        return false;
    }
    if (20u + static_cast<std::size_t>(attrLen) > size) {
        return false;
    }

    Endpoint fallbackMapped;
    bool hasFallback = false;

    std::size_t pos = 20;
    const std::size_t end = 20u + static_cast<std::size_t>(attrLen);
    while (pos + 4 <= end) {
        const std::uint16_t attrType = getBe16(data + pos);
        const std::uint16_t len = getBe16(data + pos + 2);
        const std::size_t valuePos = pos + 4;
        const std::size_t padded = (static_cast<std::size_t>(len) + 3u) & ~std::size_t{3u};
        if (valuePos + len > end) {
            return false;
        }
        if ((attrType == kAttrXorMappedAddress || attrType == kAttrMappedAddress) &&
            len >= 8 && data[valuePos + 1] == 0x01) {
            std::uint16_t port = getBe16(data + valuePos + 2);
            std::uint32_t addr = getBe32(data + valuePos + 4);
            if (attrType == kAttrXorMappedAddress) {
                port ^= static_cast<std::uint16_t>(kStunMagicCookie >> 16);
                addr ^= kStunMagicCookie;
                outMapped.port = port;
                outMapped.address = addr;
                return true;
            } else {
                fallbackMapped.port = port;
                fallbackMapped.address = addr;
                hasFallback = true;
            }
        }
        pos = valuePos + padded;
    }

    if (hasFallback) {
        outMapped = fallbackMapped;
        return true;
    }
    return false;
}

bool discoverPublicEndpoint(const std::string& stunIp, std::uint16_t stunPort,
                            std::uint16_t localBindPort, Endpoint& outMapped,
                            std::uint32_t timeoutMs) {
    Endpoint stunServer;
    if (!Endpoint::parse(stunIp, stunPort, stunServer)) {
        return false;
    }

    UdpSocket sock;
    if (!sock.open(localBindPort)) {
        return false;
    }

    const std::array<std::uint8_t, 12> txId = {
        0x43, 0x53, 0x4B, 0x59, 0x4E, 0x41, 0x54, 0x31, 0x20, 0x26, 0x05, 0x01};
    const std::vector<std::uint8_t> req = buildStunBindingRequest(txId);
    if (!sock.sendTo(stunServer, req.data(), req.size())) {
        return false;
    }

    const auto deadline =
        std::chrono::steady_clock::now() + std::chrono::milliseconds(timeoutMs);
    std::uint8_t buf[512];
    std::uint32_t lastSendMs = 0;
    const auto start = std::chrono::steady_clock::now();

    while (std::chrono::steady_clock::now() < deadline) {
        Endpoint from;
        const std::int32_t n = sock.receiveFrom(buf, sizeof(buf), from);
        if (n > 0) {
            if (parseStunBindingResponse(buf, static_cast<std::size_t>(n), txId,
                                         outMapped)) {
                return true;
            }
        }
        const auto elapsedMs = static_cast<std::uint32_t>(
            std::chrono::duration_cast<std::chrono::milliseconds>(
                std::chrono::steady_clock::now() - start)
                .count());
        if (elapsedMs - lastSendMs >= 250) {
            sock.sendTo(stunServer, req.data(), req.size());
            lastSendMs = elapsedMs;
        }
        std::this_thread::sleep_for(std::chrono::milliseconds(10));
    }
    return false;
}

}  // namespace coopnet
