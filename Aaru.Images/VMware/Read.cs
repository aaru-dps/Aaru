// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Read.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads VMware disk images.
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
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.Helpers;
using Aaru.Logging;
using SharpCompress.Compressors;
using SharpCompress.Compressors.Deflate;
using Marshal = Aaru.Helpers.Marshal;

namespace Aaru.Images;

public sealed partial class VMware
{
#region IWritableImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();

        _vmEHdr = new ExtentHeader();
        _vmCHdr = new CowHeader();
        var embedded = false;

        if(stream.Length > Marshal.SizeOf<ExtentHeader>())
        {
            stream.Seek(0, SeekOrigin.Begin);
            var vmEHdrB = new byte[Marshal.SizeOf<ExtentHeader>()];
            stream.EnsureRead(vmEHdrB, 0, Marshal.SizeOf<ExtentHeader>());
            _vmEHdr = Marshal.ByteArrayToStructureLittleEndian<ExtentHeader>(vmEHdrB);
        }

        if(stream.Length > Marshal.SizeOf<CowHeader>())
        {
            stream.Seek(0, SeekOrigin.Begin);
            var vmCHdrB = new byte[Marshal.SizeOf<CowHeader>()];
            stream.EnsureRead(vmCHdrB, 0, Marshal.SizeOf<CowHeader>());
            _vmCHdr = Marshal.ByteArrayToStructureLittleEndian<CowHeader>(vmCHdrB);
        }

        var ddfStream = new MemoryStream();
        var cowD      = false;

        if(_vmEHdr.magic == VMWARE_EXTENT_MAGIC)
        {
            if(_vmEHdr.descriptorOffset == 0 || _vmEHdr.descriptorSize == 0)
            {
                AaruLogging.Error(Localization.Please_open_VMDK_descriptor);

                return ErrorNumber.InvalidArgument;
            }

            var ddfEmbed = new byte[_vmEHdr.descriptorSize * SECTOR_SIZE];

            stream.Seek((long)(_vmEHdr.descriptorOffset * SECTOR_SIZE), SeekOrigin.Begin);
            stream.EnsureRead(ddfEmbed, 0, ddfEmbed.Length);
            ddfStream.Write(ddfEmbed, 0, ddfEmbed.Length);

            embedded = true;
        }
        else if(_vmCHdr.magic == VMWARE_COW_MAGIC)
        {
            cowD = true;
        }
        else
        {
            var ddfMagic = new byte[0x15];
            stream.Seek(0, SeekOrigin.Begin);
            stream.EnsureRead(ddfMagic, 0, 0x15);

            if(!_ddfMagicBytes.SequenceEqual(ddfMagic))
            {
                AaruLogging.Error(Localization.Not_a_descriptor);

                return ErrorNumber.InvalidArgument;
            }

            stream.Seek(0, SeekOrigin.Begin);
            var ddfExternal = new byte[imageFilter.DataForkLength];
            stream.EnsureRead(ddfExternal, 0, ddfExternal.Length);
            ddfStream.Write(ddfExternal, 0, ddfExternal.Length);
        }

        _extents = new Dictionary<ulong, Extent>();
        ulong currentSector = 0;

        bool matchedCyls = false, matchedHds = false, matchedSpt = false;

        if(cowD)
        {
            var cowCount = 1;

            string basePath = Path.Combine(imageFilter.ParentFolder,
                                           Path.GetFileNameWithoutExtension(imageFilter.BasePath));

            while(true)
            {
                string curPath;

                if(cowCount == 1)
                    curPath = basePath + ".vmdk";
                else
                    curPath = $"{basePath}-{cowCount:D2}.vmdk";

                if(!File.Exists(curPath)) break;

                IFilter extentFilter = PluginRegister.Singleton.GetFilter(curPath);
                Stream  extentStream = extentFilter.GetDataForkStream();

                if(stream.Length > Marshal.SizeOf<CowHeader>())
                {
                    extentStream.Seek(0, SeekOrigin.Begin);
                    var vmCHdrB = new byte[Marshal.SizeOf<CowHeader>()];
                    extentStream.EnsureRead(vmCHdrB, 0, Marshal.SizeOf<CowHeader>());
                    CowHeader extHdrCow = Marshal.ByteArrayToStructureLittleEndian<CowHeader>(vmCHdrB);

                    if(extHdrCow.magic != VMWARE_COW_MAGIC) break;

                    var newExtent = new Extent
                    {
                        Access   = "RW",
                        Filter   = extentFilter,
                        Filename = extentFilter.Filename,
                        Offset   = 0,
                        Sectors  = extHdrCow.sectors,
                        Type     = "SPARSE"
                    };

                    AaruLogging.Debug(MODULE_NAME,
                                      "{0} {1} {2} \"{3}\" {4}",
                                      newExtent.Access,
                                      newExtent.Sectors,
                                      newExtent.Type,
                                      newExtent.Filename,
                                      newExtent.Offset);

                    _extents.Add(currentSector, newExtent);
                    currentSector += newExtent.Sectors;
                }
                else
                    break;

                cowCount++;
            }

            _imageType = VM_TYPE_SPLIT_SPARSE;
        }
        else
        {
            ddfStream.Seek(0, SeekOrigin.Begin);

            Regex regexVersion   = VersionRegex();
            Regex regexCid       = CidRegex();
            Regex regexParentCid = CidParentRegex();
            Regex regexType      = TypeRegex();
            Regex regexExtent    = ExtentRegex();
            Regex regexParent    = ParentRegex();
            Regex regexCylinders = DdbCylindersRegex();
            Regex regexHeads     = DdbHeadsRegex();
            Regex regexSectors   = DdbSectorsRegex();

            var ddfStreamRdr = new StreamReader(ddfStream);

            while(ddfStreamRdr.Peek() >= 0)
            {
                string line = ddfStreamRdr.ReadLine();

                Match matchVersion   = regexVersion.Match(line);
                Match matchCid       = regexCid.Match(line);
                Match matchParentCid = regexParentCid.Match(line);
                Match matchType      = regexType.Match(line);
                Match matchExtent    = regexExtent.Match(line);
                Match matchParent    = regexParent.Match(line);
                Match matchCylinders = regexCylinders.Match(line);
                Match matchHeads     = regexHeads.Match(line);
                Match matchSectors   = regexSectors.Match(line);

                if(matchVersion.Success)
                {
                    uint.TryParse(matchVersion.Groups["version"].Value, out _version);
                    AaruLogging.Debug(MODULE_NAME, "version = {0}", _version);
                }
                else if(matchCid.Success)
                {
                    _cid = Convert.ToUInt32(matchCid.Groups["cid"].Value, 16);
                    AaruLogging.Debug(MODULE_NAME, "cid = {0:x8}", _cid);
                }
                else if(matchParentCid.Success)
                {
                    _parentCid = Convert.ToUInt32(matchParentCid.Groups["cid"].Value, 16);
                    AaruLogging.Debug(MODULE_NAME, "parentCID = {0:x8}", _parentCid);
                }
                else if(matchType.Success)
                {
                    _imageType = matchType.Groups["type"].Value;
                    AaruLogging.Debug(MODULE_NAME, "createType = \"{0}\"", _imageType);
                }
                else if(matchExtent.Success)
                {
                    var newExtent = new Extent
                    {
                        Access   = matchExtent.Groups["access"].Value,
                        Filename = matchExtent.Groups["filename"].Value,
                        Type     = matchExtent.Groups["type"].Value
                    };

                    // Files are opened once the image type is known, as raw device images may point to devices
                    if(embedded)
                        newExtent.Filter = imageFilter;
                    else if(newExtent.Type != "ZERO")
                    {
                        newExtent.Filename =
                            Path.Combine(Path.GetDirectoryName(imageFilter.BasePath), newExtent.Filename);
                    }

                    // Both are 64-bit in QEMU and VirtualBox, extents can be larger than 2 TiB
                    ulong.TryParse(matchExtent.Groups["offset"].Value,  out newExtent.Offset);
                    ulong.TryParse(matchExtent.Groups["sectors"].Value, out newExtent.Sectors);

                    AaruLogging.Debug(MODULE_NAME,
                                      "{0} {1} {2} \"{3}\" {4}",
                                      newExtent.Access,
                                      newExtent.Sectors,
                                      newExtent.Type,
                                      newExtent.Filename,
                                      newExtent.Offset);

                    _extents.Add(currentSector, newExtent);
                    currentSector += newExtent.Sectors;
                }
                else if(matchParent.Success)
                {
                    _parentName = matchParent.Groups["filename"].Value;
                    AaruLogging.Debug(MODULE_NAME, "parentFileNameHint = \"{0}\"", _parentName);
                    _hasParent = true;
                }
                else if(matchCylinders.Success)
                {
                    uint.TryParse(matchCylinders.Groups["cylinders"].Value, out _imageInfo.Cylinders);
                    matchedCyls = true;
                }
                else if(matchHeads.Success)
                {
                    uint.TryParse(matchHeads.Groups["heads"].Value, out _imageInfo.Heads);
                    matchedHds = true;
                }
                else if(matchSectors.Success)
                {
                    uint.TryParse(matchSectors.Groups["sectors"].Value, out _imageInfo.SectorsPerTrack);
                    matchedSpt = true;
                }
            }
        }

        if(_extents.Count == 0)
        {
            AaruLogging.Error(Localization.Did_not_find_any_extent);

            return ErrorNumber.InvalidArgument;
        }

        bool rawDevice = false;

        switch(_imageType)
        {
            case VM_TYPE_MONO_SPARSE:  //"monolithicSparse";
            case VM_TYPE_MONO_FLAT:    //"monolithicFlat";
            case VM_TYPE_SPLIT_SPARSE: //"twoGbMaxExtentSparse";
            case VM_TYPE_SPLIT_FLAT:   //"twoGbMaxExtentFlat";
            case VMFS_TYPE_FLAT:       //"vmfsPreallocated";
            case VMFS_TYPE_ZERO:       //"vmfsEagerZeroedThick";
            case VMFS_TYPE_THIN:       //"vmfsThin";
            case VMFS_TYPE_SPARSE:     //"vmfsSparse";
            case VMFS_TYPE_SESPARSE:   //"seSparse";
            case VMFS_TYPE:            //"vmfs";
            case VM_TYPE_STREAM:       //"streamOptimized";
                break;
            case VM_TYPE_FULL_DEVICE: //"fullDevice";
            case VM_TYPE_PART_DEVICE: //"partitionedDevice";
                rawDevice = true;

                break;
            case VMFS_TYPE_RDM:       //"vmfsRDM";
            case VMFS_TYPE_RDM_OLD:   //"vmfsRawDeviceMap";
            case VMFS_TYPE_RDMP:      //"vmfsRDMP";
            case VMFS_TYPE_RDMP_OLD:  //"vmfsPassthroughRawDeviceMap";
            case VMFS_TYPE_RAW:       //"vmfsRaw";
                AaruLogging.Error(Localization.Raw_device_image_files_are_not_supported);

                return ErrorNumber.NotSupported;
            default:
                AaruLogging.Error(string.Format(Localization.Dunno_how_to_handle_0_extents, _imageType));

                return ErrorNumber.InvalidArgument;
        }

        bool oneNoFlat = false;

        foreach(ulong extentStart in _extents.Keys.ToList())
        {
            Extent extent = _extents[extentStart];

            // ZERO extents have no data, so like QEMU and VirtualBox no file is opened for them
            if(extent.Type == "ZERO") continue;

            // VirtualBox's raw disk images can be read when their extents were copied to files. Devices have no length.
            if(rawDevice && extent.Filter == null)
            {
                var extentFile = new FileInfo(extent.Filename);

                if(extent.Type != "FLAT" ||
                   !extentFile.Exists   ||
                   extentFile.Length < (long)((extent.Offset + extent.Sectors) * SECTOR_SIZE))
                {
                    AaruLogging.Error(Localization.Raw_device_image_files_are_not_supported);

                    return ErrorNumber.NotSupported;
                }
            }

            extent.Filter         ??= PluginRegister.Singleton.GetFilter(extent.Filename);
            _extents[extentStart] =   extent;

            if(extent.Filter == null)
            {
                AaruLogging.Error(string.Format(Localization.Extent_file_0_not_found, extent.Filename));

                return ErrorNumber.NoSuchFile;
            }

            if(extent.Access == "NOACCESS")
            {
                AaruLogging.Error(Localization.Cannot_access_NOACCESS_extents);

                return ErrorNumber.InvalidArgument;
            }

            if(extent.Type is "FLAT" or "VMFS") continue;

            // Each sparse extent has its own header, grain directory and grain tables. Same as QEMU, SPARSE and
            // VMFSSPARSE extents can be either COWD or hosted sparse extents, told apart by their magic
            ErrorNumber errno = extent.Type == "SESPARSE"           ? OpenSeSparseExtent(ref extent) :
                                cowD || ReadMagic(extent) == VMWARE_COW_MAGIC ? OpenCowExtent(ref extent) :
                                                                                OpenSparseExtent(ref extent);

            if(errno != ErrorNumber.NoError) return errno;

            _extents[extentStart] = extent;
            oneNoFlat              = true;
        }

        _imageInfo.Sectors = currentSector;

        if(cowD)
        {
            _imageInfo.MediaTitle = StringHandlers.CToString(_vmCHdr.name);
            _imageInfo.Comments   = StringHandlers.CToString(_vmCHdr.description);
            _version              = _vmCHdr.version;
        }

        if(oneNoFlat)
        {
            ulong maxGrainSize = _extents.Values.Max(static e => e.GrainSize);

            _maxCachedGrains = (uint)Math.Max(1, MAX_CACHE_SIZE / (maxGrainSize * SECTOR_SIZE));
            _grainCache      = new Dictionary<(ulong extent, ulong grain), byte[]>();
        }

        if(_hasParent)
        {
            IFilter parentFilter =
                PluginRegister.Singleton.GetFilter(Path.Combine(imageFilter.ParentFolder, _parentName));

            if(parentFilter == null)
            {
                AaruLogging.Error(string.Format(Localization.Cannot_find_parent_0, _parentName));

                return ErrorNumber.NoSuchFile;
            }

            _parentImage = new VMware();
            ErrorNumber parentError = _parentImage.Open(parentFilter);

            if(parentError != ErrorNumber.NoError)
            {
                AaruLogging.Error(string.Format(Localization.Error_0_opening_parent_1, parentError, _parentName));

                return parentError;
            }
        }

        _sectorCache = new Dictionary<ulong, byte[]>();

        _imageInfo.CreationTime         = imageFilter.CreationTime;
        _imageInfo.LastModificationTime = imageFilter.LastWriteTime;
        _imageInfo.MediaTitle           = Path.GetFileNameWithoutExtension(imageFilter.Filename);
        _imageInfo.SectorSize           = SECTOR_SIZE;
        _imageInfo.MetadataMediaType    = MetadataMediaType.BlockMedia;
        _imageInfo.MediaType            = MediaType.GENERIC_HDD;
        _imageInfo.ImageSize            = _imageInfo.Sectors * SECTOR_SIZE;

        // VMDK version 1 started on VMware 4, so there is a previous version, "COWD"
        _imageInfo.Version = cowD ? $"{_version}" : $"{_version + 3}";

        if(cowD)
        {
            _imageInfo.Cylinders       = _vmCHdr.cylinders;
            _imageInfo.Heads           = _vmCHdr.heads;
            _imageInfo.SectorsPerTrack = _vmCHdr.spt;
        }
        else if(!matchedCyls || !matchedHds || !matchedSpt)
        {
            _imageInfo.Cylinders       = (uint)(_imageInfo.Sectors / 16 / 63);
            _imageInfo.Heads           = 16;
            _imageInfo.SectorsPerTrack = 63;
        }

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSector(ulong sectorAddress, bool negative, out byte[] buffer, out SectorStatus sectorStatus)
    {
        buffer       = null;
        sectorStatus = SectorStatus.NotDumped;

        if(negative) return ErrorNumber.NotSupported;

        if(sectorAddress > _imageInfo.Sectors - 1) return ErrorNumber.OutOfRange;

        if(_sectorCache.TryGetValue(sectorAddress, out buffer)) return ErrorNumber.NoError;

        sectorStatus = SectorStatus.Dumped;

        var   currentExtent     = new Extent();
        var   extentFound       = false;
        ulong extentStartSector = 0;

        foreach(KeyValuePair<ulong, Extent> kvp in _extents.Where(kvp => sectorAddress >= kvp.Key))
        {
            currentExtent     = kvp.Value;
            extentFound       = true;
            extentStartSector = kvp.Key;
        }

        if(!extentFound) return ErrorNumber.SectorNotFound;

        Stream dataStream;

        switch(currentExtent.Type)
        {
            case "ZERO":
                buffer = new byte[SECTOR_SIZE];

                if(_sectorCache.Count >= MAX_CACHED_SECTORS) _sectorCache.Clear();

                _sectorCache.Add(sectorAddress, buffer);

                return ErrorNumber.NoError;
            case "FLAT":
            case "VMFS":
                dataStream = currentExtent.Filter.GetDataForkStream();

                dataStream.Seek((long)((currentExtent.Offset + (sectorAddress - extentStartSector)) * SECTOR_SIZE),
                                SeekOrigin.Begin);

                buffer = new byte[SECTOR_SIZE];
                dataStream.EnsureRead(buffer, 0, buffer.Length);

                if(_sectorCache.Count >= MAX_CACHED_SECTORS) _sectorCache.Clear();

                _sectorCache.Add(sectorAddress, buffer);

                return ErrorNumber.NoError;
        }

        // Grain tables are indexed from the start of their own extent
        ulong extentSector = sectorAddress - extentStartSector;
        ulong index        = extentSector / currentExtent.GrainSize;
        ulong secOff       = extentSector % currentExtent.GrainSize * SECTOR_SIZE;

        ulong grainOff = index < (ulong)currentExtent.GrainTable.LongLength ? currentExtent.GrainTable[index] : 0;

        switch(grainOff)
        {
            case 0 when _hasParent:
                return _parentImage.ReadSector(sectorAddress, false, out buffer, out sectorStatus);
            case 0 or 1:
            {
                buffer = new byte[SECTOR_SIZE];

                if(_sectorCache.Count >= MAX_CACHED_SECTORS) _sectorCache.Clear();

                _sectorCache.Add(sectorAddress, buffer);

                return ErrorNumber.NoError;
            }
        }

        // Different extent files can use the same grain offsets
        if(!_grainCache.TryGetValue((extentStartSector, grainOff), out byte[] grain))
        {
            grain      = new byte[SECTOR_SIZE * currentExtent.GrainSize];
            dataStream = currentExtent.Filter.GetDataForkStream();

            if(currentExtent.Compressed)
            {
                ErrorNumber errno = ReadCompressedGrain(dataStream, grainOff, currentExtent.HasMarker, grain);

                if(errno != ErrorNumber.NoError) return errno;
            }
            else
            {
                // The grain table entry is a sector offset inside the extent file itself
                dataStream.Seek((long)grainOff * SECTOR_SIZE, SeekOrigin.Begin);
                dataStream.EnsureRead(grain, 0, grain.Length);
            }

            if(_grainCache.Count >= _maxCachedGrains) _grainCache.Clear();

            _grainCache.Add((extentStartSector, grainOff), grain);
        }

        buffer = new byte[SECTOR_SIZE];
        Array.Copy(grain, (int)secOff, buffer, 0, SECTOR_SIZE);

        if(_sectorCache.Count > MAX_CACHED_SECTORS) _sectorCache.Clear();

        _sectorCache.Add(sectorAddress, buffer);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectors(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                   out SectorStatus[] sectorStatus)
    {
        buffer       = null;
        sectorStatus = null;

        if(negative) return ErrorNumber.NotSupported;

        if(sectorAddress > _imageInfo.Sectors - 1) return ErrorNumber.OutOfRange;

        if(sectorAddress + length > _imageInfo.Sectors) return ErrorNumber.OutOfRange;

        var ms = new MemoryStream();
        sectorStatus = new SectorStatus[length];

        for(uint i = 0; i < length; i++)
        {
            ErrorNumber errno = ReadSector(sectorAddress + i, false, out byte[] sector, out SectorStatus status);

            if(errno != ErrorNumber.NoError) return errno;

            ms.Write(sector, 0, sector.Length);
            sectorStatus[i] = status;
        }

        buffer = ms.ToArray();

        return ErrorNumber.NoError;
    }

#endregion

    /// <summary>Reads the header and grain tables of a hosted sparse extent</summary>
    /// <param name="extent">Extent, gets its grain size and grain table set</param>
    /// <returns>Error number indicating success or failure</returns>
    ErrorNumber OpenSparseExtent(ref Extent extent)
    {
        Stream extentStream = extent.Filter.GetDataForkStream();

        if(extentStream.Length < SECTOR_SIZE)
        {
            AaruLogging.Error(string.Format(Localization.Extent_0_is_too_small, extent.Filename));

            return ErrorNumber.InvalidArgument;
        }

        byte[] extentHdrB = new byte[Marshal.SizeOf<ExtentHeader>()];
        extentStream.Seek(0, SeekOrigin.Begin);
        extentStream.EnsureRead(extentHdrB, 0, extentHdrB.Length);
        ExtentHeader extentHdr = Marshal.ByteArrayToStructureLittleEndian<ExtentHeader>(extentHdrB);

        if(extentHdr.magic != VMWARE_EXTENT_MAGIC)
        {
            AaruLogging.Error(string.Format(Localization._0_is_not_an_VMware_extent, extent.Filter.Filename));

            return ErrorNumber.InvalidArgument;
        }

        AaruLogging.Debug(MODULE_NAME, "extentHdr.version = {0}",          extentHdr.version);
        AaruLogging.Debug(MODULE_NAME, "extentHdr.flags = 0x{0:X8}",       extentHdr.flags);
        AaruLogging.Debug(MODULE_NAME, "extentHdr.capacity = {0}",         extentHdr.capacity);
        AaruLogging.Debug(MODULE_NAME, "extentHdr.grainSize = {0}",        extentHdr.grainSize);
        AaruLogging.Debug(MODULE_NAME, "extentHdr.descriptorOffset = {0}", extentHdr.descriptorOffset);
        AaruLogging.Debug(MODULE_NAME, "extentHdr.descriptorSize = {0}",   extentHdr.descriptorSize);
        AaruLogging.Debug(MODULE_NAME, "extentHdr.GTEsPerGT = {0}",        extentHdr.GTEsPerGT);
        AaruLogging.Debug(MODULE_NAME, "extentHdr.rgdOffset = {0}",        extentHdr.rgdOffset);
        AaruLogging.Debug(MODULE_NAME, "extentHdr.gdOffset = {0}",         extentHdr.gdOffset);
        AaruLogging.Debug(MODULE_NAME, "extentHdr.overhead = {0}",         extentHdr.overhead);
        AaruLogging.Debug(MODULE_NAME, "extentHdr.compression = 0x{0:X4}", extentHdr.compression);

        // Same as QEMU, stream optimized extents keep the real header in a footer, three sectors before the end
        if(extentHdr.gdOffset == GD_AT_END)
        {
            if(extentStream.Length < SECTOR_SIZE * 4)
            {
                AaruLogging.Error(string.Format(Localization.Extent_0_is_too_small, extent.Filename));

                return ErrorNumber.InvalidArgument;
            }

            byte[] footer = new byte[SECTOR_SIZE * 3];
            extentStream.Seek(extentStream.Length - SECTOR_SIZE * 3, SeekOrigin.Begin);
            extentStream.EnsureRead(footer, 0, footer.Length);

            ExtentHeader footerHdr =
                Marshal.ByteArrayToStructureLittleEndian<ExtentHeader>(footer, (int)SECTOR_SIZE, (int)SECTOR_SIZE);

            if(footerHdr.magic                                                   != VMWARE_EXTENT_MAGIC  ||
               BitConverter.ToUInt32(footer, 8)                                  != 0                    ||
               BitConverter.ToUInt32(footer, 12)                                 != MARKER_FOOTER        ||
               BitConverter.ToUInt64(footer, (int)(SECTOR_SIZE * 2))             != 0                    ||
               BitConverter.ToUInt32(footer, (int)(SECTOR_SIZE * 2) + 8)         != 0                    ||
               BitConverter.ToUInt32(footer, (int)(SECTOR_SIZE * 2) + 12)        != MARKER_END_OF_STREAM)
            {
                AaruLogging.Error(Localization.Invalid_stream_optimized_footer);

                return ErrorNumber.InvalidArgument;
            }

            extentHdr = footerHdr;

            AaruLogging.Debug(MODULE_NAME, "footer.gdOffset = {0}", extentHdr.gdOffset);
        }

        if(extentHdr.capacity < extent.Sectors)
        {
            AaruLogging.Error(string.Format(Localization.Extent_contains_incorrect_number_of_sectors_0_1_were_expected,
                                            extentHdr.capacity,
                                            extent.Sectors));

            return ErrorNumber.InvalidArgument;
        }

        if(extentHdr.compression is not (COMPRESSION_NONE or COMPRESSION_DEFLATE))
        {
            AaruLogging.Error(string.Format(Localization.Found_unsupported_compression_algorithm_0,
                                            extentHdr.compression));

            return ErrorNumber.NotSupported;
        }

        extent.Compressed = extentHdr.compression == COMPRESSION_DEFLATE;
        extent.HasMarker  = (extentHdr.flags & FLAGS_MARKERS) == FLAGS_MARKERS;

        if(extentHdr.grainSize == 0 || extentHdr.GTEsPerGT == 0)
        {
            AaruLogging.Error(Localization.Some_error_occurred_setting_GD_sizes);

            return ErrorNumber.InvalidArgument;
        }

        // Same as QEMU and VirtualBox
        ulong sectorsPerGt = extentHdr.GTEsPerGT * extentHdr.grainSize;
        ulong gdEntries    = (extentHdr.capacity + sectorsPerGt - 1) / sectorsPerGt;
        ulong grains       = (extentHdr.capacity + extentHdr.grainSize - 1) / extentHdr.grainSize;

        // Same as QEMU, the redundant grain directory is only a backup of the primary one
        ulong gdOffset = extentHdr.gdOffset == 0 &&
                         (extentHdr.flags & FLAGS_USE_REDUNDANT_TABLE) == FLAGS_USE_REDUNDANT_TABLE
                             ? extentHdr.rgdOffset
                             : extentHdr.gdOffset;

        AaruLogging.Debug(MODULE_NAME, Localization._0_sectors_in_1_grains_in_2_tables, extent.Sectors, grains, gdEntries);

        extent.GrainSize  = extentHdr.grainSize;
        extent.GrainTable = ReadGrainTables(extentStream, gdOffset, gdEntries, extentHdr.GTEsPerGT);

        return ErrorNumber.NoError;
    }

    /// <summary>Reads the header and grain tables of a COWD extent</summary>
    /// <param name="extent">Extent, gets its grain size and grain table set</param>
    /// <returns>Error number indicating success or failure</returns>
    ErrorNumber OpenCowExtent(ref Extent extent)
    {
        Stream extentStream = extent.Filter.GetDataForkStream();

        byte[] cowHdrB = new byte[Marshal.SizeOf<CowHeader>()];
        extentStream.Seek(0, SeekOrigin.Begin);
        extentStream.EnsureRead(cowHdrB, 0, cowHdrB.Length);
        CowHeader cowHdr = Marshal.ByteArrayToStructureLittleEndian<CowHeader>(cowHdrB);

        AaruLogging.Debug(MODULE_NAME, "cowHdr.version = {0}",      cowHdr.version);
        AaruLogging.Debug(MODULE_NAME, "cowHdr.flags = 0x{0:X8}",   cowHdr.flags);
        AaruLogging.Debug(MODULE_NAME, "cowHdr.sectors = {0}",      cowHdr.sectors);
        AaruLogging.Debug(MODULE_NAME, "cowHdr.grainSize = {0}",    cowHdr.grainSize);
        AaruLogging.Debug(MODULE_NAME, "cowHdr.gdOffset = {0}",     cowHdr.gdOffset);
        AaruLogging.Debug(MODULE_NAME, "cowHdr.numGDEntries = {0}", cowHdr.numGDEntries);

        if(cowHdr.magic != VMWARE_COW_MAGIC)
        {
            AaruLogging.Error(string.Format(Localization._0_is_not_an_VMware_extent, extent.Filter.Filename));

            return ErrorNumber.InvalidArgument;
        }

        if(cowHdr.grainSize == 0 || cowHdr.numGDEntries == 0)
        {
            AaruLogging.Error(Localization.Some_error_occurred_setting_GD_sizes);

            return ErrorNumber.InvalidArgument;
        }

        extent.GrainSize = cowHdr.grainSize;

        // Same as QEMU, COWD grain tables always have 4096 entries
        extent.GrainTable = ReadGrainTables(extentStream, cowHdr.gdOffset, cowHdr.numGDEntries, COW_GT_ENTRIES);

        return ErrorNumber.NoError;
    }

    /// <summary>Reads the magic at the start of an extent</summary>
    /// <param name="extent">Extent</param>
    /// <returns>Little-endian magic, 0 if the extent is too small</returns>
    static uint ReadMagic(Extent extent)
    {
        Stream extentStream = extent.Filter.GetDataForkStream();

        if(extentStream.Length < 4) return 0;

        byte[] magic = new byte[4];
        extentStream.Seek(0, SeekOrigin.Begin);
        extentStream.EnsureRead(magic, 0, 4);

        return BitConverter.ToUInt32(magic, 0);
    }

    /// <summary>Reads the headers and grain tables of an ESXi SESPARSE extent, the same way QEMU does</summary>
    /// <param name="extent">Extent, gets its grain size and grain table set</param>
    /// <returns>Error number indicating success or failure</returns>
    ErrorNumber OpenSeSparseExtent(ref Extent extent)
    {
        Stream extentStream = extent.Filter.GetDataForkStream();

        if(extentStream.Length < SECTOR_SIZE * 2)
        {
            AaruLogging.Error(string.Format(Localization.Extent_0_is_too_small, extent.Filename));

            return ErrorNumber.InvalidArgument;
        }

        byte[] hdrB = new byte[Marshal.SizeOf<SeSparseConstHeader>()];
        extentStream.Seek(0, SeekOrigin.Begin);
        extentStream.EnsureRead(hdrB, 0, hdrB.Length);
        SeSparseConstHeader hdr = Marshal.ByteArrayToStructureLittleEndian<SeSparseConstHeader>(hdrB);

        AaruLogging.Debug(MODULE_NAME, "seHdr.version = 0x{0:X16}",     hdr.version);
        AaruLogging.Debug(MODULE_NAME, "seHdr.capacity = {0}",          hdr.capacity);
        AaruLogging.Debug(MODULE_NAME, "seHdr.grainSize = {0}",         hdr.grainSize);
        AaruLogging.Debug(MODULE_NAME, "seHdr.grainTableSize = {0}",    hdr.grainTableSize);
        AaruLogging.Debug(MODULE_NAME, "seHdr.grainDirOffset = {0}",    hdr.grainDirOffset);
        AaruLogging.Debug(MODULE_NAME, "seHdr.grainDirSize = {0}",      hdr.grainDirSize);
        AaruLogging.Debug(MODULE_NAME, "seHdr.grainTablesOffset = {0}", hdr.grainTablesOffset);
        AaruLogging.Debug(MODULE_NAME, "seHdr.grainsOffset = {0}",      hdr.grainsOffset);

        if(hdr.magic != SESPARSE_CONST_MAGIC)
        {
            AaruLogging.Error(string.Format(Localization._0_is_not_an_VMware_extent, extent.Filter.Filename));

            return ErrorNumber.InvalidArgument;
        }

        // Same strict checks as QEMU, the format is not documented
        if(hdr.version        != SESPARSE_VERSION ||
           hdr.grainSize      != 8                ||
           hdr.grainTableSize != 64               ||
           hdr.flags          != 0                ||
           hdr.reserved1      != 0                ||
           hdr.reserved2      != 0                ||
           hdr.reserved3      != 0                ||
           hdr.reserved4      != 0)
        {
            AaruLogging.Error(Localization.Unsupported_SESPARSE_extent_parameters);

            return ErrorNumber.NotSupported;
        }

        if(hdr.capacity < extent.Sectors)
        {
            AaruLogging.Error(string.Format(Localization.Extent_contains_incorrect_number_of_sectors_0_1_were_expected,
                                            hdr.capacity,
                                            extent.Sectors));

            return ErrorNumber.InvalidArgument;
        }

        byte[] volB = new byte[Marshal.SizeOf<SeSparseVolatileHeader>()];
        extentStream.Seek((long)(hdr.volatileHeaderOffset * SECTOR_SIZE), SeekOrigin.Begin);
        extentStream.EnsureRead(volB, 0, volB.Length);
        SeSparseVolatileHeader vol = Marshal.ByteArrayToStructureLittleEndian<SeSparseVolatileHeader>(volB);

        if(vol.magic != SESPARSE_VOLATILE_MAGIC)
        {
            AaruLogging.Error(string.Format(Localization._0_is_not_an_VMware_extent, extent.Filter.Filename));

            return ErrorNumber.InvalidArgument;
        }

        if(vol.replayJournal != 0)
        {
            AaruLogging.Error(Localization.SESPARSE_extent_is_dirty_journal_replay_is_not_supported);

            return ErrorNumber.NotSupported;
        }

        ulong gdEntries = hdr.grainDirSize   * SECTOR_SIZE / 8;
        ulong gtEntries = hdr.grainTableSize * SECTOR_SIZE / 8;

        AaruLogging.Debug(MODULE_NAME, Localization.Reading_grain_directory);

        byte[] gdBytes = new byte[gdEntries * 8];
        extentStream.Seek((long)(hdr.grainDirOffset * SECTOR_SIZE), SeekOrigin.Begin);
        extentStream.EnsureRead(gdBytes, 0, gdBytes.Length);
        ulong[] gd = MemoryMarshal.Cast<byte, ulong>(gdBytes).ToArray();

        AaruLogging.Debug(MODULE_NAME, Localization.Reading_grain_tables);

        ulong[] table   = new ulong[gdEntries * gtEntries];
        byte[]  gtBytes = new byte[gtEntries * 8];

        for(ulong i = 0; i < gdEntries; i++)
        {
            if(gd[i] == 0) continue;

            // Allocated grain tables have 0x10000000 in the top 32 bits and their index in the bottom 32 bits
            if((gd[i] & 0xFFFFFFFF00000000) != 0x1000000000000000)
            {
                AaruLogging.Error(string.Format(Localization.Invalid_grain_table_entry_0, gd[i]));

                return ErrorNumber.InvalidArgument;
            }

            ulong gtSector = hdr.grainTablesOffset + (gd[i] & 0xFFFFFFFF) * (ulong)gtBytes.Length / SECTOR_SIZE;

            Array.Clear(gtBytes);
            extentStream.Seek((long)(gtSector * SECTOR_SIZE), SeekOrigin.Begin);
            extentStream.EnsureRead(gtBytes, 0, gtBytes.Length);

            ReadOnlySpan<ulong> gt = MemoryMarshal.Cast<byte, ulong>(gtBytes);

            for(ulong j = 0; j < gtEntries; j++)
            {
                ulong entry = gt[(int)j];

                // The top nibble is the type of the grain
                switch(entry & 0xF000000000000000)
                {
                    case 0x0000000000000000 when entry == 0:
                        break;
                    case 0x1000000000000000: // SCSI unmapped
                    case 0x2000000000000000: // Zeroes
                        table[i * gtEntries + j] = ZERO_GRAIN;

                        break;
                    case 0x3000000000000000:
                        ulong grain = (entry & 0x0FFF000000000000) >> 48 | (entry & 0x0000FFFFFFFFFFFF) << 12;
                        table[i * gtEntries + j] = hdr.grainsOffset + grain * hdr.grainSize;

                        break;
                    default:
                        AaruLogging.Error(string.Format(Localization.Invalid_grain_table_entry_0, entry));

                        return ErrorNumber.InvalidArgument;
                }
            }
        }

        extent.GrainSize  = hdr.grainSize;
        extent.GrainTable = table;

        return ErrorNumber.NoError;
    }

    /// <summary>Reads and decompresses a grain of a stream optimized extent, the same way QEMU does</summary>
    /// <param name="stream">Extent stream</param>
    /// <param name="grainOff">Sector where the grain, or its marker, starts</param>
    /// <param name="hasMarker">Compressed data is preceded by a grain marker</param>
    /// <param name="grain">Buffer that receives the decompressed grain</param>
    /// <returns>Error number indicating success or failure</returns>
    static ErrorNumber ReadCompressedGrain(Stream stream, ulong grainOff, bool hasMarker, byte[] grain)
    {
        // Marker plus compressed data can be bigger than a grain
        long   start      = (long)grainOff * SECTOR_SIZE;
        byte[] compressed = new byte[Math.Max(0, Math.Min(grain.Length * 2L, stream.Length - start))];
        stream.Seek(start, SeekOrigin.Begin);
        stream.EnsureRead(compressed, 0, compressed.Length);

        int dataStart  = 0;
        int dataLength = Math.Min(grain.Length, compressed.Length);

        if(hasMarker)
        {
            if(compressed.Length < GRAIN_MARKER_SIZE) return ErrorNumber.InvalidArgument;

            dataStart  = GRAIN_MARKER_SIZE;
            dataLength = (int)Math.Min(BitConverter.ToUInt32(compressed, 8), int.MaxValue);

            if(dataLength == 0 || dataLength > compressed.Length - GRAIN_MARKER_SIZE)
            {
                AaruLogging.Error(string.Format(Localization.Error_decompressing_grain_at_sector_0, grainOff));

                return ErrorNumber.InvalidArgument;
            }
        }

        try
        {
            using ZlibStream zStream = new(new MemoryStream(compressed, dataStart, dataLength),
                                           CompressionMode.Decompress);

            zStream.ReadAtLeast(grain, grain.Length, false);
        }
        catch(Exception ex)
        {
            AaruLogging.Exception(ex, Localization.Error_decompressing_grain_at_sector_0, grainOff);

            return ErrorNumber.InOutError;
        }

        return ErrorNumber.NoError;
    }

    /// <summary>Reads a grain directory and all the grain tables it points to</summary>
    /// <param name="stream">Extent stream</param>
    /// <param name="gdOffset">Sector of the grain directory in the extent</param>
    /// <param name="gdEntries">Number of grain directory entries</param>
    /// <param name="gtEntries">Number of entries in each grain table</param>
    /// <returns>Sector of every grain in the extent, 0 when unallocated</returns>
    static ulong[] ReadGrainTables(Stream stream, ulong gdOffset, ulong gdEntries, ulong gtEntries)
    {
        AaruLogging.Debug(MODULE_NAME, Localization.Reading_grain_directory);

        byte[] gdBytes = new byte[gdEntries * 4];
        stream.Seek((long)(gdOffset * SECTOR_SIZE), SeekOrigin.Begin);
        stream.EnsureRead(gdBytes, 0, gdBytes.Length);
        uint[] gd = MemoryMarshal.Cast<byte, uint>(gdBytes).ToArray();

        AaruLogging.Debug(MODULE_NAME, Localization.Reading_grain_tables);

        ulong[] table   = new ulong[gdEntries * gtEntries];
        byte[]  gtBytes = new byte[gtEntries * 4];

        for(ulong i = 0; i < gdEntries; i++)
        {
            // Same as QEMU, a grain directory entry of 0 is a grain table that is not allocated
            if(gd[i] == 0) continue;

            Array.Clear(gtBytes);
            stream.Seek((long)gd[i] * SECTOR_SIZE, SeekOrigin.Begin);
            stream.EnsureRead(gtBytes, 0, gtBytes.Length);

            ReadOnlySpan<uint> gt = MemoryMarshal.Cast<byte, uint>(gtBytes);

            for(ulong j = 0; j < gtEntries; j++) table[i * gtEntries + j] = gt[(int)j];
        }

        return table;
    }
}