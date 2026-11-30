using System;

namespace Aaru.Images;

public partial class Cso
{
    static ReadOnlySpan<byte> ISO9660_HEADER => new byte[] { 0x01, 0x43, 0x44, 0x30, 0x30, 0x31, 0x01, };
    static ReadOnlySpan<byte> PSP_GAME_SYSTEM_ID => "PSP GAME"u8;
    static ReadOnlySpan<byte> PLAYSTATION => "PLAYSTATION"u8;
    static ReadOnlySpan<byte> BeginExtendedArea => "BEA01"u8;
    static ReadOnlySpan<byte> Nsr02 => "NSR02"u8;
    static ReadOnlySpan<byte> Nsr03 => "NSR03"u8;
    static ReadOnlySpan<byte> TerminatingExtendedArea => "TEA01"u8;
    const uint CSO_MAGIC = 0x4F534943; // "CISO" little-endian
    const uint ZSO_MAGIC = 0x4F53495A; // "ZISO" little-endian
    const uint ISO_LOGICAL_SECTOR_SIZE = 2048;
    const int HEADER_LENGTH = 24;
    const uint PLAIN_FLAG = 0x8000_0000;
    const int MAX_BLOCK_SIZE = 1 << 24;
    const int BLOCK_CACHE_SIZE = 16;
}