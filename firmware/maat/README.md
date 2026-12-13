# Ma'at

`maat.bin` is a release of **Ma'at**, the open, read-only firmware Aaru uploads into the RAM of KryoFlux boards to read
floppy disks with them. It runs on the board's AT91SAM7S256, never on the computer, and is never written to the board's
flash: unplugging the board, or pressing its RESET button, leaves the board as it was.

- Source: https://github.com/claunia/maat, at the commit and tag named in `Aaru.Devices/KryoFlux/MaatRelease.cs`.
- Licence: GNU General Public License, version 3 or (at your option) any later version.
- Aaru embeds it in `Aaru.Devices` as a resource and checks it against the SHA-256 in `MaatRelease.cs` before uploading.

To carry a new release, run `firmware/maat/update.sh <Ma'at repository> <release tag>`: it builds the tag (CMake, Ninja
and the arm-none-eabi GCC toolchain), copies the image here and rewrites `MaatRelease.cs`.