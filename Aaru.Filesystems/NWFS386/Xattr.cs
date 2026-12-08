// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Xattr.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : NetWare 386 file system plugin.
//
// --[ Description ] ----------------------------------------------------------
//
//     The on-disk structures follow the NetWare file system reference written
//     by Jeff V. Merkey (Copyright © 1997-2022 Jeff V. Merkey, LGPL 2.1+).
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
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.Linq;
using Aaru.CommonTypes.Enums;
using Aaru.Logging;

namespace Aaru.Filesystems;

/// <inheritdoc />
public sealed partial class NWFS386
{
    /// <inheritdoc />
    public ErrorNumber ListXAttr(string path, out List<string> xattrs)
    {
        xattrs = null;

        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out Entry entry);

        if(errno != ErrorNumber.NoError) return errno;

        xattrs = GetXattrs(entry).Keys.ToList();

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber GetXattr(string path, string xattr, ref byte[] buf)
    {
        if(!_mounted) return ErrorNumber.AccessDenied;

        ErrorNumber errno = GetEntry(path, out Entry entry);

        if(errno != ErrorNumber.NoError) return errno;

        if(!GetXattrs(entry).TryGetValue(xattr, out Func<byte[]> getter)) return ErrorNumber.NoSuchExtendedAttribute;

        byte[] value = getter();

        if(value is null) return ErrorNumber.InvalidArgument;

        buf = value;

        return ErrorNumber.NoError;
    }

    /// <summary>Gets the extended attributes of an entry, with a function that reads each one</summary>
    /// <param name="entry">Entry</param>
    /// <returns>Readers of the extended attributes, by name</returns>
    Dictionary<string, Func<byte[]>> GetXattrs(Entry entry)
    {
        Dictionary<string, Func<byte[]>> xattrs = new(StringComparer.Ordinal);

        uint     owner;
        ushort   inheritedRights;
        uint     eaList;
        uint     nextTrustee;
        uint[]   trustees;
        ushort[] trusteeMasks;

        if(entry.DirNo == ROOT_DIRECTORY)
        {
            owner           = _root.OwnerId;
            inheritedRights = _root.MaximumAccessMask;
            eaList          = _root.ExtendedAttributes;
            nextTrustee     = _root.NextTrusteeEntry;
            trustees        = _root.Trustees;
            trusteeMasks    = _root.TrusteeMask;
        }
        else if(entry.IsDirectory)
        {
            DosDirectoryRecord directory = GetRecord<DosDirectoryRecord>(entry.DirNo);

            owner           = directory.OwnerId;
            inheritedRights = directory.MaximumAccessMask;
            eaList          = directory.ExtendedAttributes;
            nextTrustee     = directory.NextTrusteeEntry;
            trustees        = directory.Trustees;
            trusteeMasks    = directory.TrusteeMask;
        }
        else
        {
            DosFileRecord file = GetRecord<DosFileRecord>(entry.DirNo);

            owner           = file.OwnerId;
            inheritedRights = file.MaximumAccessMask;
            eaList          = file.ExtendedAttributes;
            nextTrustee     = file.NextTrusteeEntry;
            trustees        = file.Trustees;
            trusteeMasks    = file.TrusteeMask;
        }

        uint attributes = (uint)entry.Attributes;

        xattrs[Xattrs.XATTR_NETWARE_ATTRIBUTES] = () => BitConverter.GetBytes(attributes);

        if(owner != 0) xattrs[Xattrs.XATTR_NETWARE_OWNER] = () => BitConverter.GetBytes(owner);

        if(inheritedRights != 0) xattrs[Xattrs.XATTR_NETWARE_INHERITED_RIGHTS] = () => BitConverter.GetBytes(inheritedRights);

        byte[] trusteeList = GetTrustees(entry.DirNo, trustees, trusteeMasks, nextTrustee);

        if(trusteeList.Length > 0) xattrs[Xattrs.XATTR_NETWARE_TRUSTEES] = () => trusteeList;

        if(entry.Records.TryGetValue(NameSpace.Mac, out uint macRecord)) AddMacXattrs(entry, macRecord, xattrs);

        foreach((string name, int offset, int length) in GetExtendedAttributes(entry.DirNo, eaList))
        {
            string xattrName = Os2Ea.ToXattr(name);

            if(xattrs.ContainsKey(xattrName)) continue;

            xattrs[xattrName] = () => _extendedDirectory.AsSpan(offset, length).ToArray();
        }

        return xattrs;
    }

    /// <summary>Adds the Macintosh Finder information, ProDOS information and resource fork</summary>
    /// <param name="entry">Entry</param>
    /// <param name="record">Directory number of the Macintosh record</param>
    /// <param name="xattrs">Extended attributes</param>
    void AddMacXattrs(Entry entry, uint record, Dictionary<string, Func<byte[]>> xattrs)
    {
        MacRecord mac = GetRecord<MacRecord>(record);

        if(mac.FinderInfo.Any(b => b != 0))
        {
            byte[] finderInfo = mac.FinderInfo;

            xattrs[Xattrs.XATTR_APPLE_FINDER_INFO] = () => finderInfo;

            // Files start their Finder information with their type and creator, as stored by the Macintosh
            if(!entry.IsDirectory)
            {
                byte[] type    = finderInfo[..4];
                byte[] creator = finderInfo[4..8];

                if(type.Any(b => b != 0)) xattrs[Xattrs.XATTR_APPLE_HFS_OSTYPE] = () => type;

                if(creator.Any(b => b != 0)) xattrs[Xattrs.XATTR_APPLE_HFS_CREATOR] = () => creator;
            }
        }

        if(mac.ProDosInfo.Any(b => b != 0))
        {
            byte[] proDosInfo = mac.ProDosInfo;

            xattrs[Xattrs.XATTR_NETWARE_PRODOS_INFO] = () => proDosInfo;
        }

        if(entry.IsDirectory || mac.ResourceFork == END_OF_CHAIN || mac.ResourceForkSize == 0) return;

        xattrs[Xattrs.XATTR_APPLE_RESOURCE_FORK] = () =>
        {
            // The compressed attribute of the Macintosh record is the one of the resource fork
            if(GetStream(mac.ResourceFork,
                         mac.ResourceForkSize,
                         mac.FileAttributes.HasFlag(NetWareAttributes.DataStreamIsCompressed),
                         out DataStream stream) !=
               ErrorNumber.NoError)
                return null;

            return ReadStream(stream, out byte[] data) == ErrorNumber.NoError ? data : null;
        };
    }

    /// <summary>Gets the trustees of an entry</summary>
    /// <param name="dirNo">Directory number of the entry</param>
    /// <param name="trustees">Trustees in the record of the entry</param>
    /// <param name="masks">Rights of the trustees in the record of the entry</param>
    /// <param name="next">Directory number of the first trustee record</param>
    /// <returns>Pairs of a 32-bit object ID and a 16-bit rights mask, little-endian</returns>
    byte[] GetTrustees(uint dirNo, uint[] trustees, ushort[] masks, uint next)
    {
        List<byte> list    = [];
        uint       records = (uint)(_directory.Length / RECORD_SIZE);

        void Add(uint id, ushort mask)
        {
            if(id == 0) return;

            list.AddRange(BitConverter.GetBytes(id));
            list.AddRange(BitConverter.GetBytes(mask));
        }

        for(int i = 0; i < trustees.Length; i++) Add(trustees[i], masks[i]);

        // Trustees that do not fit in the record go in trustee records
        for(int i = 0; i < 1024 && next != 0 && next < records; i++)
        {
            TrusteeRecord trustee = GetRecord<TrusteeRecord>(next);

            if(trustee.Flag != TRUSTEE_NODE || trustee.Subdirectory != dirNo) break;

            for(int j = 0; j < Math.Min((int)trustee.TrusteeCount, trustee.Trustees.Length); j++)
                Add(trustee.Trustees[j], trustee.TrusteeMask[j]);

            next = trustee.NextTrusteeEntry;
        }

        return list.ToArray();
    }

    /// <summary>Finds the extended attributes of an entry in the extended directory</summary>
    /// <param name="dirNo">Directory number of the entry</param>
    /// <param name="listRecord">Record of the extended directory with the list of its extended attributes</param>
    /// <returns>Name, offset and length of the value of each extended attribute</returns>
    List<(string name, int offset, int length)> GetExtendedAttributes(uint dirNo, uint listRecord)
    {
        List<(string name, int offset, int length)> eas = [];

        if(_extendedDirectory is null || listRecord == 0) return eas;

        int records = _extendedDirectory.Length / RECORD_SIZE;

        if(listRecord >= records) return eas;

        int listOffset = (int)(listRecord * RECORD_SIZE);

        if(BitConverter.ToUInt32(_extendedDirectory, listOffset)     != EA_LIST_SIGNATURE ||
           BitConverter.ToUInt32(_extendedDirectory, listOffset + 8) != dirNo)
        {
            AaruLogging.Debug(MODULE_NAME,
                              "Extended directory record {0} is not the extended attributes of {1}",
                              listRecord,
                              dirNo);

            return eas;
        }

        // The list has a slot per extended attribute, used or free, after its header
        uint used = BitConverter.ToUInt32(_extendedDirectory, listOffset + 4);

        uint slots = BitConverter.ToUInt32(_extendedDirectory, listOffset + EA_LIST_COUNT_OFFSET) +
                     BitConverter.ToUInt32(_extendedDirectory, listOffset + EA_LIST_FREE_OFFSET);

        long listEnd = Math.Min((long)listOffset + (long)used * RECORD_SIZE, _extendedDirectory.Length);

        for(uint slot = 0; slot < slots; slot++)
        {
            long slotOffset = listOffset + EA_LIST_SLOTS_OFFSET + (long)slot * EA_LIST_SLOT_SIZE;

            if(slotOffset + EA_LIST_SLOT_SIZE > listEnd) break;

            // A free slot has no record
            uint record = BitConverter.ToUInt32(_extendedDirectory, (int)slotOffset + 4);

            if(record == 0) continue;

            if(record >= records) break;

            int offset = (int)(record * RECORD_SIZE);

            if(BitConverter.ToUInt32(_extendedDirectory, offset)     != EA_SIGNATURE ||
               BitConverter.ToUInt32(_extendedDirectory, offset + 8) != dirNo)
            {
                AaruLogging.Debug(MODULE_NAME,
                                  "Extended directory record {0} is not an extended attribute of {1}",
                                  record,
                                  dirNo);

                continue;
            }

            uint recordsUsed = BitConverter.ToUInt32(_extendedDirectory, offset + 4);
            int  nameLength  = (int)Math.Min(BitConverter.ToUInt32(_extendedDirectory, offset + 16), MAX_NAME_LENGTH);
            uint valueLength = BitConverter.ToUInt32(_extendedDirectory, offset + 20);

            // The value starts in the record after the header and the name with its terminator
            int valueOffset = offset + (EA_NAME_OFFSET + nameLength + 1 + RECORD_SIZE - 1) / RECORD_SIZE * RECORD_SIZE;

            if(offset             + EA_NAME_OFFSET + nameLength > _extendedDirectory.Length        ||
               (ulong)valueOffset + valueLength                 > (ulong)_extendedDirectory.Length ||
               (ulong)valueOffset + valueLength                 > (ulong)offset + (ulong)recordsUsed * RECORD_SIZE)
            {
                AaruLogging.Debug(MODULE_NAME, "Extended attribute in record {0} does not fit", record);

                continue;
            }

            string name = _encoding.GetString(_extendedDirectory, offset + EA_NAME_OFFSET, nameLength);

            eas.Add((name, valueOffset, (int)valueLength));
        }

        return eas;
    }
}