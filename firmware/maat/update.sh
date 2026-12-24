#!/bin/bash
# Replaces the Ma'at image Aaru uploads to KryoFlux boards with a release of Ma'at, built from its tag, and writes
# the table of its version, commit and SHA-256 that Aaru checks the image against.
#
# Usage: firmware/maat/update.sh <Ma'at repository> <release tag>
# Needs CMake, Ninja and the arm-none-eabi GCC toolchain.
set -euo pipefail

if [ $# -ne 2 ]; then
    echo "usage: $0 <Ma'at repository> <release tag>" >&2
    exit 1
fi

repo=$1
tag=$2
here=$(cd "$(dirname "$0")" && pwd)
aaru=$(cd "$here/../.." && pwd)
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

commit=$(git -C "$repo" rev-parse "$tag^{commit}")
git -C "$repo" archive --format=tar "$tag" | tar -x -C "$work"
cmake -S "$work" -B "$work/build" -G Ninja -DCMAKE_TOOLCHAIN_FILE=cmake/arm-none-eabi.cmake > /dev/null
cmake --build "$work/build" > /dev/null

cp "$work/build/maat.bin" "$here/maat.bin"

sha256=$(sha256sum "$here/maat.bin" | cut -d' ' -f1)
size=$(stat -c %s "$here/maat.bin")
major=$(od -An -tu1 -j12 -N1 "$here/maat.bin" | tr -d ' ')
minor=$(od -An -tu1 -j13 -N1 "$here/maat.bin" | tr -d ' ')

cat > "$aaru/Aaru.Devices/KryoFlux/MaatRelease.cs" <<CS
// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : MaatRelease.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : KryoFlux boards.
//
// --[ Description ] ----------------------------------------------------------
//
//     The Ma'at release Aaru carries. Written by firmware/maat/update.sh.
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

namespace Aaru.Devices.KryoFlux;

/// <summary>The Ma'at release embedded in Aaru, as firmware/maat/update.sh built it</summary>
static class MaatRelease
{
    /// <summary>Major version, as its image header says</summary>
    internal const byte MAJOR = $major;
    /// <summary>Minor version, as its image header says</summary>
    internal const byte MINOR = $minor;
    /// <summary>Release tag in Ma'at's repository</summary>
    internal const string TAG = "$tag";
    /// <summary>Commit of the release in Ma'at's repository, where its source is</summary>
    internal const string COMMIT = "$commit";
    /// <summary>Size of the image, in bytes</summary>
    internal const int SIZE = $size;
    /// <summary>SHA-256 of the image, before any serial number is written into it</summary>
    internal const string SHA256 = "$sha256";
}
CS
printf '%s' "$(cat "$aaru/Aaru.Devices/KryoFlux/MaatRelease.cs")" > "$aaru/Aaru.Devices/KryoFlux/MaatRelease.cs"

echo "Ma'at $major.$minor ($tag, $commit), $size bytes, SHA-256 $sha256"
