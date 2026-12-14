// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Structs.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disk image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Contains structures for Catweasel flux files.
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

using System.Runtime.InteropServices;

namespace Aaru.Images;

public sealed partial class Catweasel
{
    /// <summary>Header of a CWF file</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Header
    {
        /// <summary>"CWSF"</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
        public byte[] magic;
        /// <summary>Program that made the file</summary>
        public byte creator;
        /// <summary>File type</summary>
        public byte fileType;
        /// <summary>Format version</summary>
        public byte version;
        /// <summary>Sample clock, see <see cref="CLOCK_14MHZ" /> and <see cref="CLOCK_28MHZ" /></summary>
        public byte clockRate;
        /// <summary>Drive type</summary>
        public byte driveType;
        /// <summary>Cylinders in the file</summary>
        public byte cylinders;
        /// <summary>Heads in the file</summary>
        public byte heads;
        /// <summary>Index mark</summary>
        public byte indexMark;
        /// <summary>Physical tracks per cylinder of the file: 2 for a 40-track disk read in an 80-track drive</summary>
        public byte step;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 15)]
        public byte[] filler;
        /// <summary>Comment, NUL-padded</summary>
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 100)]
        public byte[] comment;
    }

    /// <summary>Header of a track of a CWF file, before its samples</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct TrackHeader
    {
        /// <summary>Cylinder, in steps of <see cref="Header.step" /></summary>
        public byte cylinder;
        public byte head;
        public ushort unused;
        /// <summary>Length of the track, this header included</summary>
        public uint length;
    }
}