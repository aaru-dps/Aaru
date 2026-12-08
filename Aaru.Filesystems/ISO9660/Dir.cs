// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Dir.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : ISO9660 filesystem plugin.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// In the loving memory of Facunda "Tata" Suárez Domínguez, R.I.P. 2019/07/24
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;

namespace Aaru.Filesystems;

public sealed partial class ISO9660
{
    Dictionary<string, Dictionary<string, DecodedDirectoryEntry>> _directoryCache;

    /// <summary>Case insensitive index of each cached directory, built the first time a name is looked up in it</summary>
    Dictionary<Dictionary<string, DecodedDirectoryEntry>, Dictionary<string, DecodedDirectoryEntry>> _directoryIndex;

    Dictionary<string, DecodedDirectoryEntry> DecodeCdiDirectory(ulong start, uint size)
    {
        Dictionary<string, DecodedDirectoryEntry> entries  = new();
        var                                       entryOff = 0;

        ErrorNumber errno = ReadSingleExtent(size, (uint)start, out byte[] data);

        if(errno != ErrorNumber.NoError) return entries;

        while(entryOff + _cdiDirectoryRecordSize < data.Length)
        {
            CdiDirectoryRecord record =
                Marshal.ByteArrayToStructureBigEndian<CdiDirectoryRecord>(data, entryOff, _cdiDirectoryRecordSize);

            if(record.length == 0)
            {
                // Skip to next sector
                if(data.Length - (entryOff / 2048 + 1) * 2048 > 0)
                {
                    entryOff = (entryOff / 2048 + 1) * 2048;

                    continue;
                }

                break;
            }

            // Special entries for current and parent directories, skip them
            if(record.name_len == 1)
            {
                if(data[entryOff + _directoryRecordSize] == 0 || data[entryOff + _directoryRecordSize] == 1)
                {
                    entryOff += record.length;

                    continue;
                }
            }

            var entry = new DecodedDirectoryEntry
            {
                Size                 = record.size,
                Filename             = _encoding.GetString(data, entryOff + _directoryRecordSize, record.name_len),
                VolumeSequenceNumber = record.volume_sequence_number,
                Timestamp            = DecodeHighSierraDateTime(record.date),
                XattrLength          = record.xattr_len,
                Extents              = []
            };

            if(record.size != 0) entry.Extents.Add((record.start_lbn, record.size));

            if(record.flags.HasFlag(CdiFileFlags.Hidden))
            {
                entry.Flags |= FileFlags.Hidden;

                continue;
            }

            int systemAreaStart = entryOff + record.name_len + _cdiDirectoryRecordSize;

            if(systemAreaStart % 2 != 0) systemAreaStart++;

            entry.CdiSystemArea =
                Marshal.ByteArrayToStructureBigEndian<CdiSystemArea>(data, systemAreaStart, _cdiSystemAreaSize);

            if(entry.CdiSystemArea.Value.attributes.HasFlag(CdiAttributes.Directory))
                entry.Flags |= FileFlags.Directory;

            if(!entry.CdiSystemArea.Value.attributes.HasFlag(CdiAttributes.Directory) || !_usePathTable)
                entries[entry.Filename] = entry;

            entryOff += record.length;
        }

        return entries;
    }

    Dictionary<string, DecodedDirectoryEntry> DecodeHighSierraDirectory(ulong start, uint size)
    {
        Dictionary<string, DecodedDirectoryEntry> entries  = new();
        var                                       entryOff = 0;

        ErrorNumber errno = ReadSingleExtent(size, (uint)start, out byte[] data);

        if(errno != ErrorNumber.NoError) return entries;

        while(entryOff + _directoryRecordSize < data.Length)
        {
            HighSierraDirectoryRecord record =
                Marshal.ByteArrayToStructureLittleEndian<HighSierraDirectoryRecord>(data,
                    entryOff,
                    _highSierraDirectoryRecordSize);

            if(record.length == 0)
            {
                // Skip to next sector
                if(data.Length - (entryOff / 2048 + 1) * 2048 > 0)
                {
                    entryOff = (entryOff / 2048 + 1) * 2048;

                    continue;
                }

                break;
            }

            // Special entries for current and parent directories, skip them
            if(record.name_len == 1)
            {
                if(data[entryOff + _directoryRecordSize] == 0 || data[entryOff + _directoryRecordSize] == 1)
                {
                    entryOff += record.length;

                    continue;
                }
            }

            var entry = new DecodedDirectoryEntry
            {
                Size                 = record.size,
                Flags                = record.flags,
                Interleave           = record.interleave,
                VolumeSequenceNumber = record.volume_sequence_number,
                Filename             = _encoding.GetString(data, entryOff + _directoryRecordSize, record.name_len),
                Timestamp            = DecodeHighSierraDateTime(record.date),
                XattrLength          = record.xattr_len,
                Extents              = []
            };

            if(record.size != 0) entry.Extents.Add((record.extent, record.size));

            if(entry.Flags.HasFlag(FileFlags.Directory) && _usePathTable)
            {
                entryOff += record.length;

                continue;
            }

            entries.TryAdd(entry.Filename, entry);

            entryOff += record.length;
        }

        if(_useTransTbl) DecodeTransTable(entries);

        return entries;
    }

    Dictionary<string, DecodedDirectoryEntry> DecodeIsoDirectory(ulong start, uint size)
    {
        Dictionary<string, DecodedDirectoryEntry> entries  = new();
        var                                       entryOff = 0;

        ErrorNumber errno = ReadSingleExtent(size, (uint)start, out byte[] data);

        if(errno != ErrorNumber.NoError) return entries;

        while(entryOff + _directoryRecordSize < data.Length)
        {
            DirectoryRecord record =
                Marshal.ByteArrayToStructureLittleEndian<DirectoryRecord>(data, entryOff, _directoryRecordSize);

            if(record.length == 0)
            {
                // Skip to next sector
                if(data.Length - (entryOff / 2048 + 1) * 2048 > 0)
                {
                    entryOff = (entryOff / 2048 + 1) * 2048;

                    continue;
                }

                break;
            }

            // Special entries for current and parent directories, skip them
            if(record.name_len == 1)
            {
                if(data[entryOff + _directoryRecordSize] == 0 || data[entryOff + _directoryRecordSize] == 1)
                {
                    entryOff += record.length;

                    continue;
                }
            }

            var entry = new DecodedDirectoryEntry
            {
                Size  = record.size,
                Flags = record.flags,
                Filename = _joliet
                               ? Encoding.BigEndianUnicode.GetString(data,
                                                                     entryOff + _directoryRecordSize,
                                                                     record.name_len)
                               : _encoding.GetString(data, entryOff + _directoryRecordSize, record.name_len),
                FileUnitSize         = record.file_unit_size,
                Interleave           = record.interleave,
                VolumeSequenceNumber = record.volume_sequence_number,
                Timestamp            = DecodeIsoDateTime(record.date),
                XattrLength          = record.xattr_len,
                Extents              = []
            };

            if(record.size != 0) entry.Extents.Add((record.extent, record.size));

            if(entry.Flags.HasFlag(FileFlags.Directory) && _usePathTable)
            {
                entryOff += record.length;

                continue;
            }

            // Mac OS can use slashes, we cannot
            entry.Filename = entry.Filename.Replace('/', '\u2215');

            // Tailing '.' is only allowed on RRIP. If present it will be recreated below with the alternate name
            // Do not touch files literally named "." or ".;1", they'd become empty and break path resolution
            if(entry.Filename.Length > 1 && entry.Filename.EndsWith(".", StringComparison.Ordinal))
                entry.Filename = entry.Filename[..^1];

            if(entry.Filename.Length > 3 && entry.Filename.EndsWith(".;1", StringComparison.Ordinal))
                entry.Filename = entry.Filename[..^3] + ";1";

            // This is a legal Joliet name, different from VMS version fields, but Nero MAX incorrectly creates these filenames
            if(_joliet && entry.Filename.EndsWith(";1", StringComparison.Ordinal))
                entry.Filename = entry.Filename[..^2];

            entry.Filename = RestoreProDosName(entry.Filename);

            int systemAreaStart  = entryOff      + record.name_len + _directoryRecordSize;
            int systemAreaLength = record.length - record.name_len - _directoryRecordSize;

            if(systemAreaStart % 2 != 0)
            {
                systemAreaStart++;
                systemAreaLength--;
            }

            DecodeSystemArea(data,
                             systemAreaStart,
                             systemAreaStart + systemAreaLength,
                             ref entry,
                             out bool hasResourceFork,
                             _suspSkip);

            if(entry.RripChildLink.HasValue) ResolveRripChildLink(entry);

            // ISO 9660 does not allow '!', which starts RISC OS application names, so it was recorded as '_'
            if(entry.AcornSystemArea?.IsApplication == true && entry.Filename.StartsWith('_'))
                entry.Filename = "!" + entry.Filename[1..];

            if(entry.Flags.HasFlag(FileFlags.Associated))
            {
                // The associated file comes before the file it belongs to, which is not known yet
                if(!entries.TryGetValue(entry.Filename, out DecodedDirectoryEntry owner))
                {
                    owner = new DecodedDirectoryEntry
                    {
                        Extents              = [],
                        Size                 = 0,
                        Flags                = record.flags ^ FileFlags.Associated,
                        FileUnitSize         = 0,
                        Interleave           = 0,
                        VolumeSequenceNumber = record.volume_sequence_number,
                        Filename             = entry.Filename,
                        Timestamp            = DecodeIsoDateTime(record.date),
                        XattrLength          = 0
                    };

                    entries[entry.Filename] = owner;
                }

                // Apple extensions make associated files resource forks (GS/OS Reference, appendix C)
                if(hasResourceFork || _appleProtocol)
                    owner.ResourceFork = AppendExtent(owner.ResourceFork, entry);
                else
                    owner.AssociatedFile = AppendExtent(owner.AssociatedFile, entry);
            }
            else
            {
                if(entries.TryGetValue(entry.Filename, out DecodedDirectoryEntry existing))
                {
                    // Only an associated file came before, the attributes of the file are in this record. The owner made
                    // for it has no extents, as an empty list
                    if(existing.Extents is null or { Count: 0 })
                    {
                        entry.ResourceFork      = existing.ResourceFork;
                        entry.AssociatedFile    = existing.AssociatedFile;
                        entries[entry.Filename] = entry;

                        // The Apple extensions can be only in the record of the data fork
                        if(hasResourceFork && entry is { ResourceFork: null, AssociatedFile: not null })
                        {
                            entry.ResourceFork   = entry.AssociatedFile;
                            entry.AssociatedFile = null;
                        }
                    }
                    else
                        AppendExtent(existing, entry);
                }
                else
                    entries[entry.Filename] = entry;
            }

            entryOff += record.length;
        }

        if(_useTransTbl) DecodeTransTable(entries);

        // Relocated directories should be shown in correct place when using Rock Ridge namespace
        return _namespace == Namespace.Rrip
                   ? entries.Where(static e => !e.Value.RockRidgeRelocated)
                            .ToDictionary(static x => x.Key, static x => x.Value)
                   : entries;
    }

    /// <summary>Adds the extent of a directory record to the file it continues, or starts the file with it</summary>
    /// <returns>The file the extent was added to</returns>
    static DecodedDirectoryEntry AppendExtent(DecodedDirectoryEntry file, DecodedDirectoryEntry extent)
    {
        if(file is null) return extent;

        file.Size += extent.Size;

        if(extent.Extents?.Count > 0) file.Extents.Add(extent.Extents[0]);

        return file;
    }

    void DecodeTransTable(Dictionary<string, DecodedDirectoryEntry> entries)
    {
        KeyValuePair<string, DecodedDirectoryEntry> transTblEntry =
            entries.FirstOrDefault(static e => !e.Value.Flags.HasFlag(FileFlags.Directory) &&
                                               (e.Value.Filename.Equals("trans.tbl",
                                                                        StringComparison.CurrentCultureIgnoreCase) ||
                                                e.Value.Filename.Equals("trans.tbl;1",
                                                                        StringComparison.CurrentCultureIgnoreCase)));

        if(transTblEntry.Value == null) return;

        ErrorNumber errno = ReadWithExtents(0,
                                            (long)transTblEntry.Value.Size,
                                            transTblEntry.Value.Extents,
                                            transTblEntry.Value.XA?.signature == XA_MAGIC &&
                                            transTblEntry.Value.XA?.attributes.HasFlag(XaAttributes.Interleaved) ==
                                            true,
                                            transTblEntry.Value.XA?.filenumber ?? 0,
                                            out byte[] transTbl);

        if(errno != ErrorNumber.NoError) return;

        var mr = new MemoryStream(transTbl, 0, (int)transTblEntry.Value.Size, false);
        var sr = new StreamReader(mr, _encoding);

        string line = sr.ReadLine();

        while(line != null)
        {
            // Skip the type field and the first space
            string cutLine      = line[2..];
            int    spaceIndex   = cutLine.IndexOf(' ');
            string originalName = cutLine[..spaceIndex];
            string originalNameWithVersion;
            string newName = cutLine[(spaceIndex + 1)..].TrimStart();

            if(originalName.EndsWith(";1", StringComparison.Ordinal))
            {
                originalNameWithVersion = originalName.ToLower(CultureInfo.CurrentUICulture);
                originalName            = originalNameWithVersion[..(originalName.Length - 2)];
            }
            else
            {
                originalName            = originalName.ToLower(CultureInfo.CurrentUICulture);
                originalNameWithVersion = originalName + ";1";
            }

            // Pre-read next line
            line = sr.ReadLine();

            KeyValuePair<string, DecodedDirectoryEntry> originalEntry =
                entries.FirstOrDefault(e => !e.Value.Flags.HasFlag(FileFlags.Directory) &&
                                            (e.Value.Filename.Equals(originalName,
                                                                     StringComparison.CurrentCultureIgnoreCase) ||
                                             e.Value.Filename.Equals(originalNameWithVersion,
                                                                     StringComparison.CurrentCultureIgnoreCase)));

            originalEntry.Value.Filename = newName;
            entries.Remove(originalEntry.Key);
            entries[newName] = originalEntry.Value;
        }

        entries.Remove(transTblEntry.Key);
    }

    /// <summary>
    ///     Replaces the placeholder of a Rock Ridge relocated directory with the directory itself. As per RRIP 4.1.5.1
    ///     only the name is kept from the placeholder, all other attributes come from the "dot" entry of the moved
    ///     directory.
    /// </summary>
    void ResolveRripChildLink(DecodedDirectoryEntry entry)
    {
        uint childLba = entry.RripChildLink.Value;
        entry.RripChildLink = null;

        ErrorNumber errno = ReadSector(childLba, out byte[] childSector);

        if(errno != ErrorNumber.NoError || childSector.Length < _directoryRecordSize) return;

        DirectoryRecord childRecord =
            Marshal.ByteArrayToStructureLittleEndian<DirectoryRecord>(childSector, 0, _directoryRecordSize);

        if(childRecord.length < _directoryRecordSize || childRecord.length > childSector.Length) return;

        var dot = new DecodedDirectoryEntry
        {
            Filename = entry.Filename
        };

        int systemAreaStart  = childRecord.name_len + _directoryRecordSize;
        int systemAreaLength = childRecord.length   - childRecord.name_len - _directoryRecordSize;

        if(systemAreaStart % 2 != 0)
        {
            systemAreaStart++;
            systemAreaLength--;
        }

        DecodeSystemArea(childSector, systemAreaStart, systemAreaStart + systemAreaLength, ref dot, out _, _suspSkip);

        entry.Extents              = [(childLba, childRecord.size)];
        entry.Size                 = childRecord.size;
        entry.Flags                = childRecord.flags;
        entry.FileUnitSize         = childRecord.file_unit_size;
        entry.Interleave           = childRecord.interleave;
        entry.VolumeSequenceNumber = childRecord.volume_sequence_number;
        entry.Timestamp            = DecodeIsoDateTime(childRecord.date);
        entry.XattrLength          = childRecord.xattr_len;
        entry.XA                   = dot.XA;
        entry.PosixAttributes      = dot.PosixAttributes;
        entry.PosixAttributesOld   = dot.PosixAttributesOld;
        entry.PosixDeviceNumber    = dot.PosixDeviceNumber;
        entry.RripAccess           = dot.RripAccess;
        entry.RripAttributeChange  = dot.RripAttributeChange;
        entry.RripBackup           = dot.RripBackup;
        entry.RripCreation         = dot.RripCreation;
        entry.RripEffective        = dot.RripEffective;
        entry.RripExpiration       = dot.RripExpiration;
        entry.RripModify           = dot.RripModify;
        entry.SymbolicLink         = null;
    }

    /// <summary>Gets the size of an old Apple "BA" extension, which has no length field, or 0 if it is unknown</summary>
    static int AppleOldExtensionLength(AppleOldId id)
    {
        return id switch
               {
                   AppleOldId.ProDOS => Marshal.SizeOf<AppleProDOSOldSystemUse>(),
                   AppleOldId.TypeCreator or AppleOldId.TypeCreatorBundle => Marshal
                      .SizeOf<AppleHFSTypeCreatorSystemUse>(),
                   AppleOldId.TypeCreatorIcon or AppleOldId.TypeCreatorIconBundle => Marshal
                      .SizeOf<AppleHFSIconSystemUse>(),
                   AppleOldId.HFS => Marshal.SizeOf<AppleHFSOldSystemUse>(),
                   _              => 0
               };
    }

    /// <summary>Gets the minimum length of a SUSP or RRIP System Use entry, or 0 if the signature is not one</summary>
    static int SuspMinimumLength(ushort signature)
    {
        return signature switch
               {
                   RRIP_POSIX_ATTRIBUTES             => 36,
                   RRIP_POSIX_DEV_NO                 => 20,
                   RRIP_CHILDLINK or RRIP_PARENTLINK => 12,
                   RRIP_SPARSE                       => 12,
                   RRIP_SYMLINK or RRIP_NAME         => 5,
                   RRIP_TIMESTAMPS                   => 5,
                   RRIP_MAGIC or RRIP_RELOCATED_DIR  => 4,
                   SUSP_CONTINUATION                 => 28,
                   SUSP_REFERENCE                    => 8,
                   SUSP_INDICATOR                    => 7,
                   SUSP_SELECTOR                     => 5,
                   SUSP_PADDING or SUSP_TERMINATOR   => 4,
                   ZISO_MAGIC                        => 16,
                   AMIGA_MAGIC or AAIP_MAGIC         => 5,
                   _                                 => 0
               };
    }

    byte[] EncodeRripString(string text)
    {
        return _joliet ? Encoding.BigEndianUnicode.GetBytes(text) : _encoding.GetBytes(text);
    }

    /// <summary>Joins the components of a Rock Ridge symbolic link, a null component being the root directory</summary>
    string BuildRripSymlink(List<byte[]> components)
    {
        var link = "";

        foreach(byte[] component in components)
        {
            if(component is null)
            {
                link = "/";

                continue;
            }

            string text = _joliet ? Encoding.BigEndianUnicode.GetString(component) : _encoding.GetString(component);

            link = link.Length == 0 || link.EndsWith('/') ? link + text : link + "/" + text;
        }

        return link;
    }

    /// <summary>
    ///     Reads the number of bytes to skip at the start of every System Use Area, from the "SP" entry of the first
    ///     directory record of the root directory (SUSP 5.3), or 0 if there is none.
    /// </summary>
    byte ReadSuspSkip(ulong rootLocation)
    {
        if(ReadSector(rootLocation, out byte[] sector) != ErrorNumber.NoError ||
           sector.Length < _directoryRecordSize + 8)
            return 0;

        int spOff = _directoryRecordSize + sector[32];
        spOff += spOff % 2;

        if(spOff + 7 > sector.Length || sector[0] < spOff + 7) return 0;

        // Signature, length, version, check bytes 0xBE 0xEF and the skip length
        return BigEndianBitConverter.ToUInt16(sector, spOff)     == SUSP_INDICATOR &&
               sector[spOff + 2]                                  >= 7              &&
               BigEndianBitConverter.ToUInt16(sector, spOff + 4) == SUSP_MAGIC
                   ? sector[spOff + 6]
                   : (byte)0;
    }

    void DecodeSystemArea(byte[] data, int start, int end, ref DecodedDirectoryEntry entry, out bool hasResourceFork,
                          int suspSkip = 0)
    {
        int systemAreaOff = start;
        int skipEnd       = start + suspSkip;
        hasResourceFork = false;

        // Check for Acorn RISC OS system area (32 bytes starting with "ARCHIMEDES"), which is at the start of the System
        // Use Area, before any SUSP entries, that the "SP" entry tells to skip it
        if(end - start >= ACORN_SYSTEM_AREA_SIZE && end <= data.Length && start + 10 <= data.Length)
        {
            if(data[start]     == _acornMagic[0] &&
               data[start + 1] == _acornMagic[1] &&
               data[start + 2] == _acornMagic[2] &&
               data[start + 3] == _acornMagic[3] &&
               data[start + 4] == _acornMagic[4] &&
               data[start + 5] == _acornMagic[5] &&
               data[start + 6] == _acornMagic[6] &&
               data[start + 7] == _acornMagic[7] &&
               data[start + 8] == _acornMagic[8] &&
               data[start + 9] == _acornMagic[9])
            {
                entry.AcornSystemArea =
                    Marshal.ByteArrayToStructureLittleEndian<AcornSystemArea>(data, start, ACORN_SYSTEM_AREA_SIZE);

                // Any SUSP entries come after it
                systemAreaOff = start + ACORN_SYSTEM_AREA_SIZE;
            }
        }

        while(systemAreaOff + 2 <= end)
        {
            var systemAreaSignature = BigEndianBitConverter.ToUInt16(data, systemAreaOff);

            if(systemAreaOff + 6 + 2 > data.Length) break;

            if(BigEndianBitConverter.ToUInt16(data, systemAreaOff + 6) == XA_MAGIC) systemAreaSignature = XA_MAGIC;

            // SUSP entries start after the bytes skipped as told by "SP", but CD-ROM XA data is recorded before them
            if(systemAreaOff < skipEnd && systemAreaSignature != XA_MAGIC)
            {
                systemAreaOff = skipEnd;

                continue;
            }

            // A SUSP entry shorter than its fixed part, or past the System Use Area, means the rest is garbage, and a
            // zero length one would never advance
            int minimumLength = SuspMinimumLength(systemAreaSignature);

            if(minimumLength > 0 &&
               (data[systemAreaOff + 2] < minimumLength ||
                systemAreaOff + data[systemAreaOff + 2] > Math.Min(end, data.Length)))
                break;

            AppleCommon.FInfo fInfo;

            switch(systemAreaSignature)
            {
                case APPLE_MAGIC:
                    byte appleLength = data[systemAreaOff + 2];
                    var  appleId     = (AppleId)data[systemAreaOff + 3];

                    // Old AAIP
                    if(appleId == AppleId.ProDOS && appleLength != 7) goto case AAIP_MAGIC;

                    int appleMinimum = appleId switch
                                       {
                                           AppleId.ProDOS => Marshal.SizeOf<AppleProDOSSystemUse>(),
                                           AppleId.HFS    => Marshal.SizeOf<AppleHFSSystemUse>(),
                                           _              => 4
                                       };

                    // Shorter than what its identifier records, or past the System Use Area, the rest is garbage, and a
                    // zero length extension would never advance
                    if(appleLength < appleMinimum || systemAreaOff + appleLength > Math.Min(end, data.Length))
                    {
                        systemAreaOff = end;

                        break;
                    }

                    switch(appleId)
                    {
                        case AppleId.ProDOS:
                            AppleProDOSSystemUse appleProDosSystemUse =
                                Marshal.ByteArrayToStructureLittleEndian<AppleProDOSSystemUse>(data,
                                    systemAreaOff,
                                    Marshal.SizeOf<AppleProDOSSystemUse>());

                            entry.ProDosAuxType = appleProDosSystemUse.aux_type;
                            entry.ProDosFileType    = appleProDosSystemUse.type;

                            // GS/OS extended files keep their resource fork in the associated file too
                            hasResourceFork = true;

                            break;
                        case AppleId.HFS:
                            AppleHFSSystemUse appleHfsSystemUse =
                                Marshal.ByteArrayToStructureBigEndian<AppleHFSSystemUse>(data,
                                    systemAreaOff,
                                    Marshal.SizeOf<AppleHFSSystemUse>());

                            hasResourceFork = true;

                            fInfo = new AppleCommon.FInfo
                            {
                                fdCreator = appleHfsSystemUse.creator,
                                fdFlags   = appleHfsSystemUse.finder_flags,
                                fdType    = appleHfsSystemUse.type
                            };

                            entry.FinderInfo = fInfo;

                            break;
                    }

                    systemAreaOff += appleLength;

                    break;
                case APPLE_MAGIC_OLD:
                    var appleOldId = (AppleOldId)data[systemAreaOff + 2];

                    // These have no length field, each identifier has a fixed size that must fit in the System Use Area
                    int appleOldLength = AppleOldExtensionLength(appleOldId);

                    if(appleOldLength == 0 || systemAreaOff + appleOldLength > Math.Min(end, data.Length))
                    {
                        systemAreaOff = end;

                        break;
                    }

                    switch(appleOldId)
                    {
                        case AppleOldId.ProDOS:
                            AppleProDOSOldSystemUse appleProDosOldSystemUse =
                                Marshal.ByteArrayToStructureLittleEndian<AppleProDOSOldSystemUse>(data,
                                    systemAreaOff,
                                    Marshal.SizeOf<AppleProDOSOldSystemUse>());

                            entry.ProDosAuxType = appleProDosOldSystemUse.aux_type;
                            entry.ProDosFileType    = appleProDosOldSystemUse.type;

                            // GS/OS extended files keep their resource fork in the associated file too
                            hasResourceFork = true;

                            systemAreaOff += Marshal.SizeOf<AppleProDOSOldSystemUse>();

                            break;
                        case AppleOldId.TypeCreator:
                        case AppleOldId.TypeCreatorBundle:
                            AppleHFSTypeCreatorSystemUse appleHfsTypeCreatorSystemUse =
                                Marshal.ByteArrayToStructureBigEndian<AppleHFSTypeCreatorSystemUse>(data,
                                    systemAreaOff,
                                    Marshal.SizeOf<AppleHFSTypeCreatorSystemUse>());

                            hasResourceFork = true;

                            // Identifier 3 records a file with the bundle bit set
                            fInfo = new AppleCommon.FInfo
                            {
                                fdCreator = appleHfsTypeCreatorSystemUse.creator,
                                fdType    = appleHfsTypeCreatorSystemUse.type,
                                fdFlags = appleOldId == AppleOldId.TypeCreatorBundle
                                              ? AppleCommon.FinderFlags.kHasBundle
                                              : 0
                            };

                            entry.FinderInfo = fInfo;

                            systemAreaOff += Marshal.SizeOf<AppleHFSTypeCreatorSystemUse>();

                            break;
                        case AppleOldId.TypeCreatorIcon:
                        case AppleOldId.TypeCreatorIconBundle:
                            AppleHFSIconSystemUse appleHfsIconSystemUse =
                                Marshal.ByteArrayToStructureBigEndian<AppleHFSIconSystemUse>(data,
                                    systemAreaOff,
                                    Marshal.SizeOf<AppleHFSIconSystemUse>());

                            hasResourceFork = true;

                            // Identifier 5 records a file with the bundle bit set
                            fInfo = new AppleCommon.FInfo
                            {
                                fdCreator = appleHfsIconSystemUse.creator,
                                fdType    = appleHfsIconSystemUse.type,
                                fdFlags = appleOldId == AppleOldId.TypeCreatorIconBundle
                                              ? AppleCommon.FinderFlags.kHasBundle
                                              : 0
                            };

                            entry.FinderInfo = fInfo;
                            entry.AppleIcon  = appleHfsIconSystemUse.icon;

                            systemAreaOff += Marshal.SizeOf<AppleHFSIconSystemUse>();

                            break;
                        case AppleOldId.HFS:
                            AppleHFSOldSystemUse appleHfsSystemUse =
                                Marshal.ByteArrayToStructureBigEndian<AppleHFSOldSystemUse>(data,
                                    systemAreaOff,
                                    Marshal.SizeOf<AppleHFSOldSystemUse>());

                            hasResourceFork = true;

                            fInfo = new AppleCommon.FInfo
                            {
                                fdCreator = appleHfsSystemUse.creator,
                                fdFlags   = (AppleCommon.FinderFlags)appleHfsSystemUse.finder_flags,
                                fdType    = appleHfsSystemUse.type
                            };

                            entry.FinderInfo = fInfo;

                            systemAreaOff += Marshal.SizeOf<AppleHFSOldSystemUse>();

                            break;
                        default:
                            // Cannot continue as we don't know this structure size
                            systemAreaOff = end;

                            break;
                    }

                    break;
                case XA_MAGIC:
                    entry.XA = Marshal.ByteArrayToStructureBigEndian<CdromXa>(data,
                                                                              systemAreaOff,
                                                                              Marshal.SizeOf<CdromXa>());

                    systemAreaOff += Marshal.SizeOf<CdromXa>();

                    break;

                // Arbitrary Attribute Interchange Protocol, unrelated to the Amiga extensions despite the signature
                case AAIP_MAGIC:
                    byte alLength = data[systemAreaOff + 2];

                    // Old "AA" entries come here without the length checks of the "AL" ones
                    if(alLength < 5 || systemAreaOff + alLength > Math.Min(end, data.Length))
                    {
                        systemAreaOff = end;

                        break;
                    }

                    DecodeAaipEntry(data, systemAreaOff, alLength, entry);

                    systemAreaOff += alLength;

                    break;

                // All of these follow the SUSP indication of 2 bytes for signature 1 byte for length
                case AMIGA_MAGIC:
                    AmigaEntry amiga =
                        Marshal.ByteArrayToStructureBigEndian<AmigaEntry>(data,
                                                                          systemAreaOff,
                                                                          Marshal.SizeOf<AmigaEntry>());

                    int protectionLength = amiga.flags.HasFlag(AmigaFlags.Protection)
                                               ? Marshal.SizeOf<AmigaProtection>()
                                               : 0;

                    int asEnd      = systemAreaOff + amiga.length;
                    int commentOff = systemAreaOff + Marshal.SizeOf<AmigaEntry>() + protectionLength;

                    // The protection bits, and the comment length if any, must fit in the entry, and the comment
                    // length counts itself so it cannot be zero
                    if(commentOff > asEnd ||
                       amiga.flags.HasFlag(AmigaFlags.Comment) &&
                       (commentOff >= asEnd || data[commentOff] == 0 || commentOff + data[commentOff] > asEnd))
                    {
                        systemAreaOff = end;

                        break;
                    }

                    // Only the first "AS" entry of a record may record protection bits
                    if(protectionLength > 0 && entry.AmigaProtection is null)
                    {
                        entry.AmigaProtection =
                            Marshal.ByteArrayToStructureBigEndian<AmigaProtection>(data,
                                systemAreaOff + Marshal.SizeOf<AmigaEntry>(),
                                Marshal.SizeOf<AmigaProtection>());
                    }

                    if(amiga.flags.HasFlag(AmigaFlags.Comment))
                    {
                        // The comment length counts itself, the comment follows it
                        int commentLength = data[commentOff] - 1;

                        entry.AmigaComment ??= [];

                        var newComment = new byte[entry.AmigaComment.Length + commentLength];
                        Array.Copy(entry.AmigaComment, 0, newComment, 0, entry.AmigaComment.Length);
                        Array.Copy(data, commentOff + 1, newComment, entry.AmigaComment.Length, commentLength);

                        entry.AmigaComment = newComment;
                    }

                    systemAreaOff += amiga.length;

                    break;

                // This merely indicates the existence of RRIP extensions, we don't need it
                case RRIP_MAGIC:
                    byte rripLength = data[systemAreaOff + 2];
                    systemAreaOff += rripLength;

                    break;
                case RRIP_POSIX_ATTRIBUTES:
                    byte pxLength = data[systemAreaOff + 2];

                    switch(pxLength)
                    {
                        case >= 36 and < 44:
                            entry.PosixAttributesOld =
                                Marshal.ByteArrayToStructureLittleEndian<PosixAttributesOld>(data,
                                    systemAreaOff,
                                    Marshal.SizeOf<PosixAttributesOld>());

                            break;
                        case >= 44:
                            entry.PosixAttributes =
                                Marshal.ByteArrayToStructureLittleEndian<PosixAttributes>(data,
                                    systemAreaOff,
                                    Marshal.SizeOf<PosixAttributes>());

                            break;
                    }

                    systemAreaOff += pxLength;

                    break;
                case RRIP_POSIX_DEV_NO:
                    byte pnLength = data[systemAreaOff + 2];

                    entry.PosixDeviceNumber =
                        Marshal.ByteArrayToStructureLittleEndian<PosixDeviceNumber>(data,
                            systemAreaOff,
                            Marshal.SizeOf<PosixDeviceNumber>());

                    systemAreaOff += pnLength;

                    break;
                case RRIP_SYMLINK:
                    byte slLength = data[systemAreaOff + 2];

                    SymbolicLink sl =
                        Marshal.ByteArrayToStructureLittleEndian<SymbolicLink>(data,
                                                                               systemAreaOff,
                                                                               Marshal.SizeOf<SymbolicLink>());

                    // A previous "SL" ended the link, so this one starts a new one
                    if(!entry.RripSymlinkContinues)
                    {
                        entry.RripSymlinkComponents         = [];
                        entry.RripSymlinkComponentContinues = false;
                    }

                    int slcOff = systemAreaOff + Marshal.SizeOf<SymbolicLink>();
                    int slEnd  = Math.Min(systemAreaOff + slLength, data.Length);

                    // An "SL" can contain several component records (RRIP 4.1.3.1)
                    while(slcOff + Marshal.SizeOf<SymbolicLinkComponent>() <= slEnd)
                    {
                        SymbolicLinkComponent slc =
                            Marshal.ByteArrayToStructureLittleEndian<SymbolicLinkComponent>(data,
                                slcOff,
                                Marshal.SizeOf<SymbolicLinkComponent>());

                        int slcDataOff = slcOff + Marshal.SizeOf<SymbolicLinkComponent>();
                        int slcDataLen = Math.Min(slc.length, slEnd - slcDataOff);

                        // Null marks the root, the other special components are stored as their POSIX names
                        byte[] component;

                        if(slc.flags.HasFlag(SymlinkComponentFlags.Root) ||
                           slc.flags.HasFlag(SymlinkComponentFlags.Mountpoint))
                            component = null;
                        else if(slc.flags.HasFlag(SymlinkComponentFlags.Current))
                            component = EncodeRripString(".");
                        else if(slc.flags.HasFlag(SymlinkComponentFlags.Parent))
                            component = EncodeRripString("..");
                        else if(slc.flags.HasFlag(SymlinkComponentFlags.Networkname))
                            component = EncodeRripString(Environment.MachineName);
                        else
                        {
                            component = new byte[slcDataLen];
                            Array.Copy(data, slcDataOff, component, 0, slcDataLen);
                        }

                        if(entry.RripSymlinkComponentContinues       &&
                           component                         != null &&
                           entry.RripSymlinkComponents.Count > 0     &&
                           entry.RripSymlinkComponents[^1]   != null)
                        {
                            byte[] previous = entry.RripSymlinkComponents[^1];
                            var    joined   = new byte[previous.Length + component.Length];
                            Array.Copy(previous,  0, joined, 0,               previous.Length);
                            Array.Copy(component, 0, joined, previous.Length, component.Length);
                            entry.RripSymlinkComponents[^1] = joined;
                        }
                        else
                            entry.RripSymlinkComponents.Add(component);

                        entry.RripSymlinkComponentContinues = slc.flags.HasFlag(SymlinkComponentFlags.Continue);

                        slcOff = slcDataOff + slc.length;
                    }

                    entry.RripSymlinkContinues = sl.flags.HasFlag(SymlinkFlags.Continue);

                    // Build it every time so a link whose last "SL" is missing still has the recovered part
                    entry.SymbolicLink = BuildRripSymlink(entry.RripSymlinkComponents);

                    systemAreaOff += slLength;

                    break;
                case RRIP_NAME:
                    byte nmLength = data[systemAreaOff + 2];

                    if(_namespace != Namespace.Rrip)
                    {
                        systemAreaOff += nmLength;

                        break;
                    }

                    AlternateName alternateName =
                        Marshal.ByteArrayToStructureLittleEndian<AlternateName>(data,
                                                                                    systemAreaOff,
                                                                                    Marshal.SizeOf<AlternateName>());

                    // RRIP 4.1.4, these designate the current and parent directories, whose records already have
                    // their own names, so keep the ISO 9660 one instead of an empty name
                    if(alternateName.flags.HasFlag(AlternateNameFlags.Current) ||
                       alternateName.flags.HasFlag(AlternateNameFlags.Parent))
                    {
                        entry.RockRidgeAlternateName = null;
                        systemAreaOff                += nmLength;

                        break;
                    }

                    byte[] nm;

                    if(alternateName.flags.HasFlag(AlternateNameFlags.Networkname))
                    {
                        nm = _joliet
                                 ? Encoding.BigEndianUnicode.GetBytes(Environment.MachineName)
                                 : _encoding.GetBytes(Environment.MachineName);
                    }
                    else
                    {
                        nm = new byte[nmLength - Marshal.SizeOf<AlternateName>()];

                        Array.Copy(data, systemAreaOff + Marshal.SizeOf<AlternateName>(), nm, 0, nm.Length);
                    }

                    entry.RockRidgeAlternateName ??= [];

                    var newNm = new byte[entry.RockRidgeAlternateName.Length + nm.Length];
                    Array.Copy(entry.RockRidgeAlternateName, 0, newNm, 0, entry.RockRidgeAlternateName.Length);
                    Array.Copy(nm,                           0, newNm, entry.RockRidgeAlternateName.Length, nm.Length);

                    entry.RockRidgeAlternateName = newNm;

                    if(!alternateName.flags.HasFlag(AlternateNameFlags.Continue))
                    {
                        // An empty alternate name cannot be used, so the ISO 9660 one stays
                        if(entry.RockRidgeAlternateName.Length > 0)
                        {
                            entry.Filename = _joliet
                                                 ? Encoding.BigEndianUnicode.GetString(entry.RockRidgeAlternateName)
                                                 : _encoding.GetString(entry.RockRidgeAlternateName);
                        }

                        entry.RockRidgeAlternateName = null;
                    }

                    systemAreaOff += nmLength;

                    break;
                case RRIP_CHILDLINK:
                    byte clLength = data[systemAreaOff + 2];

                    // If we are not in Rock Ridge namespace, or we are using the Path Table, skip it
                    if(_namespace != Namespace.Rrip || _usePathTable)
                    {
                        systemAreaOff += clLength;

                        break;
                    }

                    ChildLink cl =
                        Marshal.ByteArrayToStructureLittleEndian<ChildLink>(data,
                                                                            systemAreaOff,
                                                                            Marshal.SizeOf<ChildLink>());

                    // Resolved once the whole system use area has been decoded, see ResolveRripChildLink
                    entry.RripChildLink = cl.child_dir_lba;

                    systemAreaOff += clLength;

                    break;
                case RRIP_PARENTLINK:
                    // SKip, we don't need it
                    byte plLength = data[systemAreaOff + 2];
                    systemAreaOff += plLength;

                    break;
                case RRIP_RELOCATED_DIR:
                    byte reLength = data[systemAreaOff + 2];
                    systemAreaOff += reLength;

                    entry.RockRidgeRelocated = true;

                    break;
                case RRIP_TIMESTAMPS:
                    byte tfLength = data[systemAreaOff + 2];

                    Timestamps timestamps =
                        Marshal.ByteArrayToStructureLittleEndian<Timestamps>(data,
                                                                             systemAreaOff,
                                                                             Marshal.SizeOf<Timestamps>());

                    int tfOff = systemAreaOff + Marshal.SizeOf<Timestamps>();
                    int tfLen = timestamps.flags.HasFlag(TimestampFlags.LongFormat) ? 17 : 7;

                    int tfCount =
                        BitOperations.PopCount((uint)(timestamps.flags & ~TimestampFlags.LongFormat));

                    // The flags announce more timestamps than the field holds
                    if(Marshal.SizeOf<Timestamps>() + tfCount * tfLen > tfLength)
                    {
                        systemAreaOff = end;

                        break;
                    }

                    if(timestamps.flags.HasFlag(TimestampFlags.Creation))
                    {
                        entry.RripCreation = new byte[tfLen];
                        Array.Copy(data, tfOff, entry.RripCreation, 0, tfLen);
                        tfOff += tfLen;
                    }

                    if(timestamps.flags.HasFlag(TimestampFlags.Modification))
                    {
                        entry.RripModify = new byte[tfLen];
                        Array.Copy(data, tfOff, entry.RripModify, 0, tfLen);
                        tfOff += tfLen;
                    }

                    if(timestamps.flags.HasFlag(TimestampFlags.Access))
                    {
                        entry.RripAccess = new byte[tfLen];
                        Array.Copy(data, tfOff, entry.RripAccess, 0, tfLen);
                        tfOff += tfLen;
                    }

                    if(timestamps.flags.HasFlag(TimestampFlags.AttributeChange))
                    {
                        entry.RripAttributeChange = new byte[tfLen];
                        Array.Copy(data, tfOff, entry.RripAttributeChange, 0, tfLen);
                        tfOff += tfLen;
                    }

                    if(timestamps.flags.HasFlag(TimestampFlags.Backup))
                    {
                        entry.RripBackup = new byte[tfLen];
                        Array.Copy(data, tfOff, entry.RripBackup, 0, tfLen);
                        tfOff += tfLen;
                    }

                    if(timestamps.flags.HasFlag(TimestampFlags.Expiration))
                    {
                        entry.RripExpiration = new byte[tfLen];
                        Array.Copy(data, tfOff, entry.RripExpiration, 0, tfLen);
                        tfOff += tfLen;
                    }

                    if(timestamps.flags.HasFlag(TimestampFlags.Effective))
                    {
                        entry.RripEffective = new byte[tfLen];
                        Array.Copy(data, tfOff, entry.RripEffective, 0, tfLen);
                    }

                    systemAreaOff += tfLength;

                    break;
                case RRIP_SPARSE:
                    byte sfLength = data[systemAreaOff + 2];

                    // RRIP 1.12 records a 64-bit size and the depth of the first index block
                    if(sfLength >= Marshal.SizeOf<SparseFile>())
                    {
                        SparseFile sf =
                            Marshal.ByteArrayToStructureLittleEndian<SparseFile>(data,
                                systemAreaOff,
                                Marshal.SizeOf<SparseFile>());

                        entry.RripSparseSize  = (ulong)sf.virtual_size_high << 32 | sf.virtual_size_low;
                        entry.RripSparseDepth = sf.table_depth;
                    }

                    // RRIP 1.10 records a 32-bit size, so the first index block is always for the high order byte
                    else
                    {
                        entry.RripSparseSize  = BitConverter.ToUInt32(data, systemAreaOff + 4);
                        entry.RripSparseDepth = SPARSE_RRIP110_DEPTH;
                    }

                    systemAreaOff += sfLength;

                    break;
                case SUSP_CONTINUATION:
                    byte ceLength = data[systemAreaOff + 2];

                    ContinuationArea ca =
                        Marshal.ByteArrayToStructureLittleEndian<ContinuationArea>(data,
                            systemAreaOff,
                            Marshal.SizeOf<ContinuationArea>());

                    // The continuation area can start anywhere in its block, so the extent must reach its end
                    ErrorNumber errno = ReadWithExtents(ca.offset,
                                                        ca.ca_length,
                                                        [(ca.block, ca.offset + ca.ca_length)],
                                                        false,
                                                        0,
                                                        out byte[] caData);

                    if(errno == ErrorNumber.NoError && caData.Length > 0)
                    {
                        // Keep a resource fork already found before the continuation area
                        DecodeSystemArea(caData, 0, caData.Length, ref entry, out bool continuedResourceFork);
                        hasResourceFork |= continuedResourceFork;
                    }

                    systemAreaOff += ceLength;

                    break;
                case SUSP_PADDING:
                    // Just padding, skip
                    byte pdLength = data[systemAreaOff + 2];
                    systemAreaOff += pdLength;

                    break;
                case SUSP_INDICATOR:
                    // Only to be found on CURRENT entry of root directory
                    byte spLength = data[systemAreaOff + 2];
                    systemAreaOff += spLength;

                    break;
                case SUSP_TERMINATOR:
                    // Not seen on the wild, ends the System Use entries of this record
                    systemAreaOff = end;

                    break;
                case SUSP_REFERENCE:
                    // Only to be found on CURRENT entry of root directory
                    byte erLength = data[systemAreaOff + 2];
                    systemAreaOff += erLength;

                    break;
                case SUSP_SELECTOR:
                    // Only to be found on CURRENT entry of root directory
                    byte esLength = data[systemAreaOff + 2];
                    systemAreaOff += esLength;

                    break;
                case ZISO_MAGIC:
                    byte zfLength = data[systemAreaOff + 2];

                    ZisofsEntry zf =
                        Marshal.ByteArrayToStructureLittleEndian<ZisofsEntry>(data,
                                                                              systemAreaOff,
                                                                              Marshal.SizeOf<ZisofsEntry>());

                    // Only support "pz" (paged zlib) algorithm
                    if(zf.algorithm == ZISO_PAGED_ZLIB) entry.Zisofs = zf;

                    systemAreaOff += zfLength;

                    break;
                default:
                    // Cannot continue as we don't know this structure size
                    systemAreaOff = end;

                    break;
            }
        }
    }

    IEnumerable<PathTableEntryInternal> GetPathTableEntries(string path)
    {
        IEnumerable<PathTableEntryInternal> tableEntries;

        if(path is "" or "/")
            tableEntries = _pathTable.Where(p => p.Parent == 1 && p != _pathTable[0]);
        else
        {
            // Precompute a (parent, name) lookup returning the 1-based path table index, preserving
            // the CurrentCultureIgnoreCase comparison and first-match semantics of the previous linear scan
            if(_pathTableLookup is null)
            {
                _pathTableLookup = [];

                for(var i = 0; i < _pathTable.Length; i++)
                {
                    if(!_pathTableLookup.TryGetValue(_pathTable[i].Parent, out Dictionary<string, int> children))
                    {
                        children = new Dictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);
                        _pathTableLookup[_pathTable[i].Parent] = children;
                    }

                    children.TryAdd(_pathTable[i].Name, i + 1);
                }
            }

            string cutPath = path.StartsWith("/", StringComparison.Ordinal)
                                 ? path[1..].ToLower(CultureInfo.CurrentUICulture)
                                 : path.ToLower(CultureInfo.CurrentUICulture);

            string[] pieces = cutPath.Split(['/'], StringSplitOptions.RemoveEmptyEntries);

            var currentParent = 1;
            var currentPiece  = 0;

            while(currentPiece < pieces.Length)
            {
                if(!_pathTableLookup.TryGetValue(currentParent, out Dictionary<string, int> children) ||
                   !children.TryGetValue(pieces[currentPiece], out int entryIndex))
                    break;

                currentPiece++;
                currentParent = entryIndex;
            }

            tableEntries = _pathTable.Where(p => p.Parent == currentParent);
        }

        return tableEntries.ToArray();
    }

    DecodedDirectoryEntry[] GetSubdirsFromCdiPathTable(string path)
    {
        IEnumerable<PathTableEntryInternal> tableEntries = GetPathTableEntries(path);
        List<DecodedDirectoryEntry>         entries      = [];

        foreach(PathTableEntryInternal tEntry in tableEntries)
        {
            ErrorNumber errno = ReadSector(tEntry.Extent, out byte[] sector);

            if(errno != ErrorNumber.NoError) continue;

            CdiDirectoryRecord record =
                Marshal.ByteArrayToStructureBigEndian<CdiDirectoryRecord>(sector,
                                                                          tEntry.XattrLength,
                                                                          _cdiDirectoryRecordSize);

            if(record.length == 0) break;

            var entry = new DecodedDirectoryEntry
            {
                Size                 = record.size,
                Filename             = RestoreProDosName(tEntry.Name),
                VolumeSequenceNumber = record.volume_sequence_number,
                Timestamp            = DecodeHighSierraDateTime(record.date),
                XattrLength          = tEntry.XattrLength,
                Extents              = []
            };

            if(record.size != 0) entry.Extents.Add((record.start_lbn, record.size));

            if(record.flags.HasFlag(CdiFileFlags.Hidden)) entry.Flags |= FileFlags.Hidden;

            int systemAreaStart = record.name_len + _cdiDirectoryRecordSize;

            if(systemAreaStart % 2 != 0) systemAreaStart++;

            entry.CdiSystemArea =
                Marshal.ByteArrayToStructureBigEndian<CdiSystemArea>(sector, systemAreaStart, _cdiSystemAreaSize);

            if(entry.CdiSystemArea.Value.attributes.HasFlag(CdiAttributes.Directory))
                entry.Flags |= FileFlags.Directory;

            entries.Add(entry);
        }

        return entries.ToArray();
    }

    DecodedDirectoryEntry[] GetSubdirsFromIsoPathTable(string path)
    {
        IEnumerable<PathTableEntryInternal> tableEntries = GetPathTableEntries(path);
        List<DecodedDirectoryEntry>         entries      = [];

        foreach(PathTableEntryInternal tEntry in tableEntries)
        {
            ErrorNumber errno = ReadSector(tEntry.Extent, out byte[] sector);

            if(errno != ErrorNumber.NoError) continue;

            DirectoryRecord record =
                Marshal.ByteArrayToStructureLittleEndian<DirectoryRecord>(sector,
                                                                          tEntry.XattrLength,
                                                                          _directoryRecordSize);

            if(record.length == 0) break;

            var entry = new DecodedDirectoryEntry
            {
                Size                 = record.size,
                Flags                = record.flags,
                Filename             = RestoreProDosName(tEntry.Name),
                FileUnitSize         = record.file_unit_size,
                Interleave           = record.interleave,
                VolumeSequenceNumber = record.volume_sequence_number,
                Timestamp            = DecodeIsoDateTime(record.date),
                XattrLength          = tEntry.XattrLength,
                Extents              = []
            };

            if(record.size != 0) entry.Extents.Add((record.extent, record.size));

            int systemAreaStart  = record.name_len + _directoryRecordSize;
            int systemAreaLength = record.length   - record.name_len - _directoryRecordSize;

            if(systemAreaStart % 2 != 0)
            {
                systemAreaStart++;
                systemAreaLength--;
            }

            DecodeSystemArea(sector,
                             systemAreaStart,
                             systemAreaStart + systemAreaLength,
                             ref entry,
                             out _,
                             _suspSkip);

            entries.Add(entry);
        }

        return entries.ToArray();
    }

    DecodedDirectoryEntry[] GetSubdirsFromHighSierraPathTable(string path)
    {
        IEnumerable<PathTableEntryInternal> tableEntries = GetPathTableEntries(path);
        List<DecodedDirectoryEntry>         entries      = [];

        foreach(PathTableEntryInternal tEntry in tableEntries)
        {
            ErrorNumber errno = ReadSector(tEntry.Extent, out byte[] sector);

            if(errno != ErrorNumber.NoError) continue;

            HighSierraDirectoryRecord record =
                Marshal.ByteArrayToStructureLittleEndian<HighSierraDirectoryRecord>(sector,
                    tEntry.XattrLength,
                    _highSierraDirectoryRecordSize);

            var entry = new DecodedDirectoryEntry
            {
                Size                 = record.size,
                Flags                = record.flags,
                Filename             = RestoreProDosName(tEntry.Name),
                Interleave           = record.interleave,
                VolumeSequenceNumber = record.volume_sequence_number,
                Timestamp            = DecodeHighSierraDateTime(record.date),
                XattrLength          = tEntry.XattrLength,
                Extents              = []
            };

            if(record.size != 0) entry.Extents.Add((record.extent, record.size));

            entries.Add(entry);
        }

        return entries.ToArray();
    }

    // Some discs contain directory entries whose extent points back at their own directory or an ancestor,
    // making recursive listers loop forever. Remove them, they cannot be traversed meaningfully.
    static void RemoveLoopingDirectoryEntries(Dictionary<string, DecodedDirectoryEntry> directory,
                                              HashSet<ulong>                            ancestorExtents)
    {
        string[] looping = directory
                          .Where(e => e.Value.Flags.HasFlag(FileFlags.Directory) &&
                                      e.Value.Extents?.Count > 0                 &&
                                      ancestorExtents.Contains((ulong)e.Value.Extents[0].extent + e.Value.XattrLength))
                          .Select(static e => e.Key)
                          .ToArray();

        foreach(string key in looping) directory.Remove(key);
    }

#region IReadOnlyFilesystem Members

    /// <inheritdoc />
    public ErrorNumber OpenDir(string path, out IDirNode node)
    {
        node = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        if(string.IsNullOrWhiteSpace(path) || path == "/")
        {
            node = new Iso9660DirNode
            {
                Path     = path,
                Position = 0,
                Entries  = _rootDirectoryCache.Values.ToArray()
            };

            return ErrorNumber.NoError;
        }

        string cutPath = path.StartsWith("/", StringComparison.Ordinal)
                             ? path[1..].ToLower(CultureInfo.CurrentUICulture)
                             : path.ToLower(CultureInfo.CurrentUICulture);

        if(_directoryCache.TryGetValue(cutPath, out Dictionary<string, DecodedDirectoryEntry> currentDirectory))
        {
            node = new Iso9660DirNode
            {
                Path     = path,
                Position = 0,
                Entries  = currentDirectory.Values.ToArray()
            };

            return ErrorNumber.NoError;
        }

        string[] pieces = cutPath.Split(['/'], StringSplitOptions.RemoveEmptyEntries);

        KeyValuePair<string, DecodedDirectoryEntry> entry =
            _rootDirectoryCache.FirstOrDefault(t => t.Key.Equals(pieces[0], StringComparison.CurrentCultureIgnoreCase));

        if(string.IsNullOrEmpty(entry.Key)) return ErrorNumber.NoSuchFile;

        if(!entry.Value.Flags.HasFlag(FileFlags.Directory)) return ErrorNumber.NotDirectory;

        string currentPath = pieces[0];

        currentDirectory = _rootDirectoryCache;

        HashSet<ulong> ancestorExtents = [_rootLocation];

        for(var p = 0; p < pieces.Length; p++)
        {
            entry = currentDirectory.FirstOrDefault(t => t.Key.Equals(pieces[p],
                                                                      StringComparison.CurrentCultureIgnoreCase));

            if(string.IsNullOrEmpty(entry.Key)) return ErrorNumber.NoSuchFile;

            if(!entry.Value.Flags.HasFlag(FileFlags.Directory)) return ErrorNumber.NotDirectory;

            currentPath = p == 0 ? pieces[0] : $"{currentPath}/{pieces[p]}";

            if(entry.Value.Extents?.Count > 0)
                ancestorExtents.Add((ulong)entry.Value.Extents[0].extent + entry.Value.XattrLength);

            if(_directoryCache.TryGetValue(currentPath, out currentDirectory)) continue;

            if(entry.Value.Extents is not { Count: > 0 }) return ErrorNumber.InvalidArgument;

            currentDirectory = _cdi
                                   ? DecodeCdiDirectory(entry.Value.Extents[0].extent + entry.Value.XattrLength,
                                                        entry.Value.Extents[0].size)
                                   : _highSierra
                                       ? DecodeHighSierraDirectory(entry.Value.Extents[0].extent +
                                                                   entry.Value.XattrLength,
                                                                   entry.Value.Extents[0].size)
                                       : DecodeIsoDirectory(entry.Value.Extents[0].extent + entry.Value.XattrLength,
                                                            entry.Value.Extents[0].size);

            if(_usePathTable)
            {
                foreach(DecodedDirectoryEntry subDirectory in _cdi
                                                                  ? GetSubdirsFromCdiPathTable(currentPath)
                                                                  : _highSierra
                                                                      ? GetSubdirsFromHighSierraPathTable(currentPath)
                                                                      : GetSubdirsFromIsoPathTable(currentPath))
                    currentDirectory[subDirectory.Filename] = subDirectory;
            }

            RemoveLoopingDirectoryEntries(currentDirectory, ancestorExtents);

            _directoryCache.Add(currentPath, currentDirectory);
        }

        if(currentDirectory is null) return ErrorNumber.NoSuchFile;

        node = new Iso9660DirNode
        {
            Path     = path,
            Position = 0,
            Entries  = currentDirectory.Values.ToArray()
        };

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadDir(IDirNode node, out string filename)
    {
        filename = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        if(node is not Iso9660DirNode mynode) return ErrorNumber.InvalidArgument;

        if(mynode.Position < 0) return ErrorNumber.InvalidArgument;

        if(mynode.Position >= mynode.Entries.Length) return ErrorNumber.NoError;

        // Skip entries with empty names, they cannot be addressed and make recursive listers loop on themselves
        while(string.IsNullOrEmpty(mynode.Entries[mynode.Position].Filename))
        {
            mynode.Position++;

            if(mynode.Position >= mynode.Entries.Length) return ErrorNumber.NoError;
        }

        switch(_namespace)
        {
            case Namespace.Normal:
                filename = mynode.Entries[mynode.Position].Filename.EndsWith(";1", StringComparison.Ordinal)
                               ? mynode.Entries[mynode.Position].Filename[..^2]
                               : mynode.Entries[mynode.Position].Filename;

                break;
            case Namespace.Vms:
            case Namespace.Joliet:
            case Namespace.Rrip:
            case Namespace.Romeo:
                filename = mynode.Entries[mynode.Position].Filename;

                break;
            default:
                return ErrorNumber.InvalidArgument;
        }

        mynode.Position++;

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber CloseDir(IDirNode node)
    {
        if(node is not Iso9660DirNode mynode) return ErrorNumber.InvalidArgument;

        mynode.Position = -1;
        mynode.Entries  = null;

        return ErrorNumber.NoError;
    }

#endregion
}