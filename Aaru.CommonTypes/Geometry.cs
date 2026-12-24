// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Geometry.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : CommonTypes.
//
// --[ Description ] ----------------------------------------------------------
//
//     Includes geometry for several medias.
//
// --[ License ] --------------------------------------------------------------
//
//     Permission is hereby granted, free of charge, to any person obtaining a
//     copy of this software and associated documentation files (the
//     "Software"), to deal in the Software without restriction, including
//     without limitation the rights to use, copy, modify, merge, publish,
//     distribute, sublicense, and/or sell copies of the Software, and to
//     permit persons to whom the Software is furnished to do so, subject to
//     the following conditions:
//
//     The above copyright notice and this permission notice shall be included
//     in all copies or substantial portions of the Software.
//
//     THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS
//     OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
//     MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT.
//     IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY
//     CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT,
//     TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE
//     SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System.Collections.Generic;
using System.Linq;

namespace Aaru.CommonTypes;

/// <summary>Handles CHS geometries</summary>
public static class Geometry
{
    /// <summary>List of known disk geometries</summary>
    public static readonly (ushort cylinders, byte heads, ushort sectorsPerTrack, uint bytesPerSector, MediaEncoding
        encoding, bool variableSectorsPerTrack, MediaType type)[] KnownGeometries =
        [
            (32, 1, 8, 319, MediaEncoding.FM, false, MediaType.IBM23FD),
            (35, 1, 1, 3584, MediaEncoding.FM, false, MediaType.EMU_525_SS_SD),
            (35, 1, 9, 256, MediaEncoding.FM, false, MediaType.ECMA_66),
            (35, 1, 13, 256, MediaEncoding.AppleGCR, false, MediaType.Apple32SS),
            (35, 1, 16, 256, MediaEncoding.MFM, false, MediaType.MetaFloppy_Mod_I),
            (35, 1, 16, 256, MediaEncoding.AppleGCR, false, MediaType.Apple33SS),
            (35, 1, 19, 256, MediaEncoding.CommodoreGCR, false, MediaType.CBM_1540),
            (35, 2, 13, 256, MediaEncoding.AppleGCR, false, MediaType.Apple32DS),
            (35, 2, 16, 256, MediaEncoding.AppleGCR, false, MediaType.Apple33DS),
            (35, 2, 19, 256, MediaEncoding.CommodoreGCR, false, MediaType.CBM_1571),
            (40, 1, 8, 512, MediaEncoding.MFM, false, MediaType.DOS_525_SS_DD_8),
            (40, 1, 9, 512, MediaEncoding.MFM, false, MediaType.DOS_525_SS_DD_9),
            (40, 1, 10, 256, MediaEncoding.FM, false, MediaType.ACORN_525_SS_SD_40),
            (40, 1, 16, 256, MediaEncoding.MFM, false, MediaType.ACORN_525_SS_DD_40),
            (40, 1, 18, 128, MediaEncoding.FM, false, MediaType.ATARI_525_SD),
            (40, 1, 18, 256, MediaEncoding.MFM, false, MediaType.ATARI_525_DD),
            (40, 1, 19, 256, MediaEncoding.CommodoreGCR, false, MediaType.CBM_1540_Ext),
            (40, 1, 26, 128, MediaEncoding.MFM, false, MediaType.ATARI_525_ED),
            (40, 2, 8, 512, MediaEncoding.MFM, false, MediaType.DOS_525_DS_DD_8),
            (40, 2, 9, 512, MediaEncoding.MFM, false, MediaType.DOS_525_DS_DD_9),
            (40, 2, 16, 256, MediaEncoding.FM, false, MediaType.ECMA_70),
            (70, 2, 9, 512, MediaEncoding.MFM, false, MediaType.Apricot_35),
            (74, 1, 8, 512, MediaEncoding.FM, false, MediaType.IBM33FD_512),
            (74, 1, 15, 256, MediaEncoding.FM, false, MediaType.IBM33FD_256),
            (74, 1, 26, 128, MediaEncoding.FM, false, MediaType.IBM33FD_128),
            (74, 2, 8, 1024, MediaEncoding.MFM, false, MediaType.IBM53FD_1024),
            (74, 2, 15, 256, MediaEncoding.FM, false, MediaType.IBM43FD_256),
            (74, 2, 15, 512, MediaEncoding.MFM, false, MediaType.IBM53FD_512),
            (74, 2, 26, 128, MediaEncoding.FM, false, MediaType.IBM43FD_128),
            (74, 2, 26, 256, MediaEncoding.MFM, false, MediaType.IBM53FD_256),
            (77, 1, 16, 256, MediaEncoding.MFM, false, MediaType.MetaFloppy_Mod_II),
            (77, 1, 26, 128, MediaEncoding.FM, false, MediaType.RX01),
            (77, 1, 26, 256, MediaEncoding.MFM, false, MediaType.RX02),
            (77, 2, 8, 1024, MediaEncoding.MFM, false, MediaType.NEC_525_HD),
            (77, 2, 15, 512, MediaEncoding.MFM, false, MediaType.ECMA_99_15),
            (77, 2, 26, 128, MediaEncoding.FM, false, MediaType.NEC_8_SD),
            (77, 2, 26, 256, MediaEncoding.MFM, false, MediaType.RX03),
            (80, 1, 8, 512, MediaEncoding.MFM, false, MediaType.DOS_35_SS_DD_8),
            (80, 1, 9, 512, MediaEncoding.MFM, false, MediaType.DOS_35_SS_DD_9),
            (80, 1, 10, 256, MediaEncoding.FM, false, MediaType.ACORN_525_SS_SD_80),
            (80, 1, 10, 512, MediaEncoding.AppleGCR, true, MediaType.AppleSonySS),
            (80, 1, 10, 512, MediaEncoding.MFM, false, MediaType.RX50),
            (80, 1, 11, 512, MediaEncoding.MFM, false, MediaType.ATARI_35_SS_DD_11),
            (80, 1, 16, 256, MediaEncoding.MFM, false, MediaType.ACORN_525_SS_DD_80),
            (80, 2, 1, 2560, MediaEncoding.Arburg, false, MediaType.ARBURG_DATA),
            (80, 2, 1, 3584, MediaEncoding.FM, false, MediaType.EMU_525_DS_SD),
            (80, 2, 1, 3840, MediaEncoding.Arburg, false, MediaType.ARBURG_SYSTEM),
            (80, 2, 5, 1024, MediaEncoding.MFM, false, MediaType.ACORN_35_DS_DD),
            (80, 2, 8, 512, MediaEncoding.MFM, false, MediaType.DOS_35_DS_DD_8),
            (80, 2, 9, 512, MediaEncoding.MFM, false, MediaType.DOS_35_DS_DD_9),
            (80, 2, 10, 512, MediaEncoding.AppleGCR, true, MediaType.AppleSonyDS),
            (80, 2, 10, 512, MediaEncoding.MFM, false, MediaType.CBM_35_DD),
            (80, 2, 10, 1024, MediaEncoding.MFM, false, MediaType.ACORN_35_DS_HD),
            (80, 2, 11, 512, MediaEncoding.MFM, false, MediaType.CBM_AMIGA_35_DD),
            (80, 2, 15, 512, MediaEncoding.MFM, false, MediaType.DOS_525_HD),
            (80, 2, 16, 256, MediaEncoding.FM, false, MediaType.ECMA_78),
            (80, 2, 16, 256, MediaEncoding.MFM, false, MediaType.ACORN_525_DS_DD),
            (80, 2, 18, 512, MediaEncoding.MFM, false, MediaType.DOS_35_HD),
            (80, 2, 19, 512, MediaEncoding.MFM, false, MediaType.XDF_525),
            (80, 2, 21, 512, MediaEncoding.MFM, false, MediaType.DMF),
            (80, 2, 22, 512, MediaEncoding.MFM, false, MediaType.CBM_AMIGA_35_HD),
            (80, 2, 23, 512, MediaEncoding.MFM, false, MediaType.XDF_35),
            (80, 2, 36, 512, MediaEncoding.MFM, false, MediaType.DOS_35_ED),
            (82, 2, 10, 512, MediaEncoding.MFM, false, MediaType.FDFORMAT_35_DD),
            (82, 2, 17, 512, MediaEncoding.MFM, false, MediaType.FDFORMAT_525_HD),
            (82, 2, 21, 512, MediaEncoding.MFM, false, MediaType.FDFORMAT_35_HD),
            (240, 2, 38, 512, MediaEncoding.MFM, false, MediaType.NEC_35_TD),
            (753, 2, 27, 512, MediaEncoding.MFM, false, MediaType.Floptical),

            // Following ones are what the device itself report, not the physical geometry
            (154, 16, 32, 512, MediaEncoding.MFM, false, MediaType.PocketZip),
            (262, 32, 56, 512, MediaEncoding.MFM, false, MediaType.LS240),
            (963, 8, 32, 512, MediaEncoding.MFM, false, MediaType.LS120),
            (1021, 64, 32, 512, MediaEncoding.MFM, false, MediaType.Jaz),
            (1024, 2, 32, 512, MediaEncoding.MFM, false, MediaType.FD32MB)
        ];

    /// <summary>
    ///     Floppy layouts that are not a standard geometry but are valid ones, whose filesystems span all their tracks:
    ///     extended formats of DOS formatting tools and CP/M formats. The media type is the physical medium they are
    ///     written on, Unknown when it is not known. A disk that matches one has no tracks past its geometry.
    /// </summary>
    public static readonly (ushort cylinders, byte heads, ushort sectorsPerTrack, uint bytesPerSector, MediaEncoding
        encoding, MediaType type)[] KnownFloppyLayouts =
        [
            // 5.25" double density: FDFORMAT, FreeDOS, Linux
            (40, 1, 10, 512, MediaEncoding.MFM, MediaType.DOS_525_SS_DD_9),  // 200K
            (41, 1, 10, 512, MediaEncoding.MFM, MediaType.DOS_525_SS_DD_9),  // 205K
            (40, 2, 10, 512, MediaEncoding.MFM, MediaType.DOS_525_DS_DD_9),  // 400K
            (41, 2, 10, 512, MediaEncoding.MFM, MediaType.DOS_525_DS_DD_9),  // 410K
            (42, 2, 10, 512, MediaEncoding.MFM, MediaType.DOS_525_DS_DD_9),  // 420K

            // 3.5" double density: HxC, QCOPY, FDFORMAT, Linux, Atari
            (82, 2, 9, 512, MediaEncoding.MFM, MediaType.DOS_35_DS_DD_9),  // 738K
            (83, 2, 9, 512, MediaEncoding.MFM, MediaType.DOS_35_DS_DD_9),  // 747K
            (83, 2, 10, 512, MediaEncoding.MFM, MediaType.DOS_35_DS_DD_9), // 830K
            (84, 2, 10, 512, MediaEncoding.MFM, MediaType.DOS_35_DS_DD_9), // 840K
            (82, 2, 11, 512, MediaEncoding.MFM, MediaType.DOS_35_DS_DD_9), // 902K
            (80, 2, 13, 512, MediaEncoding.MFM, MediaType.DOS_35_DS_DD_9), // 1040K
            (80, 2, 14, 512, MediaEncoding.MFM, MediaType.DOS_35_DS_DD_9), // 1120K

            // 5.25" high density: HxC, QCOPY
            (82, 2, 15, 512, MediaEncoding.MFM, MediaType.DOS_525_HD), // 1.23M
            (80, 2, 17, 512, MediaEncoding.MFM, MediaType.DOS_525_HD), // 1360K

            // 3.5" high density: HxC, QCOPY, FDFORMAT, FreeDOS, Linux
            (82, 2, 18, 512, MediaEncoding.MFM, MediaType.DOS_35_HD), // 1.476M
            (83, 2, 18, 512, MediaEncoding.MFM, MediaType.DOS_35_HD), // 1.494M
            (80, 2, 20, 512, MediaEncoding.MFM, MediaType.DOS_35_HD), // 1.6M
            (82, 2, 20, 512, MediaEncoding.MFM, MediaType.DOS_35_HD), // 1.64M
            (83, 2, 20, 512, MediaEncoding.MFM, MediaType.DOS_35_HD), // 1.66M
            (83, 2, 21, 512, MediaEncoding.MFM, MediaType.DOS_35_HD), // 1.743M
            (84, 2, 21, 512, MediaEncoding.MFM, MediaType.DOS_35_HD), // 1.764M
            (85, 2, 21, 512, MediaEncoding.MFM, MediaType.DOS_35_HD), // 1.785M
            (80, 2, 24, 512, MediaEncoding.MFM, MediaType.DOS_35_HD), // 1.92M

            // 3.5" extra density: FreeDOS, Linux
            (80, 2, 40, 512, MediaEncoding.MFM, MediaType.DOS_35_ED), // 3.2M
            (80, 2, 42, 512, MediaEncoding.MFM, MediaType.DOS_35_ED), // 3.36M
            (83, 2, 42, 512, MediaEncoding.MFM, MediaType.DOS_35_ED), // 3.486M
            (80, 2, 44, 512, MediaEncoding.MFM, MediaType.DOS_35_ED), // 3.52M
            (80, 2, 48, 512, MediaEncoding.MFM, MediaType.DOS_35_ED), // 3.84M

            // Casio FZ-1 sampler: 1.28M
            (80, 2, 8, 1024, MediaEncoding.MFM, MediaType.DOS_35_HD),

            // 42 tracks of 17 sectors of 256 bytes, as the bitstream of DSKA0241 of the Gotek test set has them
            (42, 1, 17, 256, MediaEncoding.MFM, MediaType.Unknown),

            // CP/M formats, from the definitions of the CP/M filesystem
            (35, 1, 10, 512, MediaEncoding.MFM, MediaType.Unknown), // Superbrain JR
            (35, 1, 13, 256, MediaEncoding.MFM, MediaType.Unknown), // Apple // CPM card 13-sector
            (35, 1, 16, 256, MediaEncoding.MFM, MediaType.Unknown), // Apple // CPM card 16-sector
            (35, 1, 18, 128, MediaEncoding.FM, MediaType.Unknown), // TRS-80 Model 1, Omikron CP/M
            (35, 2, 5, 1024, MediaEncoding.MFM, MediaType.Unknown), // Digilog 2500
            (35, 2, 10, 512, MediaEncoding.MFM, MediaType.Unknown), // Compustar Model 30, Gnat System 10, Michels and Kleberhof...
            (35, 2, 16, 128, MediaEncoding.FM, MediaType.Unknown), // Kontron/Zeiss
            (35, 2, 16, 256, MediaEncoding.MFM, MediaType.Unknown), // ITT 3030
            (40, 1, 4, 1024, MediaEncoding.MFM, MediaType.Unknown), // Advanced Digital Super 6
            (40, 1, 5, 1024, MediaEncoding.MFM, MediaType.Unknown), // ATR-8000, Intuit, Kaypro Advent TurboROM, Morrow 5/11/34,...
            (40, 1, 8, 512, MediaEncoding.MFM, MediaType.Unknown), // CPC-STD 154K Ibm-Cpm86 40trk 8sct 64dir 1Kpb Side 1, Cole...
            (40, 1, 9, 512, MediaEncoding.MFM, MediaType.Unknown), // Actrix (Access Matrix), Amstrad CPC System, Amstrad CPC-D...
            (40, 1, 10, 256, MediaEncoding.FM, MediaType.Unknown), // Osborne 1, Zenith Z-37 Disk
            (40, 1, 10, 512, MediaEncoding.MFM, MediaType.Unknown), // Amigo, Ampro, Columbia M64, Cromemco CDOS, Cromemco CP/M,...
            (40, 1, 16, 128, MediaEncoding.FM, MediaType.Unknown), // Research Machines Limited 380Z
            (40, 1, 16, 256, MediaEncoding.MFM, MediaType.Unknown), // ABC-80, Adler Textriter, Bitelex, Compugraphic MCS-5, Exi...
            (40, 1, 17, 256, MediaEncoding.MFM, MediaType.Unknown), // Spectravideo, Spectravideo 318/328, Xerox 16/8, 820 II, X...
            (40, 1, 18, 128, MediaEncoding.FM, MediaType.Unknown), // Cromemco CDOS, NCHQ System II, Potter & Brumfield, Xerox ...
            (40, 1, 18, 256, MediaEncoding.MFM, MediaType.Unknown), // Arisia, Bondwell 12, LNW 2, Lobo Max-80, Olivetti ETV300,...
            (40, 1, 30, 128, MediaEncoding.MFM, MediaType.Unknown), // Superbrain
            (40, 2, 4, 1024, MediaEncoding.MFM, MediaType.Unknown), // Advanced Digital Super 6, Advanced Digital TurboDOS 312K,...
            (40, 2, 5, 1024, MediaEncoding.MFM, MediaType.Unknown), // ATR-8000, Advanced Digital TurboDOS 366K, CCS (1024 bytes...
            (40, 2, 8, 512, MediaEncoding.MFM, MediaType.Unknown), // CPC 154K Ibm-Cpm86 40trk 8sct 64dir 1Kpb Side 2, Coleco A...
            (40, 2, 9, 512, MediaEncoding.MFM, MediaType.Unknown), // Actrix (Access Matrix), Amstrad CPC 6128, Amstrad PCW 851...
            (40, 2, 10, 512, MediaEncoding.MFM, MediaType.Unknown), // Amigo, Ampro, Amstrad CPC ParaDOS 40D, Associate, Avatar,...
            (40, 2, 16, 256, MediaEncoding.MFM, MediaType.Unknown), // A. B. Dick Magna III, Cykey, Direct 1025, Epson QX-10 (25...
            (40, 2, 17, 256, MediaEncoding.MFM, MediaType.Unknown), // Spectravideo, Spectravideo SV-328, Xerox 16/8, 820-II, Xe...
            (40, 2, 18, 256, MediaEncoding.MFM, MediaType.Unknown), // Bondwell 14, Burr-Brown, CCS (256 bytes/sector), Formula ...
            (41, 1, 10, 512, MediaEncoding.MFM, MediaType.Unknown), // Amstrad CPC ParaDOS 41
            (42, 1, 9, 512, MediaEncoding.MFM, MediaType.Unknown), // CPC 178K System 42trk 9sct 64dir 1Kpb Side 1
            (42, 2, 9, 512, MediaEncoding.MFM, MediaType.Unknown), // CPC 178K System 42trk 9sct 64dir 1Kpb Side 2, CPC 187K Da...
            (43, 1, 9, 512, MediaEncoding.MFM, MediaType.Unknown), // Extended CPC 3" 43-track
            (60, 1, 9, 512, MediaEncoding.MFM, MediaType.Unknown), // CPC 253K System 60trk 9sct 64dir 1Kpb Side 1
            (60, 2, 9, 512, MediaEncoding.MFM, MediaType.Unknown), // CPC 253K System 60trk 9sct 64dir 1Kpb Side 2
            (66, 1, 16, 256, MediaEncoding.FM, MediaType.Unknown), // Hewlett Packard HP 125
            (66, 1, 16, 256, MediaEncoding.MFM, MediaType.Unknown), // Hewlett Packard HP 125
            (70, 1, 9, 512, MediaEncoding.MFM, MediaType.Unknown), // Jonos
            (70, 1, 16, 256, MediaEncoding.MFM, MediaType.Unknown), // Sony SMC-70
            (70, 2, 16, 256, MediaEncoding.MFM, MediaType.Unknown), // ITT 3030, Sel ITT 3030
            (77, 1, 8, 1024, MediaEncoding.MFM, MediaType.Unknown), // Alspa, Compupro (Viasyn) 8/16, IMS 5000 TurboDOS, NEC APC...
            (77, 1, 9, 1024, MediaEncoding.MFM, MediaType.Unknown), // Big Board SWP 1024 bytes/sector, Digital Group, TVC-80 FD...
            (77, 1, 15, 512, MediaEncoding.MFM, MediaType.Unknown), // Altos, Big Board (512 bytes/sector), CCS 2442, Compupro (...
            (77, 1, 16, 512, MediaEncoding.MFM, MediaType.Unknown), // EXO, TRS-80, Pickles & Trout CP/M, Zenith/Heath H89/H90 M...
            (77, 1, 17, 512, MediaEncoding.MFM, MediaType.Unknown), // Pulsar LBB
            (77, 1, 26, 128, MediaEncoding.FM, MediaType.Unknown), // Altos, Generic CP/M
            (77, 1, 26, 256, MediaEncoding.MFM, MediaType.Unknown), // Compupro (Viasyn), Molecular, S.D. Systems, TRS-80 Model ...
            (77, 1, 30, 256, MediaEncoding.MFM, MediaType.Unknown), // Lobo CP/M 2.2
            (77, 2, 8, 1024, MediaEncoding.MFM, MediaType.Unknown), // Advanced Digital Super 8, BOSS TurboDOS, CCS 8, Compupro ...
            (77, 2, 10, 512, MediaEncoding.MFM, MediaType.Unknown), // Hazeltine
            (77, 2, 15, 512, MediaEncoding.MFM, MediaType.Unknown), // Altos, Big Board (512 bytes/sector), EXO, Ithaca Intersys...
            (77, 2, 16, 256, MediaEncoding.MFM, MediaType.Unknown), // Kontron Transient Recorder- DSDD 96 tpi 5.25"/3.5"
            (77, 2, 16, 512, MediaEncoding.MFM, MediaType.Unknown), // CDC-110 Viking, Cromemco CDOS, TRS-80 II/12/16 Pickles & ...
            (77, 2, 26, 128, MediaEncoding.FM, MediaType.Unknown), // Altos
            (77, 2, 26, 256, MediaEncoding.MFM, MediaType.Unknown), // Compupro (Viasyn) 256 bytes/sector, Graco OM-5000, Hagiwa...
            (80, 1, 5, 1024, MediaEncoding.MFM, MediaType.Unknown), // Ampro, Archive I, Eagle I, II
            (80, 1, 8, 512, MediaEncoding.MFM, MediaType.Unknown), // Macsym 150
            (80, 1, 9, 512, MediaEncoding.MFM, MediaType.Unknown), // Amstrad B360K, Amstrad CPC 6128 Side 1, Amstrad CPC464, C...
            (80, 1, 10, 256, MediaEncoding.FM, MediaType.Unknown), // MUPD/MDISK, Side I
            (80, 1, 10, 512, MediaEncoding.MFM, MediaType.Unknown), // Amstrad CPC ParaDOS 80, Beehive Microbee, COLEX 850, DEC ...
            (80, 1, 16, 256, MediaEncoding.MFM, MediaType.Unknown), // Ericsson DTC, Monroe 8800 Series, NEC PC 8500/8431A, Star...
            (80, 1, 18, 256, MediaEncoding.MFM, MediaType.Unknown), // Bondwell 2, Ithaca Intersystems, Olivetti ETV 112, S.D. S...
            (80, 2, 4, 1024, MediaEncoding.MFM, MediaType.Unknown), // Advanced Digital Super 6, Cashcom 100
            (80, 2, 5, 1024, MediaEncoding.MFM, MediaType.Unknown), // Advanced Controls, Ampro, Archive II & III, Aster CT-80, ...
            (80, 2, 8, 512, MediaEncoding.MFM, MediaType.Unknown), // Allen-Bradley Advisor+, Compis, Discovery, Globe 101, Lan...
            (80, 2, 9, 512, MediaEncoding.MFM, MediaType.Unknown), // Altos Series 5, Amstrad CPC 6128, Amstrad CPC 6128 Side 2...
            (80, 2, 10, 256, MediaEncoding.FM, MediaType.Unknown), // MUPD/MDISK, Side II
            (80, 2, 10, 256, MediaEncoding.MFM, MediaType.Unknown), // Acorn CPM
            (80, 2, 10, 512, MediaEncoding.MFM, MediaType.Unknown), // Amstrad CPC ROMDOS D10, Amstrad CPC ROMDOS D20, Amstrad C...
            (80, 2, 16, 256, MediaEncoding.MFM, MediaType.Unknown), // ATT-7700, Apple // CPM card special, Barudan, Epson QX-16...
            (80, 2, 17, 512, MediaEncoding.MFM, MediaType.Unknown), // Techron TEF 12
            (80, 2, 18, 256, MediaEncoding.MFM, MediaType.Unknown), // Multitech MIC-540, S.D. Systems 80 track, Teletek Systema...
            (80, 2, 18, 512, MediaEncoding.MFM, MediaType.Unknown), // Coleco ADAM, 1.44M
            (83, 2, 10, 512, MediaEncoding.MFM, MediaType.Unknown), // DiskPara 824K Format 83trk 10sct 192dir 2Kpb Two Sides
            (84, 2, 9, 512, MediaEncoding.MFM, MediaType.Unknown), // Amstrad PCW Joyce
            (84, 2, 10, 512, MediaEncoding.MFM, MediaType.Unknown) // Amstrad PCW Joyce
        ];

    /// <summary>
    ///     Media types with the geometry of one in <see cref="KnownGeometries" /> on disks of another size: only the
    ///     size of the drive tells them apart, so <see cref="GetMediaType" /> never gives them
    /// </summary>
    public static readonly (ushort cylinders, byte heads, ushort sectorsPerTrack, uint bytesPerSector, MediaEncoding
        encoding, bool variableSectorsPerTrack, MediaType type)[] OtherSizeGeometries =
        [
            (77, 2, 8, 1024, MediaEncoding.MFM, false, MediaType.NEC_35_HD_8),  // NEC 2HD, as NEC_525_HD
            (80, 2, 15, 512, MediaEncoding.MFM, false, MediaType.NEC_35_HD_15), // 1.2 MB, as DOS_525_HD
            (40, 1, 9, 512, MediaEncoding.MFM, false, MediaType.CompactFloppy), // Amstrad PCW, Spectrum +3, as DOS
            (80, 2, 9, 512, MediaEncoding.MFM, false, MediaType.CompactFloppy), // Amstrad PCW 720K (CF2DD)
            (80, 2, 1, 3584, MediaEncoding.FM, false, MediaType.EMU_35_DS_SD)   // E-mu SP-1200, as the Emulator II
        ];

    /// <summary>
    ///     Media types with the geometry of one in <see cref="KnownGeometries" /> on disks of the same size, their
    ///     sectors numbered alike: only what is recorded on the disk tells them apart, so <see cref="GetMediaType" />
    ///     never gives them, and they come after the usual one
    /// </summary>
    public static readonly (ushort cylinders, byte heads, ushort sectorsPerTrack, uint bytesPerSector, MediaEncoding
        encoding, bool variableSectorsPerTrack, MediaType type)[] SharedGeometries =
        [
            (40, 1, 8, 512, MediaEncoding.MFM, false, MediaType.ADAM_525_SS_DD), // Coleco Adam, as DOS_525_SS_DD_8
            (40, 2, 8, 512, MediaEncoding.MFM, false, MediaType.ADAM_525_DS_DD)  // Coleco Adam, as DOS_525_DS_DD_8
        ];

    /// <summary>
    ///     Geometries of machines that share them with others, told apart by the number their sectors count from: the
    ///     sector ID of the first sector of a track. They come before the geometries alone.
    /// </summary>
    public static readonly (ushort cylinders, byte heads, ushort sectorsPerTrack, uint bytesPerSector, MediaEncoding
        encoding, ushort firstSectorId, MediaType type)[] NumberedGeometries =
        [
            (80, 1, 16, 256, MediaEncoding.MFM, 1, MediaType.THOMSON_35_SS_DD),  // Acorn ADFS counts from 0
            (40, 1, 16, 256, MediaEncoding.MFM, 1, MediaType.THOMSON_525_SS_DD), // Acorn ADFS counts from 0
            (40, 1, 16, 128, MediaEncoding.FM, 1, MediaType.THOMSON_525_SS_SD),
            (80, 2, 16, 256, MediaEncoding.MFM, 1, MediaType.TRDOS_525_DS_DD), // Acorn ADFS counts from 0
            (80, 2, 16, 256, MediaEncoding.MFM, 1, MediaType.TRDOS_35_DS_DD),
            (35, 1, 10, 256, MediaEncoding.FM, 0, MediaType.TRS80_525_SS_SD_35),
            (40, 1, 18, 256, MediaEncoding.MFM, 0, MediaType.TRS80_525_SS_DD), // Atari counts from 1
            (40, 2, 18, 256, MediaEncoding.MFM, 0, MediaType.TRS80_525_DS_DD),
            (66, 1, 16, 256, MediaEncoding.MFM, 0, MediaType.HP_35_SS_DD),
            (77, 2, 16, 256, MediaEncoding.MFM, 0, MediaType.HP_35_DS_DD),
            (40, 1, 10, 512, MediaEncoding.MFM, 0, MediaType.KAYPRO_525_SS_DD), // DOS extended formats count from 1
            (40, 2, 10, 512, MediaEncoding.MFM, 0, MediaType.KAYPRO_525_DS_DD), // side 1 numbered from 10
            (40, 1, 10, 256, MediaEncoding.FM, 1, MediaType.OSBORNE_525_SS_SD),  // Acorn DFS counts from 0
            (40, 1, 5, 1024, MediaEncoding.MFM, 1, MediaType.OSBORNE_525_SS_DD),
            (40, 1, 9, 512, MediaEncoding.MFM, 0xC1, MediaType.CompactFloppy), // Amstrad CPC data format
            (40, 1, 9, 512, MediaEncoding.MFM, 0x41, MediaType.CompactFloppy), // Amstrad CPC system format

            // Acorn DFS counts from 0 as the TRS-80 Model I does: nothing tells them apart but what is on the disk
            (40, 1, 10, 256, MediaEncoding.FM, 0, MediaType.ACORN_525_SS_SD_40),
            (40, 1, 10, 256, MediaEncoding.FM, 0, MediaType.TRS80_525_SS_SD_40)
        ];

    /// <summary>
    ///     Gets the media types known by a geometry whose sectors count from a given number, then those known by the
    ///     geometry alone
    /// </summary>
    /// <param name="geometry">Geometry</param>
    /// <param name="firstSectorId">Sector ID the sectors of a track count from</param>
    /// <returns>Media types</returns>
    public static IEnumerable<MediaType> GetMediaTypes(
        (ushort cylinders, byte heads, ushort sectorsPerTrack, uint bytesPerSector, MediaEncoding encoding, bool
            variableSectorsPerTrack) geometry, ushort firstSectorId) =>
        (from numbered in NumberedGeometries
         where !geometry.variableSectorsPerTrack                        &&
               numbered.cylinders       == geometry.cylinders       &&
               numbered.heads           == geometry.heads           &&
               numbered.sectorsPerTrack == geometry.sectorsPerTrack &&
               numbered.bytesPerSector  == geometry.bytesPerSector  &&
               numbered.encoding        == geometry.encoding        &&
               numbered.firstSectorId   == firstSectorId
         select numbered.type).Concat(GetMediaTypes(geometry)).Distinct();

    /// <summary>
    ///     Gets every media type known by a given geometry, the most usual first, those of disks of other sizes with
    ///     the same geometry included
    /// </summary>
    /// <param name="geometry">Geometry</param>
    /// <returns>Media types</returns>
    public static IEnumerable<MediaType> GetMediaTypes(
        (ushort cylinders, byte heads, ushort sectorsPerTrack, uint bytesPerSector, MediaEncoding encoding, bool
            variableSectorsPerTrack) geometry) => (from geom in KnownGeometries
                                                   where geom.cylinders       == geometry.cylinders       &&
                                                         geom.heads           == geometry.heads           &&
                                                         geom.sectorsPerTrack == geometry.sectorsPerTrack &&
                                                         geom.bytesPerSector  == geometry.bytesPerSector  &&
                                                         geom.encoding        == geometry.encoding        &&
                                                         geom.variableSectorsPerTrack ==
                                                         geometry.variableSectorsPerTrack
                                                   select geom.type).
                                                  Concat(from geom in SharedGeometries
                                                         where geom.cylinders       == geometry.cylinders       &&
                                                               geom.heads           == geometry.heads           &&
                                                               geom.sectorsPerTrack == geometry.sectorsPerTrack &&
                                                               geom.bytesPerSector  == geometry.bytesPerSector  &&
                                                               geom.encoding        == geometry.encoding        &&
                                                               geom.variableSectorsPerTrack ==
                                                               geometry.variableSectorsPerTrack
                                                         select geom.type).
                                                  Concat(from geom in OtherSizeGeometries
                                                         where geom.cylinders       == geometry.cylinders       &&
                                                               geom.heads           == geometry.heads           &&
                                                               geom.sectorsPerTrack == geometry.sectorsPerTrack &&
                                                               geom.bytesPerSector  == geometry.bytesPerSector  &&
                                                               geom.encoding        == geometry.encoding        &&
                                                               geom.variableSectorsPerTrack ==
                                                               geometry.variableSectorsPerTrack
                                                         select geom.type).
                                                  Concat(from layout in KnownFloppyLayouts
                                                         where layout.cylinders       == geometry.cylinders       &&
                                                               layout.heads           == geometry.heads           &&
                                                               layout.sectorsPerTrack == geometry.sectorsPerTrack &&
                                                               layout.bytesPerSector  == geometry.bytesPerSector  &&
                                                               layout.encoding        == geometry.encoding        &&
                                                               !geometry.variableSectorsPerTrack                  &&
                                                               layout.type != MediaType.Unknown
                                                         select layout.type).
                                                  Distinct();

    /// <summary>Gets the media type for a given geometry</summary>
    /// <param name="geometry">Geometry</param>
    /// <returns>Media type</returns>
    public static MediaType GetMediaType(
        (ushort cylinders, byte heads, ushort sectorsPerTrack, uint bytesPerSector, MediaEncoding encoding, bool
            variableSectorsPerTrack) geometry) => (from geom in KnownGeometries
                                                   where geom.cylinders       == geometry.cylinders       &&
                                                         geom.heads           == geometry.heads           &&
                                                         geom.sectorsPerTrack == geometry.sectorsPerTrack &&
                                                         geom.bytesPerSector  == geometry.bytesPerSector  &&
                                                         geom.encoding        == geometry.encoding        &&
                                                         geom.variableSectorsPerTrack ==
                                                         geometry.variableSectorsPerTrack
                                                   select geom.type).
                                                  Concat(from layout in KnownFloppyLayouts
                                                         where layout.cylinders       == geometry.cylinders       &&
                                                               layout.heads           == geometry.heads           &&
                                                               layout.sectorsPerTrack == geometry.sectorsPerTrack &&
                                                               layout.bytesPerSector  == geometry.bytesPerSector  &&
                                                               layout.encoding        == geometry.encoding        &&
                                                               !geometry.variableSectorsPerTrack                  &&
                                                               layout.type != MediaType.Unknown
                                                         select layout.type).
                                                  FirstOrDefault();

    /// <summary>Gets the geometry for a given media type</summary>
    /// <param name="mediaType">Media type</param>
    /// <returns>Geometry</returns>
    public static (ushort cylinders, byte heads, ushort sectorsPerTrack, uint bytesPerSector, MediaEncoding encoding,
        bool variableSectorsPerTrack, MediaType type) GetGeometry(MediaType mediaType) =>
        (from geom in KnownGeometries.Concat(SharedGeometries).Concat(OtherSizeGeometries)
         where geom.type == mediaType
         select geom)
       .FirstOrDefault();
}