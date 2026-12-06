// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Entropy.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Calculates the entropy of an image
//
// --[ License ] --------------------------------------------------------------
//
//     This program is free software: you can redistribute it and/or modify
//     it under the terms of the GNU General Public License as
//     published by the Free Software Foundation, either version 3 of the
//     License, or (at your option) any later version.
//
//     This program is distributed in the hope that it will be useful,
//     but WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//     GNU General Public License for more details.
//
//     You should have received a copy of the GNU General Public License
//     along with this program.  If not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Collections.Generic;
using System.IO.Hashing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Logging;

namespace Aaru.Core;

/// <summary>Media image entropy operations</summary>
public sealed class Entropy
{
    /// <summary>Sectors read at once, and between progress updates</summary>
    const uint SECTORS_PER_CHUNK = 256;
    /// <summary>Bytes read at once from byte addressable media</summary>
    const int LINEAR_CHUNK_SIZE = 1048576;
    /// <summary>Bytes counted into the 32-bit sub-tables before they are flushed, so they cannot overflow</summary>
    const int COUNT_SEGMENT_SIZE = 1 << 30;

    readonly bool       _debug;
    readonly IBaseImage _inputFormat;

    /// <summary>Initializes an instance with the specified parameters</summary>
    /// <param name="debug">Debug enabled</param>
    /// <param name="inputFormat">Media image</param>
    public Entropy(bool debug, IBaseImage inputFormat)
    {
        _debug       = debug;
        _inputFormat = inputFormat;
    }

    /// <summary>Event raised when a progress bar is needed</summary>
    public event InitProgressHandler InitProgressEvent;

    /// <summary>Event raised to update the values of a determinate progress bar</summary>
    public event UpdateProgressHandler UpdateProgressEvent;

    /// <summary>Event raised when the progress bar is not longer needed</summary>
    public event EndProgressHandler EndProgressEvent;

    /// <summary>Event raised when a progress bar is needed</summary>
    public event InitProgressHandler InitProgress2Event;

    /// <summary>Event raised to update the values of a determinate progress bar</summary>
    public event UpdateProgressHandler UpdateProgress2Event;

    /// <summary>Event raised when the progress bar is not longer needed</summary>
    public event EndProgressHandler EndProgress2Event;

    /// <summary>Calculates the tracks entropy</summary>
    /// <param name="duplicatedSectors">Checks for duplicated sectors</param>
    /// <returns>Calculated entropy</returns>
    public EntropyResults[] CalculateTracksEntropy(bool duplicatedSectors)
    {
        List<EntropyResults> entropyResults = [];

        if(_inputFormat is not IOpticalMediaImage opticalMediaImage)
        {
            AaruLogging.Error(Localization.Core.The_selected_image_does_not_support_tracks);

            return entropyResults.ToArray();
        }

        try
        {
            List<Track> inputTracks = opticalMediaImage.Tracks;
            uint        lastTrack   = inputTracks.Max(static t => t.Sequence);

            InitProgressEvent?.Invoke();

            foreach(Track currentTrack in inputTracks)
            {
                uint  trackSequence = currentTrack.Sequence;
                ulong trackSectors  = currentTrack.EndSector - currentTrack.StartSector + 1;

                EntropyResults trackEntropy = new()
                {
                    Track   = trackSequence,
                    Entropy = 0,
                    Sectors = trackSectors
                };

                UpdateProgressEvent?.Invoke(string.Format(Localization.Core.Entropying_track_0_of_1,
                                                          trackSequence,
                                                          lastTrack),
                                            trackSequence,
                                            lastTrack);

                ulong[]          entTable      = new ulong[256];
                HashSet<UInt128> uniqueSectors = duplicatedSectors ? [] : null;

                AaruLogging.Verbose(Localization.Core.Track_0_has_1_sectors, trackSequence, trackSectors);

                InitProgress2Event?.Invoke();

                ulong trackSize = ProcessSectors(trackSectors,
                                                 entTable,
                                                 uniqueSectors,
                                                 (ulong address, uint length, out byte[] buffer) =>
                                                     opticalMediaImage.ReadSectors(address,
                                                                                   length,
                                                                                   trackSequence,
                                                                                   out buffer,
                                                                                   out _),
                                                 (ulong address, out byte[] buffer) =>
                                                     opticalMediaImage.ReadSector(address,
                                                                                  trackSequence,
                                                                                  out buffer,
                                                                                  out _),
                                                 done => UpdateProgress2Event?.Invoke(string.Format(Localization.Core
                                                                                              .Entropying_sector_0_of_track_1,
                                                                                          done,
                                                                                          trackSequence),
                                                                                      (long)done,
                                                                                      (long)trackSectors));

                EndProgress2Event?.Invoke();

                trackEntropy.Entropy = ComputeEntropy(entTable, trackSize);

                if(duplicatedSectors) trackEntropy.UniqueSectors = uniqueSectors.Count;

                entropyResults.Add(trackEntropy);
            }

            EndProgressEvent?.Invoke();
        }
        catch(Exception ex)
        {
            if(_debug)
                AaruLogging.Exception(ex, Localization.Core.Could_not_get_tracks_because_0, ex.Message);
            else
                AaruLogging.Error(Localization.Core.Unable_to_get_separate_tracks_not_calculating_their_entropy);
        }

        return entropyResults.ToArray();
    }

    /// <summary>Calculates the media entropy for block addressable media</summary>
    /// <param name="duplicatedSectors">Checks for duplicated sectors</param>
    /// <returns>Calculated entropy</returns>
    public EntropyResults CalculateMediaEntropy(bool duplicatedSectors)
    {
        EntropyResults entropy = new()
        {
            Entropy = 0
        };

        if(_inputFormat is not IMediaImage mediaImage) return entropy;

        ulong[]          entTable      = new ulong[256];
        HashSet<UInt128> uniqueSectors = duplicatedSectors ? [] : null;
        ulong            sectors       = mediaImage.Info.Sectors;

        entropy.Sectors = sectors;
        AaruLogging.WriteLine(Localization.Core.Sectors_0, sectors);
        InitProgressEvent?.Invoke();

        ulong diskSize = ProcessSectors(sectors,
                                        entTable,
                                        uniqueSectors,
                                        (ulong address, uint length, out byte[] buffer) =>
                                            mediaImage.ReadSectors(address, false, length, out buffer, out _),
                                        (ulong address, out byte[] buffer) =>
                                            mediaImage.ReadSector(address, false, out buffer, out _),
                                        done => UpdateProgressEvent?.Invoke(string.Format(Localization.Core
                                                                                     .Entropying_sector_0,
                                                                                 done),
                                                                            (long)done,
                                                                            (long)sectors));

        EndProgressEvent?.Invoke();

        entropy.Entropy = ComputeEntropy(entTable, diskSize);

        if(duplicatedSectors) entropy.UniqueSectors = uniqueSectors.Count;

        return entropy;
    }

    /// <summary>Calculates the media entropy for byte addressable media</summary>
    /// <returns>Calculated entropy</returns>
    public EntropyResults CalculateLinearMediaEntropy()
    {
        EntropyResults entropy = new()
        {
            Entropy = 0
        };

        if(_inputFormat is not IByteAddressableImage byteAddressableImage) return entropy;

        ulong[] entTable  = new ulong[256];
        ulong   totalRead = 0;
        ulong   size      = _inputFormat.Info.Sectors;

        entropy.Sectors = size;
        AaruLogging.WriteLine(Localization.Core._0_bytes, size);
        InitProgressEvent?.Invoke();

        byte[] data = new byte[(int)Math.Min(LINEAR_CHUNK_SIZE, Math.Max(size, 1))];

        while(totalRead < size)
        {
            int toRead = (int)Math.Min((ulong)data.Length, size - totalRead);

            ErrorNumber errno = byteAddressableImage.ReadBytesAt((long)totalRead, data, 0, toRead, out int bytesRead);

            if(errno != ErrorNumber.NoError)
            {
                AaruLogging.Error(string.Format(Localization.Core.Error_0_while_reading_data__not_continuing, errno));

                EndProgressEvent?.Invoke();

                return entropy;
            }

            if(bytesRead <= 0) break;

            CountBytes(data.AsSpan(0, bytesRead), entTable);
            totalRead += (ulong)bytesRead;

            UpdateProgressEvent?.Invoke(string.Format(Localization.Core._0_bytes, totalRead),
                                        (long)totalRead,
                                        (long)size);
        }

        EndProgressEvent?.Invoke();

        entropy.Entropy = ComputeEntropy(entTable, totalRead);

        return entropy;
    }

    /// <summary>
    ///     Reads <paramref name="sectorCount" /> sectors starting at 0, counting their bytes and, when
    ///     <paramref name="uniqueSectors" /> is not null, the distinct sectors among them.
    /// </summary>
    /// <param name="sectorCount">How many sectors to read</param>
    /// <param name="entTable">Byte frequency table to add to</param>
    /// <param name="uniqueSectors">Hashes of the sectors seen, or null not to look for duplicates</param>
    /// <param name="readSectors">Reads several sectors</param>
    /// <param name="readSector">Reads one sector</param>
    /// <param name="reportProgress">Receives how many sectors have been processed</param>
    /// <returns>How many bytes were counted</returns>
    static ulong ProcessSectors(ulong sectorCount, ulong[] entTable, HashSet<UInt128> uniqueSectors,
                                ReadSectorsHandler readSectors, ReadSectorHandler readSector,
                                Action<ulong> reportProgress)
    {
        ulong totalSize = 0;

        for(ulong i = 0; i < sectorCount; i += SECTORS_PER_CHUNK)
        {
            uint length  = (uint)Math.Min(SECTORS_PER_CHUNK, sectorCount - i);
            bool batched = false;

            // Sector lengths may vary from one sector to the next, so a buffer holding several sectors cannot be
            // split reliably: duplicate detection reads them one by one.
            if(uniqueSectors is null && length > 1)
            {
                ErrorNumber errno = readSectors(i, length, out byte[] buffer);

                if(errno == ErrorNumber.NoError && buffer is not null)
                {
                    CountBytes(buffer, entTable);
                    totalSize += (ulong)buffer.LongLength;
                    batched   =  true;
                }
            }

            if(!batched)
            {
                for(ulong j = i; j < i + length; j++)
                {
                    ErrorNumber errno = readSector(j, out byte[] sector);

                    if(errno != ErrorNumber.NoError || sector is null)
                    {
                        AaruLogging.Error(string.Format(Localization.Core.Error_0_while_reading_sector_1_continuing,
                                                        errno,
                                                        j));

                        continue;
                    }

                    uniqueSectors?.Add(XxHash128.HashToUInt128(sector));

                    CountBytes(sector, entTable);
                    totalSize += (ulong)sector.LongLength;
                }
            }

            reportProgress(i + length);
        }

        return totalSize;
    }

    /// <summary>Adds the frequency of every byte value in <paramref name="data" /> to <paramref name="table" /></summary>
    /// <param name="data">Data to count</param>
    /// <param name="table">Frequency table of 256 entries</param>
    internal static void CountBytes(ReadOnlySpan<byte> data, ulong[] table)
    {
        // Four interleaved sub-tables, so runs of the same byte value do not stall on a single counter
        Span<uint> counts = stackalloc uint[1024];

        while(data.Length > 0)
        {
            ReadOnlySpan<byte> segment = data.Length > COUNT_SEGMENT_SIZE ? data[..COUNT_SEGMENT_SIZE] : data;
            data = data[segment.Length..];

            counts.Clear();
            ref uint c = ref MemoryMarshal.GetReference(counts);

            int i = 0;

            for(; i <= segment.Length - 8; i += 8)
            {
                ulong v = MemoryMarshal.Read<ulong>(segment[i..]);

                Unsafe.Add(ref c, (int)(v & 0xFF))++;
                Unsafe.Add(ref c, 256 + (int)(v >> 8  & 0xFF))++;
                Unsafe.Add(ref c, 512 + (int)(v >> 16 & 0xFF))++;
                Unsafe.Add(ref c, 768 + (int)(v >> 24 & 0xFF))++;
                Unsafe.Add(ref c, (int)(v >> 32 & 0xFF))++;
                Unsafe.Add(ref c, 256 + (int)(v >> 40 & 0xFF))++;
                Unsafe.Add(ref c, 512 + (int)(v >> 48 & 0xFF))++;
                Unsafe.Add(ref c, 768 + (int)(v >> 56))++;
            }

            for(; i < segment.Length; i++) counts[segment[i]]++;

            for(int b = 0; b < 256; b++)
                table[b] += (ulong)counts[b] + counts[256 + b] + counts[512 + b] + counts[768 + b];
        }
    }

    /// <summary>Calculates the Shannon entropy, in bits per byte, of a byte frequency table</summary>
    /// <param name="table">Frequency table of 256 entries</param>
    /// <param name="total">Total number of bytes counted</param>
    /// <returns>Entropy, between 0 and 8, or 0 if nothing was counted</returns>
    internal static double ComputeEntropy(ulong[] table, ulong total)
    {
        if(total == 0) return 0;

        double entropy = 0;

        foreach(ulong count in table)
        {
            if(count == 0) continue;

            double frequency = count / (double)total;
            entropy -= frequency * Math.Log2(frequency);
        }

        return entropy;
    }

    delegate ErrorNumber ReadSectorHandler(ulong address, out byte[] buffer);

    delegate ErrorNumber ReadSectorsHandler(ulong address, uint length, out byte[] buffer);
}

/// <summary>Entropy results</summary>
public struct EntropyResults
{
    /// <summary>Track number, if applicable</summary>
    public uint   Track;
    /// <summary>Entropy</summary>
    public double Entropy;
    /// <summary>Number of unique sectors</summary>
    public int?   UniqueSectors;
    /// <summary>Number of total sectors</summary>
    public ulong  Sectors;
}