# [6.0.0-beta.4] - 2026-12-03

## Highlights

- **Raw CD dumping without OmniDrive.** Drives that return data sectors scrambled are dumped raw, with Plextor's READ CD-DA command or by reading data sectors as audio with READ CD, descrambling them and fixing the offset as with OmniDrive. ([#100](https://github.com/aaru-dps/Aaru/issues/100))
- **Smarter dumps.** The number of retry passes is decided from how much each pass recovers, the source can be re-read and compared with the image after dumping, free disk space is checked before starting, mounted filesystems on Linux are offered to be unmounted, block 0 no longer needs to be readable, and a ta-da plays when the dump finishes.
- **New image formats.** Read-only Advanced Forensic Format (AFF, AFD and AFM), AFF4, Xbox 360 Secure Virtual Optical Disc (Games on Demand) and CSO/ZSO compressed ISOs, and VHDX images can now be written.
- **Virtual disks that QEMU and VirtualBox open.** QCOW, QCOW2, QED, VDI, VMware, VHD, VHDX and Parallels were checked against QEMU, VirtualBox and their specifications: differencing images read their parents, VMware stream optimized and ESXi extents are read, VHDX logs are replayed, and the images Aaru writes open in QEMU and VirtualBox.
- **Discs mastered against the CD specification.** Alcohol 120%, CloneCD, BlindWrite 5 and DiscJuggler images of discs with tracks past the lead-out, repeated track numbers or oversized indexes can be read, and Alcohol 120% and CloneCD write multisession images, CloneCD and CDRWin write hidden tracks, and CloneCD writes CD-i Ready discs.
- **Multimedia extraction.** Extracting files writes audio tracks as WAV, CD+G and CD+EG graphics as .cdg and AVI, CD+MIDI as Standard MIDI Files and VideoNow discs as AVI, and CD-Text is shown as album and track information.
- **New filesystems.** Read-only AmigaOS 4 JXFileSystem, SCO DeskTop File System (DTFS) and SCO High Throughput File System (HTFS).
- **Archives tested against their original tools.** Archives made by ACE, AMG, ARC, ARJ, Compact Pro, DiskDoubler, HA, LHA, PAK, PKPAK, PKZIP, RAR, StuffIt, Symbian, X1, ZIP and ZOO archivers are tested, fixing many listing and extraction bugs, and ARC 7 method 10 entries can be extracted.

## Upgrade notes

- When `--retry-passes` is not given, dumps decide the number of retry passes automatically, up to `--max-retry-passes` (32 by default). Before, 5 passes were done. Giving `--retry-passes` keeps a fixed number of passes. ([#555](https://github.com/aaru-dps/Aaru/issues/555))
- Dumps stop before creating the image when there is not enough free disk space for the worst case, unless `--force` is given. ([#639](https://github.com/aaru-dps/Aaru/issues/639))
- `dump`, `media scan` and `media dpm` play a sound when they finish, unless `--sound false` is given. ([#715](https://github.com/aaru-dps/Aaru/issues/715))
- When an empty or valid `aaru.json` or `aaru.settings.json` exists next to the executable, Aaru keeps its settings, databases, reports and statistics in the executable folder. ([#246](https://github.com/aaru-dps/Aaru/issues/246))
- Empty or relative `XDG_CONFIG_HOME` and `XDG_DATA_HOME` are taken as unset. Settings and databases that landed in the home directory because of them are no longer found there.
- Extracting files from volumes of the same filesystem type sharing a name, such as the sessions of a multisession disc, adds a number to the directory of every volume after the first. ([#730](https://github.com/aaru-dps/Aaru/issues/730))
- Alcohol 120% images no longer declare they can store the Media Catalogue Number, as the format has no place for it.
- Requires libaaruformat 1.0.0-beta.4, Aaru.Checksums.Native 6.0.0-beta.4 and Aaru.Compression.Native 6.0.0-beta.4. ARC 7 method 10 extraction needs Aaru.Compression.Native 6.0.0-beta.4.

## AaruFormat

- **Changed:** Blocks written after resuming an image use the Zstandard options the image was created with, instead of always LZMA.
- **Changed:** Uncompressed blocks of images with erasure coding are checked against their CRC64 and rebuilt when damaged, instead of returning the damaged data.
- **Fixed:** Converting and dumping lost the metadata given to the image, storing its own. ([#270](https://github.com/aaru-dps/Aaru/issues/270))
- **Fixed:** Reading a multi-level image whose primary DDT has no secondary table for part of the media failed instead of reporting those sectors as not dumped.
- **Fixed:** Sectors of an image being created were reported as not dumped, and sectors still in the data block being written could not be read back.
- **Fixed:** Tape images could not be written, and their files and partitions were lost when opening them.
- **Fixed:** Variable-sized tape blocks bigger than 64KiB, such as those of QIC-150 dumps, could neither be read nor written.
- **Fixed:** Zeroed prefixes and suffixes of CD sectors in version 1 images were returned as dumped when reading long sectors.

## Archives

- **New:** ARC 7 method 10 ("Trimmed") entries are extracted.
- **New:** Directory entries of ARC archives are reported as directories.
- **New:** DiskDoubler DDA2 archives list files stored without compression, and entries are placed under their parent folder.
- **Changed:** ARC archives skip "." subdirectory entries, whose contents duplicate the directory they are in.
- **Changed:** Directory names in ZIP archives no longer end with a slash.
- **Fixed:** ARC archives listed archive comments and other informational items as entries, and their entries could not be extracted.
- **Fixed:** ARC 7 archives were not detected, and method 10 entries were taken as PAK's Crush.
- **Fixed:** HA archives could not extract their last entry.
- **Fixed:** LHA archives with 26-byte headers were taken as ARC.
- **Fixed:** LHA files in the archive root with absolute paths lost their root.
- **Fixed:** Mac file names with slashes in Compact Pro, DiskDoubler, StuffIt and StuffIt 5 archives were split as paths.
- **Fixed:** STFS packages read file data from wrong blocks, ignored the requested length and decoded the file table block number with the wrong endianness.
- **Fixed:** StuffIt X catalog entries after the first lost their names.
- **Fixed:** Symbian installation files were not identified, and their entries ended one byte past the file data.
- **Fixed:** ZOO archives lost directories, long names and the entries near the end of the file.

## Command line

- **New:** `--overwrite` option of `filesystem extract`, extracting into an existing directory. ([#640](https://github.com/aaru-dps/Aaru/issues/640))
- **New:** `formats`, given an image, lists the formats it can be converted to and what each of them would lose. ([#831](https://github.com/aaru-dps/Aaru/issues/831))
- **New:** `image compare` reports how many sectors differ, could not be read or were only present in the bigger image. ([#541](https://github.com/aaru-dps/Aaru/issues/541))
- **New:** `image verify` shows the mode and form of CD sectors in verbose mode.
- **Changed:** Archive extraction reports the bytes actually written, fails when an entry is shorter than expected, creates directory entries instead of reading them as files, and names the extended attributes it extracts. ([#871](https://github.com/aaru-dps/Aaru/issues/871))
- **Changed:** Debug output logs full exception details.
- **Fixed:** AACS and CPRM hex dumps started on the line of their heading. ([#750](https://github.com/aaru-dps/Aaru/issues/750))
- **Fixed:** Debug messages printed when tracks could not be read had their arguments in the wrong order.

## Compression

- **New:** Managed Snappy decoder.
- **Changed:** FLAC 1.5.0, LZ4 1.11.1 and Zstandard 1.6.0 in Aaru.Compression.Native.
- **Fixed:** lzip decompression could write past the output buffer, did not fail on truncated input and did not detect the end of the stream.
- **Fixed:** RAR 5 filters were applied before all their data had been expanded, corrupting files using them.
- **Fixed:** WavPack decompression in Windows builds used the wrong bit scan intrinsics.

## Conversion

- **Changed:** Converting lists everything the output format would lose before writing it, instead of stopping at the first lost tag, also checking indexes, pregaps, tracks, negative and overflow sectors, DPM, flux, Aaru Metadata and dump hardware, that were lost silently before.
- **Fixed:** CD tracks converted in long form into formats storing raw sectors were rejected, and formats storing cooked sectors could not rebuild them.

## Decoders

- **New:** CD-Text is parsed into album and track information, with genres, languages and character sets, and shown readably in media info, image info, decode and the GUI.
- **New:** CD+G and CD+EG graphics rendering following IEC 60908, with R-W subchannel de-interleaving, error correction and Q parity checking.
- **New:** CD+MIDI, black and white VideoNow, and VideoNow Color, Jr and XP decoders.
- **Fixed:** PCMCIA level 1 version tuples showed wrong product and additional strings.

## Devices

- **New:** Device reports of USB optical drives probe ATAPI IDENTIFY through SCSI/ATA translation.
- **Changed:** CD device reports take the lead-out from the TOC as the media size when READ CAPACITY fails.
- **Changed:** Finding read commands probes several blocks instead of only LBA 0.
- **Fixed:** A failed READ BUFFER 3Ch detection was cached, and a short buffer could be deinterleaved.

## Dumping

- **New:** `--reread-verify` option, re-reading ATA, SCSI block, SecureDigital, MultiMediaCard, Retrode and CD devices after dumping and listing the sectors that do not match the image. ([#751](https://github.com/aaru-dps/Aaru/issues/751))
- **New:** `--max-retry-passes` option, also in the GUI, limiting the retry passes when they are decided automatically. ([#555](https://github.com/aaru-dps/Aaru/issues/555))
- **New:** `--sound` option, also in the GUI, playing a ta-da when the dump finishes. ([#715](https://github.com/aaru-dps/Aaru/issues/715))
- **New:** Compact Discs are dumped raw with Plextor's READ CD-DA command, or reading data sectors as audio with READ CD, on drives that return them scrambled, descrambling them, fixing the offset, evicting the drive cache when it returns them descrambled and gathering C2 pointers. ([#100](https://github.com/aaru-dps/Aaru/issues/100))
- **New:** DVD-R DL and DVD-RW DL discs have their pre-recorded information, media identifier, recordable physical information, layer capacity, middle zone start, jump interval size and manual layer jump start read.
- **New:** Free disk space is checked against the worst case of the dump before creating the image. ([#639](https://github.com/aaru-dps/Aaru/issues/639))
- **New:** On Linux, mounted filesystems of the device are detected, offering to unmount them before dumping, also in the GUI. ([#569](https://github.com/aaru-dps/Aaru/issues/569))
- **New:** Retry passes are decided automatically from how much data each pass recovers, for sectors, CD subchannels, DVD title keys, the Kreon video partition and C2 convergence of audio sectors. ([#555](https://github.com/aaru-dps/Aaru/issues/555))
- **Changed:** Blocks between the failed read probes and the first readable block are marked as bad.
- **Changed:** Dumping from a Retrode does not ask for a device report.
- **Fixed:** Compact Discs, SecureDigital and MultiMediaCard devices, and Xbox discs in Kreon and OmniDrive drives, could not be dumped when their first block was unreadable. ([#427](https://github.com/aaru-dps/Aaru/issues/427))
- **Fixed:** Dumping crashed when the output or sidecar image did not support the needed operations.
- **Fixed:** Retrode dumps read the last partial sector of the cartridge from the wrong position, and wrote at the wrong position after skipping unreadable sectors.
- **Fixed:** Subchannels were reported unreadable when they were not dumped.
- **Fixed:** The OmniDrive Xbox transfer length probe result was not checked.

## Extracting files

- **New:** Audio tracks are extracted as WAV files. ([#353](https://github.com/aaru-dps/Aaru/issues/353))
- **New:** CD+G and CD+EG graphics are extracted as .cdg and AVI files. ([#354](https://github.com/aaru-dps/Aaru/issues/354))
- **New:** CD+MIDI data is extracted as Standard MIDI Files. ([#392](https://github.com/aaru-dps/Aaru/issues/392))
- **New:** Symbolic links are created in the host filesystem. ([#756](https://github.com/aaru-dps/Aaru/issues/756))
- **New:** VideoNow, VideoNow Color, Jr and XP discs are extracted as a single AVI file.
- **Fixed:** Sessions of multisession discs sharing a volume name were extracted on top of each other. ([#730](https://github.com/aaru-dps/Aaru/issues/730))

## Filesystems

- **New:** AmigaOS 4 JXFileSystem, read-only, with extent-stored files, soft links, comments, owners and protection bits.
- **New:** SCO DeskTop File System (DTFS), read-only. ([#779](https://github.com/aaru-dps/Aaru/issues/779))
- **New:** SCO High Throughput File System (HTFS) with 32-bit inodes, read-only, with indirect blocks, holes, fast symbolic links, versioned directory entries and hidden intent logs. ([#781](https://github.com/aaru-dps/Aaru/issues/781))
- **Fixed:** GDFX partitions without a size in bytes reported no blocks.
- **Fixed:** XENIX divisions of SCO OpenServer 5 disks were not found.

## Filters

- **New:** The resource fork of files is read natively on macOS, and from the AFP_Resource alternate data stream on Windows. ([#156](https://github.com/aaru-dps/Aaru/issues/156), [#157](https://github.com/aaru-dps/Aaru/issues/157))

## Formats

- **New:** Advanced Forensic Format images written by AFFLIB, read-only, including split directories (AFD) and metadata for raw images (AFM), with zlib, LZMA and zero pages, unreadable sector detection and hash verification.
- **New:** AFF4 disk images, read-only, standard and pre-standard, following maps and symbolic streams, with Snappy, LZ4 and deflate chunks and stream hash verification. ([#759](https://github.com/aaru-dps/Aaru/issues/759))
- **New:** CSO and ZSO compressed ISO images, read-only, identifying UMD, PS2 CD and PS2 DVD media. Contributed by Ricardo Escobar.
- **New:** Xbox 360 Secure Virtual Optical Disc images used by Games on Demand, read-only, exposing the game partition with its GDF volume and verifying the SHA-1 hash tree. ([#863](https://github.com/aaru-dps/Aaru/issues/863))

## GUI

- **New:** Options to decide retry passes automatically, play a sound when dumping or scanning finishes, and unmount mounted filesystems before dumping.
- **Changed:** Avalonia 12.2.0.
- **Fixed:** Loading an existing metadata sidecar blocked the interface.
- **Fixed:** Sidecar progress and image checksum work updated the interface from background threads.

## Optical disc images

- **New:** Alcohol 120% writes multisession images. ([#438](https://github.com/aaru-dps/Aaru/issues/438))
- **New:** Alcohol 120% opens data files named with a wildcard in the descriptor, such as `*.img`, `*.iso` or `*.bin`. ([#859](https://github.com/aaru-dps/Aaru/issues/859))
- **New:** BlindWrite 5 images whose data file is an ISO with only user data, generating sync, header, EDC and ECC. ([#448](https://github.com/aaru-dps/Aaru/issues/448))
- **New:** CDRWin reads and writes hidden tracks as INDEX 00 of the first track, as other software does.
- **New:** CDRWin reads the CD-Text file referenced by CDTEXTFILE and writes CD-Text as TITLE, PERFORMER and SONGWRITER. ([#710](https://github.com/aaru-dps/Aaru/issues/710))
- **New:** CloneCD reads and writes hidden tracks, writes multisession images and writes CD-i Ready discs, creating TOCs as CloneCD does. ([#606](https://github.com/aaru-dps/Aaru/issues/606))
- **New:** Nero images expose CD-Text, and DAO images their Media Catalogue Number. ([#104](https://github.com/aaru-dps/Aaru/issues/104))
- **Changed:** Alcohol 120%, BlindWrite 5 and CloneCD images truncate tracks to the data the image holds, ignore tracks without any, and warn when tracks start after the lead-out. ([#479](https://github.com/aaru-dps/Aaru/issues/479), [#482](https://github.com/aaru-dps/Aaru/issues/482), [#494](https://github.com/aaru-dps/Aaru/issues/494))
- **Changed:** Alcohol 120% and CloneCD images ignore tracks repeating the number of a previous one, as the drive reads the first one again. ([#478](https://github.com/aaru-dps/Aaru/issues/478), [#488](https://github.com/aaru-dps/Aaru/issues/488))
- **Changed:** CloneCD data tracks marked as audio take their type from their contents, the data past the lead-out extends the last track, and data before a first track starting past the lead-out is not taken as a hidden track. ([#493](https://github.com/aaru-dps/Aaru/issues/493))
- **Changed:** DiscJuggler indexes longer than their track are placed from the start of the track, dropping those past its end. ([#497](https://github.com/aaru-dps/Aaru/issues/497))
- **Fixed:** Alcohol 120% and CloneCD read the pregaps they do not store from the end of the previous track, instead of as not dumped.
- **Fixed:** Alcohol 120% descriptors were written with their signature overwritten by a track extra.
- **Fixed:** Alcohol 120% failed writing long sectors crossing tracks, and sessions started at index 1 of their first track instead of index 0.
- **Fixed:** CloneCD discs starting at a track other than the first started 150 sectors before the disc, and track flags were only returned for some track types.
- **Fixed:** DiscJuggler tracks after the first got wrong sector headers and ECC.

## Settings

- **New:** Portable mode, keeping settings, databases, reports and statistics next to the executable. ([#246](https://github.com/aaru-dps/Aaru/issues/246))
- **Fixed:** Empty `XDG_CONFIG_HOME` or `XDG_DATA_HOME` put settings and databases directly in the home directory.

## Virtual disks

- **New:** Parallels images are checked for header version, cluster size and BAT size, and disks of 2 TiB or more are written as WithouFreSpacExt images.
- **New:** QCOW, QCOW2 and QED differencing images read unallocated clusters from their backing file. ([#142](https://github.com/aaru-dps/Aaru/issues/142), [#143](https://github.com/aaru-dps/Aaru/issues/143), [#144](https://github.com/aaru-dps/Aaru/issues/144))
- **New:** VDI fixed and version 0 images, refusing versions VirtualBox does not support.
- **New:** VHDX images can be written, dynamic and fixed.
- **New:** VHDX logs are replayed in memory before reading, without modifying the file, and the valid header and region table with the highest sequence number are used.
- **New:** VMware stream optimized images, ESXi VMFSSPARSE and SESPARSE extents, ZERO extents without a file name, and VirtualBox fullDevice and partitionedDevice images whose extents are files.
- **Changed:** Parallels images align the data area to the cluster size and write multi-sector runs a cluster at a time.
- **Changed:** QCOW aligns new data clusters to the cluster size, and VDI aligns its block map and data to 1 MiB, as QEMU and VirtualBox do.
- **Changed:** VHD checks the dynamic header magic, block size and block allocation table size, and VHDX header version, block size, sector sizes and virtual disk size.
- **Fixed:** Parallels images could not be read by QEMU and VirtualBox, stored the data offset wrongly, kept old data in zeroed sectors and divided by zero on images without cylinders or heads.
- **Fixed:** QCOW empty images were too small to be read, images under 512 bytes written by earlier versions could not be opened, and the modification time was not UTC.
- **Fixed:** QCOW2 images had no refcounts for their metadata clusters, refcount entries written at wrong offsets, too small tables and no copied flags on L1 and L2 entries. ([#644](https://github.com/aaru-dps/Aaru/issues/644))
- **Fixed:** QED headers had wrong backing file name fields, images larger than the tables could address were created, and reserved bits of table offsets were not masked.
- **Fixed:** VDI images could not be opened by VirtualBox, had their version fields swapped and ignored block extra data.
- **Fixed:** VHD data past 4 GiB in the file was read from and written to the wrong place.
- **Fixed:** VHD differencing images returned zeros for blocks not allocated in them, and their W2ku and W2ru parent locators were not read.
- **Fixed:** VHD images got a truncated unique ID, a local creation time, wrong geometry above the specification limits and only the first sector of multi-sector zero writes cleared.
- **Fixed:** VHDX BAT entries used the wrong layout, differencing images did not reach the last sector bitmap, parent locators were read from wrong offsets and in the wrong order, parents were not checked, and the creator kept its NUL padding.
- **Fixed:** VMware images used the redundant grain directory, the first extent's grain directory for every extent, a wrong number of grain directory entries and 32-bit extent sizes, and wrote an absolute extent file name and a short flat extent.

## For developers

- New `WritableImageCapabilities` enumeration and `Capabilities` property in `IBaseWritableImage`, telling if a format stores Aaru Metadata and the dump hardware list.
- AVI writer with palettized RLE8 and RGB555 video and PCM audio, and Standard MIDI File writer.
- Code cleanup across the solution: nullable, trimming and analyzer warnings fixed, source-generated JSON contexts, readonly structs, static classes, and async GUI code without `async void`.
- `OffsetStream` reads dropped the last byte of the window, and async reads, seeking, positioning and writes at its end were wrong.
- Tests for archives from every supported archiver with an `AARU_TESTS_BUILD` mode regenerating their expectations, `OffsetStream`, written and differencing virtual disks, conversion losses, free space checks, CD-Text, AFF4 images written by pyaff4, JXFS, DTFS and HTFS. BlindWrite 5 tests whose data files do not exist were removed. ([#484](https://github.com/aaru-dps/Aaru/issues/484))
- libaaruformat: `aaruf_flush` writing checkpoints of images being written so they can be opened if the program stops, `aaruf_set_compression` changing compression while writing, install rules and a pkg-config file, and tests for both.
- Aaru.Checksums.Native: scalar CRC-16, CRC-16 CCITT, Fletcher-16 and Fletcher-32 paths exported as `*_slicing` and tested, GitHub Actions CI, and Mac OS libraries built in separate directories.
- Aaru.Compression.Native: GitHub Actions CI with big endian targets disabled, GoogleTest 1.18.0, FLAC SIMD configuration ported from libaaruformat, Apple algorithms moved to their own folder, and no NuGet package built on Mac OS.

# [6.0.0-beta.3] - 2026-11-26

## Highlights

- **Twin sectors.** AaruFormat images can store several physical sectors answering to the same address, as on copy protected floppies with duplicated sector IDs or CDs with the same MSF mastered twice. Each instance keeps its own data, prefix, suffix, subchannel and tags, and merging and converting keep them.
- **Data Position Measurement analysis.** A DPM viewer in the GUI, with zoom, the spiral fitted to every layer, the density bands that deviate from it, rotation speeds and exports. DPMs of two images can be compared from the GUI and the `image compare` command, and the new `image dpm-graph` command draws the graph of any image.
- **More reliable DPM measurement.** Calibration falls back to slower speeds, failed calibrations are no longer repeated at every bin, rotation periods are found where the drive answers turns late, DVD layer breaks are found on PTP and OTP discs, and audio sectors are timed past the drive's read ahead.
- **New and improved filesystems.** Read-only Sony MiniDisc File System (MDFS), a rewritten HPOFS with WORM support, AmigaDOS long name volumes (DOS\6 and DOS\7), correct SFS\2 support, BOFS version 2 volumes and many CP/M fixes.
- **Real dump speeds and resumable logs.** Read speeds are measured in wall-clock time, so drives reading ahead no longer show impossible speeds, and IBG and MHDD logs continue when resuming a dump instead of being overwritten.
- **MediaTek firmware crash recovery.** CD dumps detect drives whose firmware crashed, answering every command with invalid field in CDB, and revive them by cycling the tray.
- **Lost remote connections.** Dumps, media scans and DPM measurements stop gracefully and save their resume file when the connection to the remote is lost, without marking the sectors as bad. ([#416](https://github.com/aaru-dps/Aaru/issues/416))
- **MAME compatible CHD.** CD images in CHD are laid out, decoded and verified as MAME does.

## Upgrade notes

- `dump` writes AaruFormat with the `.aif` extension when neither a format nor an extension is given. ([#553](https://github.com/aaru-dps/Aaru/issues/553))
- A CD, DVD or Blu-ray dump into an image that can store Data Position Measurement but has none is not considered complete, so resuming it measures the DPM. Resuming into an image that already has a DPM does not measure it again.
- Images containing twin sectors set the twin sectors read-only compatible feature flag. Readers that do not support it read the first instance of every twin sector but must not modify the image. Reading or writing twin sectors needs libaaruformat 1.0.0-beta.3.
- The MiniDisc media tags `MiniDiscD5` and `MiniDiscDTOC` are now `MiniDiscDefectList` and `MiniDiscPTOC`, keeping their values. The response to D1h is stored as the U-TOC and the responses to D4h as the P-TOC.
- Optical disc tracks are named the same way in every image format: "Optical disc track" scheme, "Track N." name, no description and the track type. ([#876](https://github.com/aaru-dps/Aaru/issues/876))
- Global options are accepted in any position of the command line.
- Debian, RPM and Arch Linux rolling packages depend on the runtime libraries .NET 10 requires. ([#967](https://github.com/aaru-dps/Aaru/issues/967))

## AaruFormat

- **New:** CD MODE 2 subheaders can be read and written as a sector tag.
- **New:** PFI of UMDs is taken from the `.pfi.bin` sidecar next to the image when the image has none.
- **New:** Twin sector table, storing every instance of a twin sector with its own data, prefix, suffix and tags.
- **New:** UTF-8 file names on Windows.
- **Changed:** Lead-In and Lead-Out sectors are stored in the format of the track after and before them, instead of raw as data.
- **Fixed:** A sector outside any track was reported as having no data, so conversion took it as not dumped and dropped it.
- **Fixed:** Apple Sony and Priam DataTower tags were reported readable as each other.
- **Fixed:** Blu-ray sector EDC tags could not be written or read, and DVDs got a second copy of their EDC typed as Blu-ray EDC.
- **Fixed:** CRC64 SIMD implementations read outside the buffer, and MD5 hashed wrongly multi-block inputs in MSVC, ARMv7, MIPS64, s390x and PowerPC builds.
- **Fixed:** Images closed without freeing flux entries, and per-sector tables loaded twice leaked.
- **Fixed:** Lead-In and Lead-Out sectors could not be read as long sectors, so conversion dropped them.
- **Fixed:** MiniDisc media tags were missing.
- **Fixed:** Multi-level deduplication tables written out of order or after resuming lost every sector they referenced, and resumed images could not be reopened.
- **Fixed:** Wii discs took the 2064-byte Nintendo DVD long sector path for long sectors of any length, and the first group of a Wii partition region was taken as plaintext.
- **Fixed:** Writing negative sectors disabled the image checksums.

## CHD

- **New:** Sessions and track flags are reported.
- **Changed:** CD tracks are laid out as MAME does: frames always take 2448 bytes, tracks are padded to 4 frames, and pregaps not stored in the image still take sectors.
- **Changed:** Images are verified against the checksum in their header over their logical size, and images without one are not verified.
- **Fixed:** CD audio came out byte-swapped, except in legacy GD-ROM images.
- **Fixed:** CD codec sectors were rebuilt as mode 1 sectors, and cooked mode 2 form 2 sectors were rebuilt as form 1 in long reads.
- **Fixed:** Cooked subchannel was not interleaved, and mode 2 tags were returned from wrong offsets.
- **Fixed:** FLAC and CD FLAC hunks, Huffman codec trees and old little-endian CD metadata were decoded wrongly.

## Command line

- **New:** `image dpm-graph` command, writing the Data Position Measurement graph of an image.
- **New:** `image compare` compares the Data Position Measurements of both images, reporting the calibration scale, measurement noise and differing regions, and `--dpm-graph` writes a comparison graph.
- **New:** `--eject` option of the `dpm` command, ejecting the medium when the measurement finishes.
- **New:** Options choosing the size of the DPM and DPM comparison graphs, drawn at 1920x1080 by default.
- **Changed:** Command line errors are shown plainly.
- **Changed:** Single-sector extents of affected files in `image analyze` are shown as one sector number.
- **Changed:** The progress shows the remaining time.
- **Fixed:** Console lines were dropped from the log file, and verbose, error and debug messages with markup spanning a format argument were lost.
- **Fixed:** Listing the options of image formats crashed on writable formats that are not media images. ([#942](https://github.com/aaru-dps/Aaru/issues/942))
- **Fixed:** Many messages were printed with their markup instead of colored, in ATIP, PMA, Blu-ray, media info, compare, verify, checksum, device info, extract files, image info, dump, SSC, sidecar, CloneCD, ISO9660 and Symbian output, most of them in Spanish.

## Data Position Measurement

- **New:** Analysis of a DPM with the density and sectors per turn of every bin, a summary of every layer, the rotation speed at every calibration, a spiral fitted to every layer and the bands deviating from it beyond the measurement noise.
- **New:** Comparison of two DPMs, resampling them onto a common grid, removing the calibration scale and reporting the regions whose density differs, with a comparison graph.
- **Changed:** Calibration is retried at slower speeds when it fails at the drive maximum, as the command overhead of fast spinning discs covers several turns.
- **Changed:** Rejected calibration sweeps log their samples, rotations and wraps, and refused timed reads log their sense.
- **Changed:** Sectors the dump read are retried once before being taken as unreadable.
- **Fixed:** A calibration that kept failing was retried several times at every bin.
- **Fixed:** An audio track's pregap was read as data and refused by the drive.
- **Fixed:** Audio sectors were served from the drive cache, stalling the measurement, and re-measuring audio bins read tens of megabytes of audio for each.
- **Fixed:** DVD layer breaks were wrong on PTP discs and some OTP discs, measuring the second layer as a continuation of the first.
- **Fixed:** Every calibration sweep was rejected where the drive answered one or more turns late.
- **Fixed:** On media shorter than the cache flush regions the drive cache was never flushed.

## Devices

- **New:** Remote devices report a lost connection, failing every following command instead of throwing.
- **New:** The PFI of the second layer of dual layer DVDs is read, saved and printed by media info.
- **Fixed:** The layer 0 end of PFI was printed wrongly.

## Dumping

- **New:** `--cd-text` option, also in the GUI, to not read CD-TEXT from the lead-in. ([#819](https://github.com/aaru-dps/Aaru/issues/819))
- **New:** `--no-retry-sectors` option, also in the GUI, with sectors or ranges that are neither trimmed nor retried, including CD subchannel retries and C2 audio convergence. Skipping SafeDisc retries adds its range to it.
- **New:** Atari Jaguar CD offset is calculated from the boot header, and the session 2 pregap is dumped.
- **New:** CD dumps recover from the firmware crash of MediaTek drives in every read path, including OmniDrive, CD-i Ready, trimming, retrying, pregaps, lead-outs and audio C2 convergence. They abort if ejecting fails.
- **New:** MiniDisc dumps read every TOC sector in use and send D8h as Sony's drivers do.
- **New:** OmniDrive dumps of GameCube and Wii discs enable raw reading automatically.
- **Changed:** Retrying and trimming show determinate progress, and sectors not retried are left out of it.
- **Changed:** OmniDrive dumps do not use FUA when trimming nor in the first retry pass.
- **Changed:** OmniDrive retry passes report recovered audio sectors.
- **Fixed:** OmniDrive reads past the end of the disc were stored as Lead-Out sectors without `--leadout`.
- **Fixed:** Sectors whose read failed because the remote connection was lost were marked as bad, and other aborts were reported as aborted by the user.
- **Fixed:** Skipping SafeDisc retries still retried the subchannels of the damaged sectors.
- **Fixed:** The GUI trim checkbox was inverted, disabling trimming when checked.

## Filesystems

- **New:** AmigaDOS long name volumes (DOS\6 and DOS\7), and DOS type flags decoded as the FastFileSystem does.
- **New:** BOFS version 2 volumes, and fragmented files following the chain of FAT blocks.
- **New:** CP/M Excalibur 64 disks, and CP/M tried on 400 and 800 KiB Apple Sony raw images.
- **New:** HPOFS rewritten from the verified on-disk format, with WORM volumes, OS/2 extended attributes, codepages including EBCDIC, and real free space.
- **New:** MiniDisc File System (MDFS), read-only.
- **Changed:** NTFS reads contiguous clusters of uncompressed files at once.
- **Fixed:** Apple HFS files and directories whose names contain a slash could not be opened, and were split in two in sector analysis.
- **Fixed:** Apple HFS+ volumes were extracted as "NO NAME".
- **Fixed:** CP/M disks with reserved tracks, such as Kaypro II, XtalDOS, Otrona Attaché, Amstrad system disks and Sharp Personal CP/M, were read from the wrong sectors, and disk definitions were not tried properly.
- **Fixed:** CP/M files with a slash in their names could not be opened, files with blank names were listed as a copy of the root directory, and the cluster count was wrong.
- **Fixed:** SFS\2 volumes used the wrong checksum seed, node container shift and file size fields.
- **Fixed:** SFS links and BOFS fragmented files were not handled when finding files with affected sectors.

## Formats

- **New:** Raw images with `.dvd` and `.bd` extensions are identified as DVD and Blu-ray.
- **New:** Raw MiniDisc images read their media tag sidecars and are detected as MD-DATA from them.
- **Changed:** VDI images cache whole blocks, reading files from filesystems inside them took minutes for a few megabytes.
- **Fixed:** Converting Wii images from AaruFormat to WOD made every encrypted partition sector different from the source.
- **Fixed:** Converting GameCube, Wii and Wii U images lost the creator and the rest of the metadata.
- **Fixed:** Conversion skipped the tags of the first overflow sector.
- **Fixed:** Raw images showed CD tags as readable for media that is not a CD.

## GUI

- **New:** Data Position Measurement tab in the image information, and a DPM viewer with density, deviation, status and rotation speed panels, zoom and pan, the bin under the pointer described, tables of layers, bands and calibrations, comparison with another image, PNG export at any size and CSV export.
- **Changed:** Always uses dark mode.
- **Changed:** Optical disc tracks are shown under "Optical disc partitions" in the navigation tree.
- **Changed:** The CD IBG graph scale defaults to 52x and extends when a log goes above it.
- **Fixed:** The speed line of the disc speed graph was not redrawn.

## Image merging

- **New:** A resume sidecar describing the merged image is written, named as the dump command names it.
- **New:** Twin sectors are copied from the image each sector is taken from.
- **Fixed:** For media other than optical discs, sectors chosen from the secondary were read from the primary, so the output was identical to the primary.
- **Fixed:** With `--ignore-sector-not-found`, secondary sectors that could not be read were counted as repaired.

## Speed and logs

- **New:** IBG and MHDD logs are resumed when resuming a dump, in every dumper.
- **New:** MHDD logs record the timing of trimming and retrying, and are written while they can still grow.
- **Changed:** Read speeds are measured in wall-clock time over a sliding window, and averages from the time the dump or scan took and the bytes read in this run.
- **Fixed:** Failed reads, the first read, the first track pregap and lead-in and lead-out sectors were counted in speeds, averages and logs.
- **Fixed:** IBG logs stored a multiple of the peak speed, overcounted row durations, wrote rows with no speed and lost the last samples.
- **Fixed:** MHDD graphs were written to the current folder.
- **Fixed:** Retrode and SBC timings included time outside the read, ATA scans always took 0 seconds, and SecureDigital and SSC speeds were shown as bytes per second.
- **Fixed:** Scans crashed printing the results when they failed before reading any sector.

## For developers

- New `ITwinSectorsImage` interface and `TwinSectorInfo` structure, and `CanStoreDpm` optical image capability.
- DPM simulator tests for calibration speed fallback and failing calibrations, and tests for DVD layer breaks, DPM analysis, spiral fit and band detection, MAME CHD, MDFS and AmigaDOS long name volumes.
- libaaruformat: GitHub Actions CI for Linux, macOS and Windows (MSVC and MinGW) and QEMU jobs for ARMv7, x86 and PowerPC 64 LE, FLAC SIMD intrinsics, twin sector and multi-level DDT tests, and twin sector table in the specification and the 010 Editor and ImHex templates. Big endian targets are disabled.

# [6.0.0-beta.2] - 2026-10-09

## Highlights

- **Data Position Measurement.** Aaru now measures where data physically sits on CDs, DVDs and Blu-rays while dumping, stores it in AaruFormat images and draws its graph. The new `dpm` command measures it for media you have already dumped.
- **ISO9660 extensions.** Support for Rock Ridge sparse files, the Arbitrary Attribute Interchange Protocol and ACLs, and the Amiga, Apple and Acorn extensions, as extended attributes.
- **libaaruformat 1.0.0-beta.2.** Reading large images no longer exhausts memory, resumed CD dumps keep their sector prefix and suffix data, and the new `repair-cd-arena` tool recovers images damaged by earlier resumes.
- **Hardening.** Many fixes so crafted, truncated or corrupt archives, images, partitions and filesystems return an error instead of crashing or hanging.
- **Faster filesystems.** Directory and path caches in most filesystems; ISO9660 directories with 100000 files no longer take hours.
- **Crash reporting asks first.** Aaru asks for consent before sending crash reports. ([#949](https://github.com/aaru-dps/Aaru/issues/949))

## Upgrade notes

- Data Position Measurement is measured by default at the end of every CD, DVD and Blu-ray dump. Use `--dpm false` to skip it.
- Data Position Measurement is stored in a new libaaruformat block. Images that contain it need libaaruformat 1.0.0-beta.2 or later to read that block.
- The DPM media tag type has been removed, and the Data Position Measurement API now uses a structure of control points instead of Alcohol 120% tables.
- Aaru requires Aaru.Compression.Native 6.0.0-beta.2 and Aaru.Checksums.Native 6.0.0-beta.2. Earlier native libraries use an incompatible API.
- Existing users are asked once whether to share crash reports.

## AaruFormat

- **New:** Data Position Measurement block, verified by its CRC, kept when resuming a dump and recoverable with erasure coding.
- **New:** `repair-cd-arena` libaaruformat tool command, recovering CD sector prefix and suffix data in images whose resumed dump sessions left the deduplication table pointing past the stored data. It has a `--dry-run` mode.
- **Changed:** Block caches are limited by the memory they hold (512 MiB for data, 8 MiB for block headers) instead of by entry count. Sequential reads of large images no longer cache the whole image and run out of memory.
- **Changed:** CD sector headers that are not valid BCD, or that are on negative LBAs, are stored as they are instead of being regenerated.
- **Fixed:** Damaged blocks could not be recovered with erasure coding while opening an image.
- **Fixed:** Damaged images could make CD prefix and suffix reads go out of bounds. They now return an error.
- **Fixed:** Double free after error paths, cache memory leaks and a use-after-free when writing images.
- **Fixed:** Mode 1 sectors with a wrong prefix or ECC/EDC were reported as correct, and all-blank Mode 2 tracks were written without a deduplication table.
- **Fixed:** PS5 and UHD Blu-ray media types were missing from metadata.
- **Fixed:** Resumed CD dumps overwrote custom sector prefix and suffix data from earlier sessions.
- **Fixed:** Uninitialized memory could be written into CD prefix and suffix data.
- **Fixed:** Unknown flux captures crashed instead of returning an error.

## Archives

- **Fixed:** ACE and RAR solid entries after a non-solid entry ignored the previous state.
- **Fixed:** ACE did not pass the dictionary size to the decompressor.
- **Fixed:** AMG dropped a final file header ending exactly at the end of the file, and ARC listed file information blocks as entries.
- **Fixed:** AMG, ARC and STFS could not find entries by name.
- **Fixed:** ARJ, LHA, Tar, Ar and Cpio entries included one byte too many.
- **Fixed:** Crafted or truncated ACE, AMG, ARC, ARJ, Ar, Compact Pro, Cpio, DiskDoubler, HA, LHA, RAR, StuffIt, StuffIt 5, StuffIt X, Symbian, Tar, ZIP and Zoo archives crashed, hung or ran out of memory. Headers, entries and forks are now validated against the file.
- **Fixed:** RAR extended times were decoded wrongly, and files in RAR 1.x solid archives were not marked as solid.
- **Fixed:** Several archive plugins leaked the data fork stream.
- **Fixed:** STFS files were read with length and starting block swapped.
- **Fixed:** Tar base-256 sizes wrapped negative and GNU sparse data was read from the wrong offset.

## Command line

- **New:** `dpm` command, measuring the Data Position Measurement of a medium already dumped to an AaruFormat image and adding it to the image.
- **New:** Option to ignore sectors not found when merging images.
- **Fixed:** A plugin printing data read from the media could crash the command line.
- **Fixed:** Listing files showed duplicate entries.
- **Fixed:** The analyze command did not find the resume sidecar.

## Compression

- **Changed:** Aaru.Compression.Native 6.0.0-beta.2, with a unified API and multithreaded LZMA and Zstandard.
- **Changed:** Decompression errors are no longer ignored. UltraISO, PowerISO, EWF, UDIF, NDIF and ZIP reads fail instead of returning corrupted data.
- **Fixed:** Opening lzip compressed files failed with SharpCompress 0.50.

## Data Position Measurement

- **New:** Graph of the data density and rotation speed, saved next to the image.
- **New:** Measured from drives on CD, DVD and Blu-ray with any number of layers, handling unreadable sectors, speed changes and audio sectors.
- **New:** Measured on Xbox Game Discs with OmniDrive units and unlocked Kreon drives.
- **New:** Read and written in AaruFormat and Alcohol 120% images, read from BlindWrite 4 and 5 BWA files, and converted between image formats.
- **New:** Shown by the image info command.
- **Fixed:** Every entry lost a constant angle because the time the host spent between commands was not counted.

## Devices

- **Fixed:** Adaptec, Plextor and SyQuest vendor commands were built wrongly.
- **Fixed:** ATA: READ SECTORS in LBA48 mode issued a 28-bit read, the physical sector size was zero for large exponents, and several commands did not transfer data.
- **Fixed:** ATA: the last sector of each track was not read when dumping or scanning in CHS mode.
- **Fixed:** Devices were not closed and their buffers not freed when disposed.
- **Fixed:** GD-ROM: READ FULL TOC retries after the disc swap, and reads past the disc bounds in the high density area.
- **Fixed:** Linux: successful reads were marked as failed, SD/MMC cards were not detected, and MMC command timeouts overflowed.
- **Fixed:** MMC: READ CAPACITY block sizes were parsed wrongly, READ TOC/PMA/ATIP reused a stale allocation length, and the first session Lead-Out was off by 150 sectors.
- **Fixed:** Remote: headers split across network packets were corrupted, server lengths were not validated, and sockets leaked.
- **Fixed:** SCSI: MODE SELECT(10), READ(16) and READ REVERSE(16) built wrong commands. READ(16) crashed on every call.
- **Fixed:** SCSI: page 83h parsing, READ LONG detection and allocation lengths wrapping on maximum-size data.
- **Fixed:** SD/MMC: MMC cards were misdetected as SD cards.
- **Fixed:** Windows: device handles and descriptor memory leaked for every device, and SD/MMC command data was overwritten.

## Dumping

- **New:** The media graph continues from the existing graph image when resuming.
- **New:** VideoNow, VideoNow Color and VideoNow XP discs are detected and their offset set. ([#889](https://github.com/aaru-dps/Aaru/issues/889))
- **Changed:** A clear message is shown when a device cannot be opened.
- **Changed:** All drive speed settings, including OmniDrive hyper and ludicrous speeds, are clamped to the speed you set.
- **Changed:** Device reports no longer test GD-ROM drives with trap discs.
- **Changed:** Dumps, media scans, conversions, merges and sidecar creation report the abort reason, and say they were aborted instead of finished.
- **Changed:** The total dump time includes trimming, retrying and Data Position Measurement, for every kind of media.
- **Fixed:** CD: the ISRC was set on discs without one, BCD subchannel was always detected, C2 flags and retried subchannel used the wrong LBA, and the hidden track start was wrong when resuming.
- **Fixed:** ImgBurn logs were always set as the HDD profile.
- **Fixed:** Kreon drives did not handle read errors in the video partition.
- **Fixed:** Resume bookkeeping, skipped block counts and error placeholders were wrong in several ATA, Kreon, OmniDrive, SBC, SSC and Xbox Game Disc paths.
- **Fixed:** Sectors that were attempted and failed were not always recorded as errored in the image.
- **Fixed:** Speed showed 0 KiB/s when dumping raw Blu-ray.
- **Fixed:** Xbox Game Disc protection extent fills were not recorded as errored.

## Filesystems

- **New:** HFS+ shows BSD permissions and Finder information on files.
- **New:** UDF volumes on raw (non-compatible mode) MRW media are detected and read. ([#284](https://github.com/aaru-dps/Aaru/issues/284))
- **Fixed:** AmigaDOS did not read FFS-style data blocks on OFS-flagged volumes.
- **Fixed:** Amstrad CP/M sidedness, second side sector numbers and the system attribute were wrong.
- **Fixed:** BTRFS, exFAT, HPFS and NTFS crashed or looped on corrupt structures.
- **Fixed:** FAT crashed on BPBs whose reserved area exceeds the volume ([#642](https://github.com/aaru-dps/Aaru/issues/642)), on overflowing cluster numbers and on corrupt long file name entries.
- **Fixed:** HFS and HFS+ returned file types and creators byte-reversed ("TXET" instead of "TEXT").
- **Fixed:** HFS reads were misplaced on raw CD images.
- **Fixed:** HFS+ extents overflow, catalog and attributes searches failed on some volumes.
- **Fixed:** MINIX and UFS trusted the superblock for the directory entry format instead of detecting it.
- **Fixed:** ODS truncated files over 4 GiB and could not follow extension headers.
- **Fixed:** ProDOS extended files failed to open, and PFS reads after seeking returned data from the old position.
- **Fixed:** QNX4, QNX6, UNIX boot filesystem and Reiser4 rejected the last block of the partition.
- **Fixed:** RT-11 reported a wrong cluster count, SolarFS crashed getting information, VxFS swapped block count and size, Locus could not reach inodes over 32767, and HPOFS advanced the position wrongly.
- **Fixed:** The Wii filesystem read files at a quarter of their real offset.
- **Fixed:** UDF looked entries up case-insensitively first, picking the wrong file when names differed only in case.
- **Fixed:** XENIX used a wrong division base. ([#782](https://github.com/aaru-dps/Aaru/issues/782), [#783](https://github.com/aaru-dps/Aaru/issues/783))

## Formats

- **New:** Alcohol 120% list of sectors that could not be read.
- **New:** D88 old style images. ([#834](https://github.com/aaru-dps/Aaru/issues/834))
- **New:** Long sectors from 2048 bytes per sector ISO images, and conversion of MODE1/2352 images into ISO.
- **Changed:** Data files are found next to the descriptor or cue sheet in Alcohol 120%, BlindWrite 5, CDRDAO, CDRWin, CloneCD, GDI, PowerISO, UltraISO and VMware, instead of in the current directory.
- **Fixed:** CDRDAO parsed INDEX positions wrongly and crashed on a second INDEX in a track.
- **Fixed:** Crafted or corrupt images crashed, hung or ran out of memory in Apridisk, AppleNIB, BlindWrite 4, CHD, CopyQM, CPCDSK, CrunchDisk, DiscJuggler, DiskCopy 4.2, DiskDupe, EWF, HDCopy, HxCStream, KryoFlux, SaveDskF, SnatchIt, SuperCardPro, TeleDisk, UkvFdi and WUX.
- **Fixed:** DART Apple II images failed to open, RayDIM tracks past track 0 were shifted, and DriDiskCopy NEC 2HD images seeked past the end of the file.
- **Fixed:** Every VDI and WCDiskImage image failed to open, and no EWF v2 image could open.
- **Fixed:** Game Boy, Master System, NES, Mega Drive and Super Nintendo headers were detected or parsed wrongly, and 512 KiB ISO 9660 images were identified as Super Nintendo cartridges.
- **Fixed:** IMD returned zero-filled sectors from truncated images as dumped.
- **Fixed:** MagicISO, GDI, DIM and DiscFerret sector tags, sizes and track maps were wrong.
- **Fixed:** NDIF segmented images and UDIF chunks were read wrongly.
- **Fixed:** Nero, PowerISO and UltraISO let callers corrupt cached data.
- **Fixed:** Partimage scanned its bitmap wrongly, Virtual98 accepted any file, and CopyTape dropped the last file without a trailing filemark.
- **Fixed:** QCOW2 ignored the all-zeros cluster flag, QED broke on large clusters, and Parallels computed a wrong data offset.
- **Fixed:** Raw images rebuilt sectors with wrong numbering and seeked long sectors wrongly.
- **Fixed:** VHD and VHDX differencing images never found their parent.
- **Fixed:** VMware disks read their tail as zeros, and UltraISO images over 4 GiB were wrong.

## GUI

- **New:** Setting to share crash reports.
- **New:** The metadata editor can edit the version list of each required operating system.
- **Fixed:** Extracting files did nothing.
- **Fixed:** Images, filters, devices and log files were left open on errors and on exit.
- **Fixed:** Logs, progress and device events were updated from the wrong thread.
- **Fixed:** Release type and barcode type of loaded metadata were not shown.
- **Fixed:** Resume files containing dump hardware were rejected.
- **Fixed:** Saved INQUIRY and ATA IDENTIFY files were empty.
- **Fixed:** Selecting a CD-TEXT media tag again corrupted its data, and short ATIP, CD-TEXT and INQUIRY tags crashed.
- **Fixed:** Startup could hang or leave Aaru running without a window.
- **Fixed:** The last sector of each track was not verified.
- **Fixed:** Wrong generic media icons, Plextor silent mode write speed and free cluster percentage.

## Image merging

- **Changed:** Bad blocks inside a successful dump try are merged.
- **Changed:** Images with different sector counts can be merged.
- **Changed:** The primary image's bad blocks are copied from the secondary, and images without dump information are treated as fully good.
- **Changed:** The resume file next to the image is used, and preferred over the image's own dump hardware.

## ISO9660

- **New:** Acorn ARCHIMEDES extension: RISC OS application names, filetypes, load and execution addresses and attributes.
- **New:** Amiga Rock Ridge extension: protection bits and comments.
- **New:** Apple extensions: resource forks, Finder information, HFS and ProDOS types, and restored ProDOS filenames.
- **New:** Arbitrary Attribute Interchange Protocol attributes and POSIX ACLs.
- **New:** Rock Ridge sparse files and creation time, and detection of Rock Ridge from its extension identifier.
- **New:** Shift-JIS encoded volume identifiers.
- **Changed:** File name lookups use an index per directory. Directories with 100000 files took hours.
- **Fixed:** Discs with a path table bigger than its entries failed. ([#958](https://github.com/aaru-dps/Aaru/issues/958))
- **Fixed:** Entries pointing at themselves or a parent looped forever.
- **Fixed:** Entries with empty filenames looped forever. ([#836](https://github.com/aaru-dps/Aaru/issues/836))
- **Fixed:** Filenames that are literally "." or ".;1" were modified. ([#956](https://github.com/aaru-dps/Aaru/issues/956))
- **Fixed:** Files lost their attributes when their record came after their associated file.
- **Fixed:** Malformed System Use entries looped forever.
- **Fixed:** Rock Ridge symbolic links were truncated, file types and relocated directory attributes were wrong, and timestamps were shifted by twice the GMT offset.
- **Fixed:** Rock Ridge was read from the Joliet tree on discs that have both.
- **Fixed:** zisofs files were truncated.

## Localization

- **Changed:** Spanish translation uses Castilian Spanish.

## Partitions

- **Fixed:** Acorn, DEC and Rio Karma partitions had size and length swapped.
- **Fixed:** AIX, Atari, BSD, NeXT, Plan 9, SGI, Sun and Xbox 360 partitions were misplaced or wrapped past 4 GiB.
- **Fixed:** APA, Apple, GPT, Human68k, MBR, PC-98, RDB and VTOC entries were not validated, and old Apple maps had start and size swapped.
- **Fixed:** RDB chains could loop forever.

## Performance

- **Changed:** Directory and path caches in BTRFS, ext2/3/4, F2FS, FAT, FATX, HPFS, JFS, MINIX, NTFS, PFS, ReiserFS, Reiser4, UFS and XFS.
- **Changed:** Faster checksums, entropy calculation and sidecar creation.
- **Changed:** Faster sector reads in AaruFormat, CDRWin, CloneCD and raw images.

## TUI

- **Fixed:** The file list could not be used with the keyboard, and dialogs ignored Enter and Escape.

## For developers

- Corpus-free unit tests for helpers, checksums, CD sectors, subchannels, geometry, image merging, VideoNow, Super Nintendo identification and Data Position Measurement.
- Compression tests running the Aaru.Compression.Native test suite through the C# wrappers.
- Tiered digest-based verification of filesystem contents, used by most filesystem tests.
- ISO9660 tests for the Rock Ridge, AAIP, Amiga, Apple and Acorn extensions, and a test harness for AIX minidisks.
- Helper fixes: BigEndianBitConverter.ToGuid skipped a byte, ToString overloads reversed the wrong bytes, corrupt timestamps threw, and ArrayFill could loop forever.
- Updated libaaruformat to 1.0.0-beta.2, Aaru.Checksums.Native and Aaru.Compression.Native to 6.0.0-beta.2, Avalonia to 12.1.2, Consolonia to 12.0.3.13, Spectre.Console to 0.57.2, SharpCompress to 0.50.4, Sentry to 6.10.0, Serilog to 4.4.0, SkiaSharp to 4.151.2 and .NET libraries to 10.0.11.

# [6.0.0-beta.1] - 2026-07-15

## Added

### - AaruFormat

- Erasure coding support.

### - Archives

- ACE archive support.
- AR archive support.
- ARJ and ARJZ archive support.
- Compact Pro archive support.
- CPIO archive support.
- DiskDoubler archive support.
- Expert Witness Compression Format (EWF) archive support.
- LHA/LARC/PMARC archive support with extended header handling.
- RAR archive support.
- StuffIt archive support.
- StuffIt 5 archive support.
- StuffIt X archive support.
- TAR archive support, enhancing detection to accept checksum-validated V7 headers.
- ZIP archive support, including extended attributes and metadata handling.

### - Commands

- Image analyze command, with support for more than 50 filesystems, colorized output and deduplication of errored and undumped sectors.
- Option to use long sectors for image checksum command.
- Option to select volume for file extraction and listing.
- `write-metadata` command to handle metadata writing for AaruFormat images.

### - Compression

- Apple KenCode compression algorithm. Fixes #122
- Apple LZH compression algorithm. Fixes #121
- PKWARE Data Compression Library (Blast) decompression.
- StuffIt compression algorithm (ShrinkWrap). Fixes #123
- StuffIt compression streams (Arsenic, Compress, Huffman, Lzah, Method13, Method14, MW, Rle90).
- StuffIt X compression streams (Blend, Brimstone, Cyanide, Darkhorse, Deflate, English, Iron, X86).
- DiskDoubler compression streams (ADn, CompactPro, DDn, LZW, Method2, Stac LZS).
- ZIP compression streams (Deflate64, Implode, Reduce, Shrink, PPMd, WavPack, JPEG).

### - Conversion

- AACS decryption pipeline.
- CSS decryption moved to its own pipeline.
- GameCube/Wii conversion pipeline with partition parsing, junk detection, media tag injection and metadata enrichment.
- Nintendo DVD descrambler and conversion of negative sectors on Nintendo discs.
- Option to bypass PS3, Wii and Wii U decryption during conversion.
- PS3 conversion pipeline with IRD file parsing, disc key derivation, encryption map, SFO title extraction and media tag injection.
- Support for `.bca` sidecar detection for GameCube/Wii discs.
- Wii U conversion pipeline with TOC parsing, title key extraction, decryption and media tag injection.

### - Dumping

- C2 error pointer detection and concealed audio convergence repair for secure audio CD reading, with `--c2-repair` option to toggle it.
- Error recovery support and related logging.
- HD DVD AACS support.
- Option to dump the Lead-Out (now optional).
- Option to skip retrying sectors usually used by SafeDisc copy protection.
- Option to start retrying errors in reverse.
- Remaining time estimation while dumping.
- Support for dumping audio, data tracks, first track pregaps and lead-outs with OmniDrive units, including HyperSpeed.
- Support for dumping NGCW (Nintendo GameCube/Wii) discs.
- Support for dumping XGD1/2/3 with OmniDrive units.
- Support for raw Blu-ray reading with OmniDrive units.

### - Filesystems

- GDFX/XDVDFS is now a fully readable filesystem.
- PlayStation File System is now a fully readable filesystem.

### - Filters

- BinHex 4.0 filter for decoding Macintosh files.
- Zstandard compressed files filter.

### - Formats

- CrunchDisk disk image support.
- Disk eXPress (DXP) disk image support.
- Expert Witness Compression Format (EWF) disk image support.
- MagicISO UIF disc image support. Fixes #258
- Nintendo Wii U compressed disc image (WUX) support.
- Preliminary KryoFlux support.
- Quick Release Sector Transfer (QRST) disk image support, including PKWARE-compressed V5 images.
- Redumper DVD and Blu-ray image support.
- Software Pirates SNATCH-IT disk image support.
- Sydex CopyQM+ Self-eXtracting Disk (SXD) image support.
- The Duplicator disk image support.
- partclone v0002 image format support. Fixes #260

### - Media tags

- PS3 related media tags synchronization with libaaruformat.
- Wii U media tags.

### - Partitions

- Sony APA partitioning scheme.

### - Testing

- Unit tests for Reed Solomon ECC encoding and correction.
- Unit tests for reading of some LisaFS disks.
- Test fixtures for LIF filesystem and V7 TAR archives.

## Changed

### - Dumping

- Enable C2 only when media contains audio tracks.
- On Linux prefer SCSI generic device if available.
- Reworked all CD ECC code, should correct more errors now.
- Show dumping speed when reading raw DVD.
- Spin up drive before starting to retry errors, otherwise first retried sector usually always fails.

### - Flux

- Ability to merge flux images.
- A2R images are now aligned with index, handling index signal at different resolution than data.
- Handle HxC images which don't start at index.
- KryoFlux data does not have to be index aligned.
- Refactored SuperCardPro support.

### - Formats

- DiskCopy 4.2 Twiggy sector ordering refactored for a more precise approximation of real media, with support for the spare bad block sector track allowing to read disks with remapped sectors.
- NDIF, UDIF and DART now support LZH, KenCode and StuffIt compressed images.
- NDIF now verifies CRC. Fixes #88
- Partimage and Partclone now implement media image verification with CRC32 checks, including support for the legacy x64 bug. Fixes #89, #90
- SaveDskF now supports LZMW decompression. Fixes #108

### - GUI

- Add bypass Wii decryption dump option.
- Add specific error message for insufficient permissions on device opening in Windows.
- Highlight long Blu-ray sector.

### - Removed dependencies

- Removed DotNetZip dependency.
- Removed SharpCompress usage for BZip2 and LZMA, now using Aaru.Compression library.

## Fixed

- Fix loading of CDRWin BIN/CUE images if those aren't in the current working directory.
- Fix use of volume parameter in extract and list files commands.
- Handle null filesystem gracefully with localized error message. Fixes #561
- [LZip] Fix crashing.
- [NTFS] Guard against too big non-resident data sizes.
- [Sidecar] Filter out null values from files and directories before sorting.
- [sysvfs] Try COHERENT filesystems with volume name. Fixes #771

### - ADFS

- Fix big directory parsing.
- Fix superblock layout and alignment.
- Replace '/' for '.' in file names.

### - GUI

- Do not fill subdirectories repeatedly. Fixes #879
- Fix device list in Linux.
- Fix scrolling issue on filesystem info panel.

### - HFS

- Completely rewrite Catalog and Extents trees. Fixes #912
- Fix reading file offset.

### - HFS+

- Exclude Private Data directory from directory listing. Fixes #917
- Refactor HFSPlusAttrRecord structure to not use explicit layout, it was breaking. Fixes #915

### - ISO9660

- Fix multiple extent reading. Fixes #881
- Fix when 0-length file indicates it has an extended attribute yet it doesn't.
- Guard against directory records too small to have system areas.
- Handle Blu-ray long sectors and raw DVD sectors.

### - UDF

- Fix continuation extents.
- Fix reading UDF 2.50.

# [6.0.0-alpha.19] - 2026-03-11

## Added

### - Commands

- Command to generate JSON schema for Aaru metadata files.

### - Compression

- LZO compression algorithms.
- LZVN compression algorithm.
- Native version of LZVN compression algorithm.
- XZ buffer compression and decompression.

### - Dumping

- Support for reading DVD lead-in and lead-out.
- Support for OmniDrive DVD reading.
- Dump PS5 DI/BCA.

### - Filesystems

- Acorn Advanced Disc Filing System (ADFS) is now a fully readable filesystem.
- Acer File System is now a fully readable filesystem.
- AO-DOS filesystem is now a fully readable filesystem.
- AmigaDOS filesystem is now a fully readable filesystem.
- AtheOS is now a fully readable filesystem.
- B-tree file system (btrfs) is now a fully readable filesystem.
- BeOS filesystem (BeFS) is now a fully readable filesystem.
- BeOS (old) filesystem is now a fully readable filesystem.
- Coherent filesystem is now a fully readable filesystem.
- Cram filesystem is now a fully readable filesystem.
- DEC Files-11 (ODS-2/5) is now a fully readable filesystem. Fixes #130
- DEC RT-11 is now a fully readable filesystem.
- ECMA-67 is now a fully readable filesystem.
- exFAT is now a fully readable filesystem. Fixes #686
- Extended Acer Filesystem is now a fully readable filesystem.
- ext2, ext3 and ext4 are now fully readable filesystems.
- F2FS is now a fully readable filesystem.
- HFS is now a fully readable filesystem. Fixes #391
- HFS+ is now a fully readable filesystem.
- High Performance Optical File System (HPOFS) is now a fully readable filesystem.
- HP Logical Interchange Format (LIF) is now a fully readable filesystem.
- HPFS is now a fully readable filesystem.
- IBM Journaling File System (JFS) is now a fully readable filesystem.
- Linux extended filesystem (ext) is now a fully readable filesystem.
- Locus is now a fully readable filesystem.
- MicroDOS is now a fully readable filesystem.
- Minix is now a fully readable filesystem.
- Microsoft New Technology File System (NTFS) is now a fully readable filesystem.
- NILFS2 is now a fully readable filesystem.
- Nintendo optical filesystem is now a fully readable filesystem.
- OS-9 Random Block File (RBF) is now a fully readable filesystem.
- Professional File System (PFS) is now a fully readable filesystem.
- ProDOS is now a fully readable filesystem.
- QNX4 is now a fully readable filesystem.
- QNX6 is now a fully readable filesystem.
- Reiser v3 file system is now a fully readable filesystem.
- Reiser v4 is now a fully readable file system.
- SGI Extent File System (EFS) is now a fully readable file system.
- SmartFileSystem (SFS) is now a fully readable filesystem.
- Squash file system is now a fully readable filesystem.
- System V filesystem is now a fully readable filesystem.
- UDF is now a fully readable filesystem. Fixes #446
- UNIX 7th Edition filesystem is now a fully readable filesystem.
- UNIX boot filesystem (bfs) is now a fully readable filesystem.
- UNIX file system (UFS) is now a fully readable filesystem.
- Veritas is now a fully readable filesystem.
- Xia is now a fully readable filesystem.
- XENIX filesystem is now a fully readable filesystem.
- XFS is now a fully readable file system.

### - Formats

- CHD compressed compact disc image support. Fixes #107
- CHD v5 image support. Fixes #106
- Easy CD Creator disc image (.CIF) support. Fixes #443
- PowerISO / gBurner disc image support. Fixes #254
- UltraISO disc image support. Fixes #255
- WinOnCD disc image support. Fixes #599

### - ISO9660

- Support for RISC OS system area.
- Full support for zisofs.

### - HFS+

- Support for zlib and lzfse compressed files.
- Support for reading all extended attributes.

### - Media tags

- Wii U Disc Key media tag.
- PS3 related media tags.

### - Partitions

- Implement traversing and enumeration of AIX minidisk partitions. Fixes #7

### - Source generators

- Big endian structure swapping source generator.
- PDP endianness swapping source generator.

## Changed

### - Device reports

- Rework device reports to try other commands if one fail and log them.
- Dynamically figure out the buffer size for raw DVD reading.

### - Dumping

- Only re-read pregap sectors that belong to track type changes.

### - Filesystem identification

- Rename FFS to UFS.
- UFS detection improved with additional superblock variants (A/UX, 386BSD, RISC/os, Sun, OSF/1, HP-UX, Ultrix).

### - GUI

- Make image path visible whatever tab is selected when editing image's metadata.
- Show negative sectors in sector viewer.

### - Pascal filesystem

- Enhanced structures to be marshalable.
- Try both endians.
- Use marshalling.
- Add option for text decoding.
- Added filesystem consistency checks.
- Add machine type detection.

### - Refactoring

- Use new source generator based big endian marshaller across all filesystems, filters, images, and partitions.
- Remove reflection based SwapStructureMembersEndian.

### - Sidecar

- Disable default calculation of SpamSum on sidecar creation.
- Ensure sidecar gets always filenames without paths.

## Fixed

- Correct processing of headerless CD-Text coming from images, in image info command. Fixes #662
- Configure Spectre.Console to propagate exceptions so they are handled by us.
- Divide by zero error.
- Escape markup in CD-Text logging to prevent formatting issues.
- Fix creating sidecar of files with brackets or braces.
- Fix listing files with braces.
- Fix logging of Blu-ray disc information to avoid crash when information contains braces or brackets.
- Fix missing markup end tag.
- Handle invalid ISO9660 dates.
- Handle parallel track path in PFI.
- Sanitize volume names by replacing '/' and '\' with '_'.

### - GUI

- Fix barcode casting.
- Fix wrongly using marked up path in image metadata editor.

# [6.0.0-alpha.18] - 2026-01-06

## Added

### - Formats

- Flux support in AaruFormat.
- HxCStream image format support.

### - Image merge

- Progress updates and localization for hardware processing.

### - Media tags

- Floppy write protection media tag.

### - Packaging

- Application icon.
- Debian packaging files.
- Desktop entry and package installation configuration for Linux.
- RPM packaging files.

### - Testing

- Test suite for flux.

## Changed

### - A2R format

- Updated A2R functionality.

### - Database

- Increase timeout to 300 seconds when updating the database.

### - Dumping

- Reorder columns in progress display for media dump command.

### - Image merge

- Add abort checks in sector processing loops in dump hardware creation.
- Do not stop on merge if secondary image fails to copy negative or overflow sectors.
- Do not try to merge negative or overflow sectors if secondary image lacks them.
- Optimize sector override checks by using HashSet for O(1) lookups in dump hardware creation.
- Sort merged hardware by the starting LBA of the first extent.

# [6.0.0-alpha.17] - 2025-12-26

## Changes

### - AaruFormat

- Changed on-disk layout of overflow and negative sectors. All images made with previous alpha releases are incompatible.

# [6.0.0-alpha.16] - 2025-12-21

## Added

### - AaruFormat

- Enable negative and overflow sectors.

### - Commands

- Command to merge two images into a combined third image.
- Option to compare command to use long sectors for comparison.

### - Dumping

- Option to fix sectors that didn't pass integrity checks.
- Paranoia mode to check integrity of sectors before writing them to the image.
- Support for dumping the 2nd layer PFI of DVDs.

### - GUI

- Aaru metadata editor.
- Alternating row colors and hover effects to data grids.
- Dark theme media type icons and logos.
- Encryption options to media dump window.
- High resolution versions of folder and generic icons.
- Icons to menus, buttons, and tabs.
- Input gestures and hotkeys for menu items.
- Paranoia options to media dump window.
- Scroll viewers for improved scrolling behavior.
- Text wrapping to labels.
- Window to edit AaruFormat files basic metadata.

### - Image verification

- Allow to verify only data (non-audio) tracks.

### - Media types

- Sony HyperStorage media type.

## Changed

### - Commands

- Show absolute LBA in verify image with tracks.
- When comparing two images be specific about their contents.

### - GUI

- Many UI layout improvements for better responsiveness and usability.
- Media dump options moved into tabs.
- Use dynamic resources for improved theme support.
- Use new image conversion algorithms.

### - Image conversion

- Do not try to convert flags, ISRC or CD-TEXT in negative or overflow sectors.
- Implement abortion in image conversion process.
- Reworked image conversion to separate into parts and moved to Aaru.Core.

### - Refactoring

- General code cleanup and reformatting.
- Optimize LINQ queries.
- Replace regex with source generation.
- Simplify boolean comparisons.
- Use collection expressions.
- Use null propagation.
- Use static lambdas for improved performance.

## Fixed

- Bug in string formatting in EVPD prettyfier.
- Convert calling the logger instead of the error events.
- Do not convert undumped overflow and negative sectors.
- Error by one in overflow sectors conversion.
- Long file name handling issues.
- Text wrapping in ImageInfo labels. Fixes #877

### - AaruFormat

- Sector status not propagating properly in ReadSectors[Long].
- When marshalling booleans treat them as 1-byte signed integers.

# [6.0.0-alpha.15.1] - 2025-11-21

## Fixed

- Showstopper bug in GUI.

# [6.0.0-alpha.15] - 2025-11-21

## Added

- More vendor IDs for MultiMediaCard and SecureDigital devices.
- Humanized media type in several places.
- More colorization.

### - GUI

- Connecting to AaruRemote servers.
- Device information.
- Dumping media.
- IMGBurn log viewer.
- Media information.
- MHDD log viewer.
- Scanning media.

## Changed

### - Dumping

- Better more stable speed calculation algorithm.

### - Media scanning

- Better more stable speed calculation algorithm.

### - TUI

- New cyberpunk neon style theme.

## Fixed

- PMA naming in several places.

### - Alcohol 120% disc image

- Fixed reading media tags

# [6.0.0-alpha.14] - 2025-10-27

## Added

- GUI.

# [6.0.0-alpha.13] - 2025-10-21

## Added

- AaruFormat V2.

## Fixed

- Several colorization fixes in console output.
- Fix spiral drawing for 80mm DVDs.

# [6.0.0-alpha.12] - 2025-09-28

## Added

### - Archives

- Support for AMG archives
- Support for ARC archives
- Support for HA archives
- Support for PAK archives
- Support for Xbox 360 Secure Transacted File System (STFS) archives
- Support for ZOO archives

# [6.0.0-alpha.11] - 2025-08-22

## Added

### - Console

- Add colors to all output from console, except from plugins themselves (this will come later).

## Fixed

### - Media detection

- Fix detection of BD-R when profile is set wrong by drive.

### - Media information

- Fix media information not returning anything.
- Prevent crash when incorrect MMC features are returned by the drive.

### - Media scanning

- Fixed wrong speed average.

### - Decoding

- Guards against certain EVPD page 80h.

### - Dumping

- Show MAX instead of "0x" when dumping CDs.
- DI and BCA will be dumped from all Blu-ray derived media types.

## Changes

- Add Sentry to catch and send exceptions to be reviewed.
- Add option to save log file globally.
- Disable automatic creation of log file on dumping, use global log file.
- Updated to .NET 10

# [5.4.1] - 2025-08-14

- Updated EntityFrameworkCore due to compatibility issues.

# [5.4] - 2025-08-14

- Updated to run on more modern systems. No changes applied.

# [6.0.0-alpha10] - 2025-04-24

## Added

### - Archives

- Support for archive formats:
  - Identify, list contents, extract contents.
    - Symbian Installation File (SIS, SISX).

### - Dumping

- Add HL-DT-ST raw DVD read support
- Add Lite-On raw DVD read support
- Find CSS keys from pattern attack

### - Filesystems

- Implement full support for mounting, reading and extracting Commodore 1540/1541/1571/1581 filesystems.

### - Fletcher-32 checksum

- ARM NEON implementation if supported by running host.
- SSSE3 implementation if supported by running host.

### - Formats

- A2R flux format support
- HyperFlex floppy formats.
- SuperCard Pro flux parsing

## Fixes

### - Commands

- Continue identifying filesystems if one of them throws an exception, and ask user to fill a report about it.
- Ensure a directory that exists with the same name of a file is considered as file already existing.
- Fix creation of metadata sidecar for optical media images not mounting supported filesystems.

### - Devices

- Make Kreon SCSI CDB10 for Linux.
- Fix spiral maximum sector count for DDCD parameters from a real DDCD-R disc.
- Workaround some devices not liking oddly sized buffers when calling MODE SENSE (6) / MODE SENSE (10).

### - SCSI response decoders

- Fix decoding of MODE SENSE (10) pages in page 0 format.
- Fix handling of corrupt/invalid MODE SENSE (6) block descriptors. Fixes #842
- Fix SCSI SENSE not being decoded if VALID bit set. Fixes #824

### - Dumping

- Check title keys resume for null when not a DVD Video (#827)
- Check sector validity when reading scrambled using Plextor drives.
- Fix USB field sizes for 64-bit Windows systems.
- Fix trying to write to subchannel log when there's none available.
- In CD-i discs with no tracks in TOC and an audio lead-out, fix setting track 1 as data.
- When trimming or retrying using scrambled mode, fix offset and check validity of data sectors because drive can report
  no error but return errored data.

### - ISO9660 filesystem

- Do not declare the presence of MODE 2 sub-headers based on long sector content, but on tag presence on media image.
- Fixed performance issue caused by reading the whole data previous to the asked offset.

### - VirtualPC disk image

- Create and flush footer separately.
- Implement support for writing sparse (dynamically allocated) images.
- Use same CHS calculation as VirtualPC.

# [6.0.0-alpha9] - 2022-12-23

## Added

### - Adler checksum

- SSSE3 implementation if supported by running host.

### - Apple Data Compression algorithm

- Use faster native library if supported by running host.

### - Apple RLE compression algorithm

- Use faster native library if supported by running host.

### - Apple Universal Disk Image Format

- Support for LZFSE compressed images (ULFO).
- Support for XZ compressed images (ULMO).

### - Atari Lynx cartridge dumps

- Dumping by supported hardware.
- Support by `print`, `convert`, `info`, `entropy`, `checksum`, `compare` and `create sidecar` commands.

### - BZIP2 compression algorithm

- Faster non-native implementation.
- Use faster native library if supported by running host.

### - Console

- Use new console system that allows to show colors, tables and progress bars in command line.

### - CRC32 checksum

- ARM specific instructions if supported by running host.
- PCLMUL implementation if supported by running host.

### - CRC64 checksum

- PCLMUL implementation if supported by running host.

### - Dumping

- Draw the MHDD log as an image.
- For most spiral media (CD/DVD/BD) draw a graph with the dump status.
- For non-spiral media draw a block map.

### - FLAC compression algorithm

- Use faster native library if supported by running host.

### - LZFSE compression algorithm

- Now available if native library is supported by running host.

### - LZMA compression algorithm

- Use faster native library if supported by running host.

### - LZIP compression algorithm

- Use faster native library if supported by running host.

### - NES / Famicom cartridge dumps

- Dumping by supported hardware.
- Support by `print`, `convert`, `info`, `entropy`, `checksum`, `compare` and `create sidecar` commands.
- Support for iNES and NES 2.0 formats

### - Nintendo 64 cartridge dumps

- Dumping by supported hardware.
- Support by `print`, `convert`, `info`, `entropy`, `checksum`, `compare` and `create sidecar` commands.
- Support for `z64` and `n64` formats.

### - Nintendo Game Boy cartridge dumps

- Dumping by supported hardware.
- Support by `print`, `convert`, `info`, `entropy`, `checksum`, `compare` and `create sidecar` commands.

### - Nintendo Game Boy Advance cartridge dumps

- Dumping by supported hardware.
- Support by `print`, `convert`, `info`, `entropy`, `checksum`, `compare` and `create sidecar` commands.

### - Nintendo Game Boy Color cartridge dumps

- Dumping by supported hardware.
- Support by `print`, `convert`, `info`, `entropy`, `checksum`, `compare` and `create sidecar` commands.

### - Retrode cartridge dumping hardware

- Dumping Nintendo 64 cartridges.
- Dumping Nintendo Game Boy cartridges.
- Dumping Nintendo Game Boy Advance cartridges.
- Dumping Nintendo Game Boy Color cartridges.
- Dumping Sega Game Gear cartridges.
- Dumping Sega Master System / Mark III cartridges.
- Dumping Sega Mega Drive / Genesis cartridges.
- Dumping Super Nintendo / Super Famicom cartridges.

### - Sega 32X cartridge dumps

- Support by `print`, `convert`, `info`, `entropy`, `checksum`, `compare` and `create sidecar` commands.
- Dumping by supported hardware.

### - Sega Game Gear cartridge dumps

- Support by `print`, `convert`, `info`, `entropy`, `checksum`, `compare` and `create sidecar` commands.
- Dumping by supported hardware.

### - Sega Master System / Mark III cartridge dumps

- Support by `print`, `convert`, `info`, `entropy`, `checksum`, `compare` and `create sidecar` commands.
- Dumping by supported hardware.

### - Sega Mega Drive / Genesis cartridge dumps

- Full support for converting between `smd` and `bin` formats.
- Support by `print`, `convert`, `info`, `entropy`, `checksum`, `compare` and `create sidecar` commands.
- Dumping by supported hardware.

### - Sega Pico cartridge dumps

- Support by `print`, `convert`, `info`, `entropy`, `checksum`, `compare` and `create sidecar` commands.
- Dumping by supported hardware.

### - Super Nintendo / Super Famicom cartridge dumps

- Support by `print`, `convert`, `info`, `entropy`, `checksum`, `compare` and `create sidecar` commands.
- Dumping by supported hardware.

### - ZSTD compression algorithm

- Now available if native library is supported by running host.

## Changes

- All used checksums now call a much faster native library if supported.
- CICM metadata XML sidecars are deprecated, new more complete JSON format is used instead.
- Remove FreeBSD support code. Use `aaruremote` for dumping devices connected to FreeBSD systems.
- Resume file is now in JSON format. XML resumes will be automatically replaced.
- Use APTD for accessing ATA devices in Windows.

# [5.3.2] - 2022-12-23

## Fixed

### - Aaru Image Format

- DDT verification when its size on-image is bigger than 1MiB.
- Parent block identifier in AaruFormat.
- Track indexes in when a disc contains a hidden track.

### - Apple DOS filesystem

- Calculation of file sizes

### - Apple Macintosh filesystem

- Calculation of file sizes

### - BlindWrite 5/6/7 disc images

- Opening split images in Windows

### - CDRWin cuesheet disc images

- Do not report ISRC as present if no tracks contain ISRC data.

### - Device report

- Add workaround for device report the AccessTek/Optorite DD0203 drive.

### - Devices

- Add transfer size to ATA(PI) IDENTIFY (PACKET) DEVICE commands as required by a recent change in the Linux kernel API.

### - Dumping

- Correct offset fixing when trimming or re-reading errored audio sectors.
- Do not set INDEX 1 to a value higher than what the TOC already said.

### - FAT filesystem

- Fix that first 2 FAT entries are not considered part of the allocation ones, allocating two more.
- Return current clusters when a file overflows the FAT.

### - ISO9660 filesystem

- Do not try to interpret an 0-length Continuation Area.

### - SGI Volume Header

- Partition types not properly interpreted.

## Changes

- Do not allow dumping or converting to image formats that do not properly support hidden tracks when there is a hidden
  track in the media.
- Update Newtonson.Json dependency due to security issues.

# [5.3.1] - 2022-03-06

## Added

### - Device information

- Add another Kingston vendor ID for SecureDigital.
- Add MMC vendor ID for Nokia.

### - Media types

- Add MetaFloppy Mod I.
- Add MetaFloppy.
- Add CRVdisc.

## Fixed

### - Aaru Image Format

- Do not skip blocks that have CRC as 0, as we do not set them for DDTs and CD Prefix/Suffix.
- Fix reading long sectors when all suffixes and prefixes are standard.

### - Device information

- Fix endianness when decoding SD/MMC OCR register.

### - Dumping

- Fix detecting errors from OS buffered reads in Linux.
- When dumping an SD/MMC card try to detect if OS buffered reads are failing, and max readable blocks using sequential
  commands, and downgrade accordingly. Now also detects cards that are totally unreadable.

### - ISO9660 filesystem

- Do not break when an ISO9660/HighSierra/CD-i directory spans several sectors if we only have a partial last sector
  read.
- Do not try to decode empty path table in ISO9660/CD-i/HighSierra.

### - Media detection

- Do not try to read past directory sector in detection of media type.

## Changes

- Fix CRC64 calculations.

# [5.3.0] - 2021-10-01

## Added

### - Aaru Image Format

- DVD CSS related structures.

### - AaruRemote

- Use system URI parser to parse AaruRemote endpoints. Allows to set different ports.

### - Alcohol 120% disc image

- Support for images created by CDRWin 10 and GameJack.
- Support incorrect implementation of images with track 1 pregap made by UltraISO.

### - Apple DOS interleaved disk images

- Support for 13-sector Apple DOS images.

### - Apple Universal Disk Image Format

- Detect LZMA chunks.

### - BlindWrite 4 disc image

- Consider there is subchannel if we have a subchannel file, ignoring header.
- Reverse engineer unknown field that adjusts the file offset per track.

### - BlindWrite 5/6 disc image

- Return empty data where only some tracks has subchannel.
- Support split images.

### - CDRWin cuesheet disc image

- Check if media is a CD when generating track list.
- Detect corrupt DVD images created by PowerISO and stop processing.
- Detect incorrect images created by MagicISO.
- Do not reconstruct long sectors when media is not a CD.
- Set application to MagicISO when appropriate.
- Show a message that DVD images created with MagicISO are most probably unrecoverable garbage.
- Show error message when trying to convert multi-session Redump dumps.
- Support Redump GD-ROM dumps.
- Support writing with hidden tracks (NOT CD-i Ready).
- Try to detect, and workaround, disc images that lack the first track data when there's a hidden track, as such created
  by PowerISO.

### - CloneCD disc image

- More possible values for track mode and index handling.
- Process track entries.

### - Device information

- Check Extended CSD is empty on device info.

### - Device report

- Check support for SCSI READ LONG(16) in device report.
- Try other ways of getting the SCSI MODE SENSE values that are more effective with certain devices.
- Workaround firmware bug in Lite-On iHOS104.

### - Devices

- Better decoding of SecureDigital Card Register.
- More fields to MultiMediaCard's Extended CSD.
- Enlarge sense buffer to 64 bytes.

### - Dumping

- Do not cross into each session's first track pregap as this makes some drives fail.
- Dumping of CSS disc key and title keys.
- Enable storing decrypted CSS sectors.
- Enable to continue dumping non-removable drives if serial number is different using the force option.
- Implement reading SD/MMC using buffered OS calls.
- Workaround some firmware bug in some audio CDs with hidden audio.
- Write media tags to image even when aborted.
- Write MMC/SD card registers to image before closing it.

### - FAT filesystem

- Check entire FAT validity to fix identifying between FAT12 and FAT16.
- Check which FAT is valid (first or second) and use it for FAT12 and FAT16.
- Do not return *invalid argument* when reading a 0-byte sized file.
- Handle directory entries that contain a forward slash in the filename.
- Handle empty directory entries.
- Handle unallocated, but reserved, directories.
- Set encoding before interpreting the BPB.
- Support for FAT32 volumes that uses *sectors* field in BPB.

### - HD-Copy disk image

- Support for different or newer format.

### - Image information

- Show Pre-Recorded Information (PRI).

### - ISO9660 filesystem

- Do not stop processing a directory when there is 1 or more sectors of data left to process.
- Mounting volumes with an invalid path table.

### - Media detection

- Detect ISO 15041 magneto-opticals
- Detect SyJet disks using number of sectors.
- Detect when DVD book type is different from drive's firmware profile.
- PlayStation 5 Ultra HD Blu-ray game discs.
- Ultra HD Blu-ray.
- Xbox Game Disc 4 (Xbox One).

### - Media images

- DiskDupe (DDI) image format.

### - Media information

- Decode Pre-Recorded Information.
- Decode smaller disc information from older DVD drives.
- More media manufacturers.
- Print Disc Key and Sector CMI information.
- Print recordable Physical Format Information (PFI).
- Show hidden track.

### - Media scan

- Allow scanning Audio CD on drives that don't allow READ(12) on them.

### - Nero Burning ROM disc image

- Detect incorrect images where the track mode does not match with the track sector size and try to workaround it.
- Implement support for Nero Burning ROM 4 disc images.
- Support alternate audio track mode number in disc images.
- Support reading sector tags in MODE2 disc images.
- Workaround from invalid images created by MagicISO with invalid session descriptors.
- Workaround images created by MagicISO from DVD discs that contain a completely invalid description and a single track.
- Workaround MagicISO bug in images with more than 15 tracks.

### - RAW (sector by sector) disk image

- Support setting sector size in raw image when the extension describes it.
- Recognize Toast disc images by extension.

### - SCSI response decoders

- Decode fixed or descriptor SCSI sense in a single pass, use whichever was returned by drive.
- Do not skip pages when decoding a page longer than the MODE SENSE buffer.

### - Universal Disk Format filesystem

- Recognize volumes that expected a 2048 bytes per sector device but are in a 512 bytes per sector image.
- Set volume serial as volume set identifier.

### - VirtualBox disk image

- Support for version 1.1+ geometry.

## Fixed

### - Aaru Image Format

- Images that got a wrong track end beyond a leadout on dumping.
- Workaround for corrupt multisession AaruFormat images.

### - AaruRemote

- Ensure remotes pointing to a UNIX device node have the proper absolute path slash.

### - Alcohol 120% disc image

- Prevent writing non-long sectors.
- Reading images with a hidden track.
- Reading images with pregaps.
- Setting session.
- Taking account of session start pregaps when writing Alcohol 120% images.

### - AmigaDOS filesystem

- Guard identification against too small partitions.

### - Apple New Disk Image Format

- Prevent identifying obsolete UDIF images.

### - Apple Universal Disk Image Format

- Data offset.
- Reading obsolete RO images, these require resource fork.
- Sectors in obsolete RO images.

### - BlindWrite 4 disc image

- Reading images with pregaps.
- Track flags.

### - cdrdao disc image

- Track properties.
- Return session.

### - CDRWin cuesheet disc image

- Calculation of sizes when it has *CDG* tracks.
- Completely wrong handling of *PREGAP* value.
- Do not allow CD-only tags on non-CD media.
- Reading track flag when track 1 has a pregap bigger than 150 sectors.
- Sectors calculations.
- Setting index sectors on multi-file images.
- Skipping non-present pregap images when there is more than one.

### - CloneCD disc image

- Detection of track mode.
- File offsets when reading multisession images.
- Image size calculation.
- Invert condition when retrieving flags.
- Partitions on multi-session images.
- Sessions.
- Track 1 pregap.

### - Commands

- Do not crash without configuration when no argument is used.
- Do not try to read arguments when there are none.

### - CPCEMU Disk-File and Extended CPC Disk-File disk image

- Interleaved sectors numbers.
- Reading of images where the headers have different case.

### - CP/M File System

- Handling filenames that contain a forward slash.

### - Devices

- 48-bit ATA commands.
- Block size for SD cards, that must always be read using 512b blocks even if their CSD says otherwise.
- Block size from READ(16).
- Correct transfer length type for MMC/SD cards.
- Decoding MultiMediaCard Extended CSD.
- Decoding of USB or FireWire serial numbers with control characters.
- Decoding SecureDigital CID.
- Detect SD/MMC READ_MULTIPLE_BLOCK in Windows.
- Marshalling MultiMediaCard serial number from CID registers.
- Overflow calculations of blocks when device has more than 0x7FFFFFFF blocks.
- READ CAPACITY(16) block size calculation.
- Stack corruption when sending multiple MMC/SD commands in Linux.

### - DiscJuggler disc image

- Be more lenient with unknown data images.
- Correct image size.
- Do not generate long sectors on non-CD media.
- Offset problem preventing proper read of most images.
- Processing images with MODE 2 tracks.
- Subchannel types being set incorrectly.
- Track flags not readable.

### - Dumping

- Creating sidecar from MMC trying to hash non-existing SD registers.
- Non-CD optical media when drive does not return track list.
- Pregap calculation on first tracks of each session when dumping CDs.
- Re-setting track end when correctly reading a new subchannel that changes the next track start.
- Speed calculations for very fast devices.
- Stop processing sidecar when aborted.
- Use a bigger buffer for READ TOC command that was preventing dumping > 90 track discs.

### - FAT filesystem

- Add a guard for FAT12 and FAT16 to prevent an exception on invalid FAT chains.
- Clusters calculation in FAT12 and FAT16.
- Fix reserved FAT entries.
- Force identification of hard disk volumes made by Atari ST with FAT16 filesystems when they're not bootable.
- In FAT filesystem, 0 means no time stored.
- Interpretation of BPB value used by Atari ST in FAT16 partitions of type BIG GEMDOS.
- Mounting a FAT filesystem that does not contain a valid FS_TYPE field and have invalid clusters.
- Null reference exception in FAT filesystem when entry points to a cluster beyond volume.
- Reading FAT when it has an odd number of clusters.
- Regression in setting timestamps from FAT filesystems.

### - Filesystems

- Creation of destination folders when extracting files.
- Extracting extended attributes

### - Flash-Friendly File System (F2FS)

- Guard against reading beyond partition end when identifying.

### - Image conversion

- Converting tape images using command line.

### - Image verification

- Off by one error when verifying disc images with tracks.

### - ISO9660 filesystem

- Extents not being created for 0 byte files in High Sierra, ISO9660 and CD-i volumes.
- ISO9660, High Sierra and CD-i volumes where the directories span multiple sectors.

### - Kreon firmware (XGD dumping and information)

- Correct calculations on dumping and media information.
- Ensure Kreon commands return proper error status.

### - Media detection

- Detecting CD-R and CD-RW when dumping if drive reports as CD-ROM.
- DVD discs being detected always as -ROM when the drive returned this profile on dump.
- Misdetecting optical discs as flash drives.
- Number of blocks for 70Gb iomega REV.
- XGD.

### - Media images

- Fix full TOC generation.

### - Media scan

- Calculating blocks to read when dumping or scanning MMC/SD.
- Seeking test in SD/MMC media scan.

### - Nero Burning ROM disc image

- Incorrect size in multisession media.
- Invalid pregaps detected.
- Long sectors returning subchannel.
- Reading MODE 1 sectors from track marked as MODE 2.
- Returning long sectors in non-CD media.
- Track starts and ends made no sense.
- Unreadable track flags.
- Wrong raw bytes per sector.
- Wrong sessions in some media.

### - Parallels disk image

- Images bigger than 4GiB.

### - QEMU Copy-On-Write disk image

- Align structures when writing.

### - QEMU Copy-On-Write v2 disk image

- Tables calculations that crashed and made unreadable images.

### - RAW (sector by sector) disk image

- Getting tracks when writing raw image.
- Returned track properties in raw ISO images.

### - Reiser 3 filesystem

- Volume label decoding.

### - SCSI response decoders

- Descriptor sense decoding.
- Skip invalid EVPD page 80h if it contains non-ASCII characters.

### - UNICOS filesystem

- Guard against reading beyond partition end when identifying.

### - Universal Disk Format filesystem

- Regression in volume identification.

### - VirtualBox disk image

- Working with disk images bigger than 4GiB.

### - VirtualPC disk image

- Reading disk images bigger than 4GiB.
- Reading dynamic images.

### - Xbox FAT filesystem

- Exchange access and creation timestamps.

## Changes

- Add command line to pause before exiting.
- Clarify anonymouslity of stats sharing.
- Consider 0 to be "current default timeout", otherwise some device commands / operating system combinations fail.
- Create .xattrs folder only in root path of extracted volume.
- Detect all unknown non-removable media as hard disk drives.
- Detect USB flash drives that identify themselves as CD readers but are in reality just block devices.
- Disable calculation of disc entropy on multisession discs.
- Disable dumping with multisession except in AaruFormat and CDRWin formats until 6.0.
- Disable force unit access in SCSI devices during media detection.
- Do not allow converting multisession images to formats that don't support multisession.
- Do not pre-calculate pregaps when dumping on a Plextor as some older models contains firmware bugs that crash the bus.
- Do not write to subchannel log when there's none.
- Ensure first-time setup is invoked even when another command is requested.
- Fix calculating track entropy.
- Fix extents creation from a list of extents to prevent overlapping extents to be added.
- Guard several filesystems against crashes when identifying on a data buffer smaller than needed.
- In image information, only show indexes if there's any index to show.
- Move IRC to Libera.
- Reduce seek times to 100 when scanning MMC/SD cards.
- Rename *image analyze* command to *filesystem info*.
- Use ATA Pass Through Direct API in Windows.
- Use same codepath for calculating optical media tag sidecar fields dumping or from image.
- Use SCSI reader detection of maximum supporter blocks to read at once when scanning non-CD media.

# [5.2.0.3330] - 2020-12-03

## Added

### - Aaru Image Format

- Enable checksums by default when writing.

### - Alcohol 120% disc image

- Support writing PhotoCD.

### - cdrdao disc image

- Support writing PhotoCD.

### - CDRWin cuesheet disc image

- Support writing PhotoCD.

### - CloneCD disc image

- Support writing PhotoCD.

### - Device report

- Check DVD-RAM if the drive claims to be able to read any DVD based format.
- Use features to see MMC drives read capabilities.

### - ISO9660 filesystem

- Support a block size different from 2048 bytes.

### - Media detection

- Handle calculating blank sectors when environment does not support MEDIUM SCAN command (consider all written and trim
  later).

### - Media information

- Add detection of 44Mb Bernoulli Box II disks.
- Add detection of 150Mb Bernoulli Box II disks.
- Add detection of ECMA-322 / ISO/IEC 22092 1024bps magneto-optical disks.
- Add detection of ISO/IEC 10089 1024bps magneto-optical disks.
- Add detection of ISO/IEC 14517 512bps and 1024bps magneto-optical disks.
- Add detection of ISO/IEC 15286 2048bps and 1024bps media disks.
- Add detection of SyQuest SQ400 disks.

## Fixed

### - Aaru Image Format

- Fix reporting track flags and ISRCs on non-CD media.
- Fix resuming subchannel and other CD structures.
- Fix when writing subchannel that doesn't belong to any track.
- Load more structures when resuming.
- Remove check for track crossing when writing.

### - AaruRemote

- Catch when host is already an IP address.
- Cover closing remote connection when socket is disposed.
- Remove trailing slash on remote device command.

### - AppleSingle filter

- Do not try to open non-existing file.

### - BlindWrite 4 disc image

- Fix images that contain sectors 150 sectors of first track pregap.
- Fix off by one track ends.
- Fix track file offsets in BlindWrite 4 disc images.
- If any track has subchannel, the subchannel sidecar file contains them for all tracks.

### - BlindWrite 5/6 disc image

- Add sessions.
- Fix cross track detection.
- Fix disc size calculation.
- Fix length of tracks.
- Fix negative index.
- Fix setting track session.

### - cdrdao disc image

- Prevent empty ISRC from being added.

### - CDRWin cuesheet disc image

- Prevent empty ISRC from being added.

### - CloneCD disc image

- Fix indexes.

### - DiscJuggler disc image

- Do not try to read descriptors if there are none.
- Fix cross track detection.

### - Dumping

- Add classifying rw full off 0xFF as being empty
- Check MMC drive profile when dumping.
- Consider RW subchannels as ok if some are all 0s and some are all 1s.
- Consider the last sector of all the tracks on a DVD or Blu-ray as the last block on disc even if drive tells
  otherwise.
- Continue printing SCSI sense buffer in error log even if we have an operating system error.
- Disable FUA to fix reading from old SCSI disks.
- Do not generate subchannels if aborted.
- Do not recalculate logical track size when DVD drive returns a negative start.
- Do not try to find SCSI read command if the medium is not written.
- Ensure only unique bad blocks are saved in resume file.
- Fix decoding of last digit of MCN subcode.
- Fix detecting XGD3.
- Fix log message when trimming found a blank block.
- Fix MEDIUM SCAN SCSI command.
- Fix retrieving CD drive offsets from database when model or manufacturer contains a slash.
- Get back tracks, indexes, MCN and ISRCs from resumed file.
- Guard against some firmware bugs when getting DVD/BD track number and length.
- Handle calculating blank sectors when environment does not support MEDIUM SCAN command (consider all written and trim
  later).
- Hardcode read command and blocks to read if we cannot calculate them for magneto-opticals.
- If device returns "corrected error", consider it as a good read.
- Use image capabilities when dumping CDs.

### - FAT filesystem

- Fix reading volume name from incorrect implementations that fill it with NULs.

### - ISO9660 filesystem

- Fix extended attributes.
- Reject processing a path table that doesn't start with the root directory.

### - MacBinary filter

- Do not try to open non-existing file.

### - Media detection

- Do not decode invalid ATIP data.
- Fix detection of CD-i Ready discs when negative offset and drive cannot read negative sectors.
- Fix detection of dual layer DVDs.
- Fix detection of hidden data track mode when drive returns it scrambled.
- Fix detection of version 3 and upper DVD-RW and DVD-RW DL.
- Fix negative offset calculating when detecting scrambled CD-i Ready.

### - XZ filter

- Fix crashing when file is too small.

### - RAW (sector by sector) disk image

- Fix capabilities.

## Changes

- Add new issue templates.
- Add support for dumping CDs to images that only support cooked user data.
- Allow to dump the video partition of XGD discs when forced is enable.
- Allow user to choose maximum number of block to read at once when dumping media.
- Change how pregap starting with 0 is calculated dumping versus converting.
- Change method of reading subchannels in Plextor drives.
- Continue trying filters when one raises an exception.
- Do not dump multi-session CDs in Plextor drives connected to a USB bridge until it is fixed.
- If there is an OS error only print the sense buffer if it contains data.
- Mark FreeBSD code as obsolete. Pending removal.
- Reverse used SCSI READ command, as some USB devices claim to support a later one but don't properly.
- Scan blank blocks in magneto-optical disks before dumping, and do not treat them as errors.
- Use track 1's first sector to check readability of CompactDisc media.

# [5.1.0.3214] - 2020-07-25

## Added

### - Aaru Image Format

- Save Compact Disc track indexes in.
- Support reading mode2 subheaders.
- Support writing multi-session DVD/Blu-ray in Aaru Image Format and CDRWin.

### - BlindWrite 4 disc image

- Add reading subchannels.

### - CDRWin cuesheet disc image

- Support Redump GD-ROM variant.
- Support writing multi-session DVD/Blu-ray in Aaru Image Format and CDRWin.
- Write proper Lead-Out entry on CDRWin images.

### - Device report

- Add MediaTek command F1h subcommand 06h to device report.
- Add test for reading Lead-Out using a trap disc.
- Support creating device reports of MiniDisc Data drives.

### - Devices

- Add ATA commands for lock, unlock and eject.
- Add READ TRACK INFORMATION command from SCSI MMC.

### - Dumping

- Add dumping MD DATA discs.
- Add floptical detection.
- Add list of files for media dump command.
- Add option to eject media after a dump completes.
- Add option to fix subchannel position.
- Add option to fix subchannels.
- Add option to retry bad subchannel sectors.
- Add option to use list of output files when dumping media.
- Detect disc type when dumping non-CD MMC devices.
- Dump sessions and tracks on non-CD optical discs.
- Enable accessing generic SCSI node in Linux.
- Read SD/MMC devices one block at a time, as READ MULTIPLE is timing out, pending investigation.
- Report and stop dump if pregaps cannot be preserved, unless forced.
- Save error log on dump.
- Save indexes on dump.
- Support dumping CD-i Ready when drive returns data sectors as audio.
- Use subchannel, if available, to set ISRC.
- Use subchannel, if available, to set MCN.
- Write subchannel log when dumping Compact Disc media.

### - Image analysis

- Print track indexes in image info.

### - Image conversion

- Add option to fix subchannels on image conversion.
- Add option to generate subchannels.

### - ISO9660 filesystem

- Add interpretation of timezone offsets.
- Check if PVD points to the real root directory, if not check path table, if neither do not mount.
- Expose MODE2 subheaders as extended attributes.

### - Media image formats

- Add generation of RAW CD sectors from images that do only contains them cooked.

### - Media information

- Add detection of CD32 and CDTV discs.
- Add detection of China Video Disc.
- Add detection of HiFD floppies.
- Add detection of Neo Geo CD discs.
- Add detection of PhotoCD.
- Add detection of Sony PlayStation Compact Disc.
- Add detection of VideoCD and Super Video CD.
- Add support for MD DATA drives.
- Calculate all pregaps in media info.
- Detect CD-i Ready when the drive returns data scrambled.
- Implement detection of CD+G, CD+EG and CD+MIDI.
- Show the reasons while a media type has been chosen on detection.

### - Media types

- Add China Video Disc media type.

### - Metadata sidecar

- Add media catalogue number, track isrc, flag and indexes.

## Fixed

### - Aaru Image Format

- Clarify error message in case of corrupted prefix/suffix data.
- Ensure FLAC buffer is finished correctly.
- Fix marking CD track flags and ISRCs as present.
- Fix setting indexes from track start and pregap.
- Sectors with no entry in the DDTs to be considered not dumped.

### - Acorn Advanced Disc Filing System

- Fix identification of some variants.

### - Alcohol 120% disc image

- Fix message about incorrect images showing with correct images.
- Fix saving proper pregap, length and offset.
- Fix writing multi-session images.
- Write extra field in Alcohol for tracks that don't have it (POINT>=A0h).

### - BlindWrite 4 disc image

- Fixed track offsets and pregaps in BlindWrite 4 images.

### - BlindWrite 5/6 disc image

- Fix identifying BlindWrite 5 vs 6.
- Fix images that contain a non existent data file.
- Fix multi-session images.
- Fix reading ATIP.
- Fix reading subchannels.

### - cdrdao disc image

- Fix writing indexes.

### - CDRWin cuesheet disc image

- Fix reading images that do not have track mode in all caps.
- Fix reading multi-session images.
- Fix writing indexes.

### - CloneCD disc image

- Fix reading multi-session images.
- Fix subchannels.
- Fix track solving.
- Fix writing multi-session images.
- Fix writing pregap mode.

### - Database

- Ensure not adding duplicate seen devices to database.

### - Device report

- Correctly handle report of pregap and Lead-in readability.
- On device report try only a few sectors from track 1 pregap.

### - Devices

- Add SCSI MEDIUM SCAN command.
- Do not show information about CD offsets in device info when device is not an MMC class device. Fixes #357
- Fix getting serial from USB or FireWire.

### - DiscJuggler disc image

- Fix incorrect mode2 handling.
- Fix indexes and track starts.
- Fix partition calculations.
- Fix session sequence in tracks.

### - Dumping

- Do not cross Lead-out in data tracks.
- Do not show speed burst if they have not been set.
- Fix calculating offset using scrambled read as audio when device is in database.
- Fix detecting indexes in track 1.
- Fix dumping when read subchannel is PQ only.
- Fix infinite loop failing to cross Lead-Out dumping CDs.
- Fix infinite loop on some CD track mode changes while dumping.
- Fix not exiting when an image cannot be appended.
- Fix opening SecureDigital / MultiMediaCard devices.
- Fix pregap calculation in track mode changes when pregap ends in 0.
- Fix reading OCR from newer versions of Linux sysfs.
- Fix re-setting track pregap when a read subchannel indicates a different value.
- Fix reversing list of bad blocks only if we're retrying backwards.
- Fix setting track pregaps from subchannel.
- Fix setting track subchannel type to the desired type.
- Handle discs that have pregap ending in LBA 1 instead of ending in LBA 0.
- If block 0 can not be read, try another random block before deciding media cannot be read, for SBC and ATA.
- If track mode can not be guessed, try again after pregap.
- Make pregap calculation faster in some drive/disc combinations.
- On errors when dumping with INSITE floptical drives, always stop, as these drives have a SCSI bus quirk that makes
  them need a reset on modern software stacks after an error has been found.
- Trim as audio when we know it is an audio sector, fixes some firmware bugs in audio pregap after a data track.
- Update the pregap while dumping if found to be bigger than known one.
- Use SCSI MEDIUM SCAN to find the first readable block.

### - FAT filesystem

- Do not try to read EAs from FAT16 directory entry field when it is a FAT32 volume.
- Fix false positive in FAT identification.

### - Image analysis

- Do not calculate pregaps on non-CD optical disc images.

### - Image conversion

- Fix overwriting flags and isrc in all CD writable image formats.

### - ISO9660 filesystem

- Fix files of size 0.
- Fix listing extended attributes for empty files.
- Fix reading directories that span more than a sector when detecting media type.
- Fix swapping location of big-endian path table in debug mode.
- If use path table option is indicated, use it also for the root directory.

### - MAME Compressed Hunks of Data

- Disable support for CHD v5 until it can be fixed properly.
- Fix indexes and pregap.

### - Media information

- Discard PMA without descriptors.
- Display media sizes in international system units.

### - Metadata sidecar

- Disable trying to checksum between sessions, as all images throw an exception here.
- Fix creating sidecar when a track's index 0 is negative.

### - Nero Burning ROM disc image

- Fix off by one error reading.
- Fix reading multi-session images.

### - Statistics

- Fix sending media formats statistics.

## Changes

- Change database name to be more inclusive.
- Move common subchannel code to decoders.
- Optimize speed when reading subchannels.
- Read with subchannel even if not supported by image or not asked by user.
- Send statistics at program end, not start.

# [5.0.1.2884] - 2020-04-23

## Fixed

### - Aaru Image Format

- Fixes data loss on certain Compact Disc audio tracks when dumping in Aaru Format with compression enabled.

# [5.0.0.2879] - 2020-03-15

- First and most importantly, we got a rename. We're now Aaru, part of the Aaru Data Preservation Suite, that
  encompasses Aaru (previously DiscImageChef), Aaru.Server (previously DiscImageChef.Server), aaruformat (previously
  dicformat) and aaruremote.
- This release is dedicated to the loving memory of Facunda "Tata" Suárez Domínguez, R.I.P. 2019/07/24.

## Added

### - Aaru Image Format

- Add ".aif" as a supported extension.
- Add CD Mode 2 sector reconstruction.
- Claunia Subchannel Transform algorithm. Makes subchannel compress 100% faster and 25% better.
- Compress VideoNow discs as data not audio.
- Support for CD-i Ready.
- Support for skipping storing CD prefixes and suffixes that are correct.
- Support writing logically block addressable tapes.
- Update template with block addressable tape types.

### - CDRWin cuesheet disc image

- Save metadata in CDRWin cuesheet.

### - Database

- Add entities for USB vendor and product IDs.
- Add entry for optimal count of sectors for multiple read in devices.
- Added new database system
- Enhance support and tweaks for devices depending on the parameters in the database
- Fill CompactDisc read offsets from AccurateRip list.
- Store and retrieve USB IDs from databases.
- Store device reports in the database instead of XML files
- Store statistics on database
- Submit pending statistics in background.

### - Device report

- Add check for Nintendo discs.
- Add new CompactDisc and Blu-ray variants.
- Add test for inter-session reading in multi-session discs.
- Change device report entry for Lead-in to first track pre-gap and add a new entry for proper Lead-in
- Check if data CDs can be read scrambled by READ CD command.
- Check sector 16 for MMC discs, as 0 is usually empty.
- Clear ATA IDENTIFY DEVICE private fields.
- Clear serial numbers.
- Create new more extensible device report format in JSON.
- Do not allow to be run without administrative privileges.
- Eject SCSI DirectAccess devices if removable.
- Save data when not in debug mode.
- Store not only default, but current and changeable modes in SCSI.
- Store read results in report and database.
- Support iomega REV disks.

### - Dumping

- Add default value for writable image options.
- Add option to not store paths and serial numbers when dumping.
- Add support for CD-i Ready.
- Add support for dumping MemoryStick from USB attached PlayStation Portable with CFW installed.
- Add support for dumping UMD from USB attached PlayStation Portable with CFW installed.
- Allow to abort anywhere
- Change --no-metadata to --metadata and --no-trim to --trim.
- Prevent dumping XGD without administrative privileges.
- Show error message if unsupported dump is tried.
- Show more information when dumping an XGD.
- Support fixing Compact Disc audio tracks offset using scrambled read commands and database.
- Support iomega REV disks.
- Support PD650 discs.

### - Filesystems

- Full read-only implementation of Xbox and Xbox 360 FAT filesystems

### - FAT filesystem

- Full read-only implementation.
- Support for Microsoft FASTFAT long file names.
- Support for OS/2 Extended Attributes.
- Support for OS/2 WorkPlace Shell long file names.
- Support for PCExchange filenames.
- Support for PCExchange Resource Fork.
- Support for Sharp X68000 extended filenames.

### - ISO9660 filesystem

- Full read-only implementation for CD-i filesystem.
- Full read-only implementation for High Sierra Format.
- Full read-only implementation for ISO 9660 (up to level 4).
- Support for AAIP.
- Support for Amiga RRIP.
- Support for Apple Extensions.
- Support for eXtended Architecture (XA).
- Support for Joliet extensions.
- Support for Rock Ridge Interchange Protocol.
- Support for Romeo variant.

### - Media image formats

- Add support for DataPackRat's f2d/d2f disk images.
- Full read/write support for CopyTape tape images.

### - Media information

- Add another value for Mitsubishi Chemical ATIP frame number. (97:34:22)
- Detect 3DO discs.
- Detect Atari Jaguar CD discs.
- Detect audio MiniDisc.
- Detect Bandai Playdia discs.
- Detect Castlewood Orb 2.2Gb.
- Detect CD-i Ready.
- Detect EZFlyer 230MB.
- Detect Fujitsu FM-Towns discs.
- Detect Hasbro VideoNow Color detection.
- Detect Hi-MD formatted 60 minutes MiniDisc.
- Detect Hi-MD formatted 74 minutes MiniDisc.
- Detect iomega REV, REV70 and REV120.
- Detect media types also in ATA.
- Detect NEC PC-Engine discs.
- Detect NEC PC-FX discs.
- Detect Sega CD / Mega CD.
- Detect Sega Dreamcast GD-ROM.
- Detect Sega MilCD discs.
- Detect Sega Saturn CD.
- Detect Sony PlayStation 2 discs (CD and DVD).
- Detect Sony PlayStation 3 discs (DVD and Blu-ray).
- Detect Sony PlayStation 4 Blu-ray discs.
- Detect SparQ carts in SCSI devices.
- Detect SparQ media in ATA drive.
- Detect SyQuest SQ2000 and SQ800.
- Detect SyQuest SQ310.
- Detect TR-4 and TR-5.

### - Media types

- Add Amiga CD32
- Add Amiga CDTV.
- Add another DDS1 SCSI medium type.
- Add Bandai Pippin.
- Add Bandai Playdia
- Add CD-i Ready.
- Add dimensions for Iomega REV.
- Add Fujitsu FM-Towns.
- Add Hasbro VideoNow.
- Add HP codes for DDS.
- Add Nuon
- Add PD650.
- Add SEAGATE code for DDS-2.
- Add Sega MilCD.

### - Metadata sidecar

- List and hash filesystem contents when creating a sidecar.

### - Opera filesystem

- Full read-only implementation.

### - SCSI response decoders

- Add encoder for ATA IDENTIFY (PACKET) DEVICE.
- Add encoder for SCSI INQUIRY.
- Add encoder for SCSI MODE PAGE 2Ah.

## Fixed

### - Aaru Image Format

- Don't initialize LZMA when compression is disabled.
- Ensure all LZMA allocations are freed when closed.
- Fix double negation options
- Fix reading MODE2 sectors with incorrect EDC/ECC correctly.

### - Alcohol 120% disc image

- Fix media size calculation when reading Alcohol images with several pregaps.

### - Apple Hierarchical File System

- Fix interpretation of the Apple boot block.

### - CDRWin cuesheet disc image

- Fix pregap reading in CDRWin format.
- Fix pregap writing in CDRWin format.

### - Checksum

- Optimize SpamSum

### - CPCEMU Disk-File and Extended CPC Disk-File disk image

- Fix images not recognized as such.

### - CP/M File System

- Fix the CPM filesystem detection and file listing

### - Device report

- Allow ASC 28h in streaming device report.
- Eject media once reported.
- Fix SCSI Streaming Command device reporting.
- On streaming device report do not LOAD as the tape is already in loaded state once inserted in the drive, and some old
  drives get confused.
- Retry 50 times as tapes can take long to be ready.

### - Devices

- Allow opening read-only devices on Linux.
- Allows opening some devices in non-administrator mode.
- Close device when finished command execution.
- Correct detection of errors sending ATA commands.
- Correct detection of Plextor features.
- Correct showing EVPD page number.
- Do not search for floppy mode page when mode sense returned no pages.
- Get serial number using MMC GET CONFIGURATION for optical drives.
- In Windows, close the device handle, to prevent an exception being raised.

### - Dreamcast GDI disc image

- Fix reading pregap in GDI images.

### - Dumping

- Check which LOCATE version is supported regardless of the next block on resume.
- Correct device not ready error messages on dumping SCSI.
- Fix Compact Disc type detection
- Fix detecting tape block size when tape reports a lower minimum size.
- Fix printing of sense in SSC dump.
- Fix speed calculation on.
- Handle errors when dumping SSC.
- Handle when SSC drive does not report block size for first block.
- Prevent showing option to dump first pregap on FreeBSD where it crashes the system.
- Save tape files when dumping SSC media.
- Save tape partitions when dumping SSC media.
- Set image's tape mode when dumping SSC.
- Show message indicating that audio MiniDisc cannot be dumped.
- Store MODE responses from SSC dumping in output image.
- Support resume in SSC dumping.
- Try to detect if the Kreon drive has not locked correctly, and try to use cold values if they look as possibly valid.
- Use output plugin when dumpìng SSC.
- When SCSI device is becoming ready, wait more, as tapes can take a long time to become ready.

### - Filesystems

- Fix extracting file from filesystems with subdirectories.
- Fix listing files walking thru subdirectories.
- Stylize output when listing files.

### - IBM Journaled File System

- Fix decoding of volume label.

### - Image analysis

- Fix crash in partitions enumeration.
- Treat tape files as partitions.

### - Image comparison

- Do not compare metadata between two images.

### - Image conversion

- Checking if input tracks is null when converting image.
- Fix showing sector where conversion fails.

### - Image filters

- Fix bzip2 initialization.

### - Image verification

- Fix verify command when image can represent optical media, but doesn't.

### - ISO9660 filesystem

- Do not set ISO identifiers in XML metadata if they are empty.
- Fix reading application identifier from ISO9660.
- Fix trimming of null character and spaces in Joliet volume descriptor.

### - Macintosh File System

- Correct behaviour when path starts with directory separator.
- Fix interpretation of the Apple boot block.

### - Media information

- Fix media type detection from SBC devices.
- Fix support for 128Mb 3.5" magneto optical.

### - Metadata sidecar

- Calculate tape hashes in smaller chunks as tapes can have huge blocks.
- Fix error creating sidecar with DVD's CMI.
- Fix media type sidecar on DVD based console discs.
- Fix setting application identifier for metadata sidecar.
- Fix when USB descriptors are null at sidecar creation after dump.

### - Nero Burning ROM disc image

- Fix offset by 1 that prevented reading the last sector of every track.

### - RAW (sector by sector) disk image

- Do not allow CDs with more than one tracks, or non-mode1 tracks to be written as raw images (.iso).
- Fix dumping CDs in raw image format (.iso).

### - SCSI response decoders

- Protect against null mode pages.

### - SecureDigital devices

- Fix overflow on SecureDigital CSD v2.0 size calculation.

### - VirtualPC disk image

- Conversion optimizations make opening images up to 38 times faster.

## Changes

- Add binary packages for major targets.
- Add mime database file for Linux systems to correctly recognize aaruformat images.
- Add support to use devices remotely with Aaruremote.
- Change command line to a cleaner and more natural system.
- Complete CompactDisc dumping rewrite, allowing fixing audio tracks offset, more correct audio track dumping,
  workarounds firmware bugs from several common drives and gives more preservation-quality dumps.
- Deprecate Mono and .NET Framework.
- Fix null reference exception on verify.
- Fix overflow with small sectors in Apple Partition Map.
- Fix overflow with small sectors in BSD disklabel.
- Fix progress crashing when terminal window changes size.
- Get device information from database when dumping Compact Disc.
- Hide device commands on unsupported platforms.
- Remove RIPEMD160.
- Separate CRC16 IBM and CRC16 CCITT contexts, use cached tables.
- Use .NET Core.

# [4.5.1.1692] - 2018-07-19

## Fixed

### - Alcohol 120% disc image

- Correct writing images of Compact Disc >= 60 min
- Correct writing MODE2 tracks to image
- Correct writing TOC to image
- Generation of multisession images
- Generation of pregaps changing tracks

# [4.5.0.1663] - 2018-06-24

## Added

### - Alcohol 120% disc image

- 010editor template.
- Support for creating images.

### - Apple New Disk Image Format

- Support RLE compressed images.

### - Blindwrite 4 disc image

- 010editor template.
- Information about why this format cannot support writing.

### - Blindwrite 5 disc image

- 010editor template.
- Information about why this format cannot support writing.

### - DART disk image

- Support RLE compressed images.

### - Decoders

- Added Blu-ray DI decoders.
- Support decoding 2048 bytes PFI.

### - Devices

- On Linux try to open in read/write and exclusive mode, if not retry in readonly.
- On Linux use direct SG_IO.
- Workaround some Blu-ray drives not reporting correct size on READ DISC STRUCTURE.

### - DiscJuggler disc image

- Information about why this format cannot support writing.

### - Dumping

- Added support for CD drives that don't return a TOC.
- Added support for CD drives that don't support READ CD command.
- Added support for Compact Disc that don't report tracks.
- Add support for dumping media in any of the now supported writable formats.
- Dump ISRC.
- Dump MCN.
- Fix reading PW subchannels.
- Separate trimming from error retry.
- When dumping CDs in persistent mode, try disabling L-EC check if drive doesn't support TB bit, or doesn't return data
  with TB bit enabled.
- When dumping, print bad sectors to dump log.

### - FAT filesystem

- Add list of known boot sector hashes.
- Support Human68k FAT16 BPB.

### - Filesystems

- Detecting High Performance Optical File System (HPOFS).
- Detecting Microsoft Resilient filesystem (ReFS).
- Detecting PC-FX executable tracks.
- Detecting Xia filesystem.

### - Apple 2IMG disk image

- Support for creating images.

### - Anex86 disk image

- Support for creating images.

### - Apple II interleaved disk image

- Support for creating images.

### - Apple Universal Disk Image Format

- Support for creating images.
- Support RLE compressed images.

### - Apridisk disk image

- Support for creating images.

### - Basic Lisa Utility disk image

- Support for creating images.

### - cdrdao disc image

- Support for creating images.

### - CDRWin cuesheet disc image

- Support for creating images.

### - CisCopy disk image

- Support for creating images.

### - CloneCD disc image

- Support for creating images.

### - Digital Research DISKCOPY disk image

- Support for creating images.

### - DiskCopy 4.2 disk image

- Support for creating images.

### - IBM SaveDskF disk image

- Support for creating images.

### - MaxiDisk disk image

- Support for creating images.

### - NHDr0 disk image

- Support for creating images.

### - Parallels disk image

- Support for creating images.

### - QEMU Copy-On-Write disk image

- Support for creating images.

### - QEMU Copy-On-Write v2 disk image

- Support for creating images.

### - QEMU Enhanced Disk image

- Support for creating images.

### - RAW (sector by sector) disk image

- Added geometry and size for ZIP100 and ZIP250.
- Support 2448 bytes/sector and 2352 bytes/sector CD images.
- Support media tags.

### - Ray Arachelian's disk image

- Support for creating images.

### - RS-IDE disk image

- Support for creating images.

### - T98 Hard Disk Image

- Support for creating images.

### - Virtual98 disk image

- Support for creating images.

### - VirtualBox disk image

- Added image type and flags.
- Support for creating images.

### - VirtualPC disk image

- Support for creating images.

### - VMware disk image

- Support for creating images.

## Fixes

### - Apple DOS filesystem

- Use Apple II character set encoding.

### - Apple ProDOS filesystem

- Use Apple IIc character set encoding.

### - BlindWrite 4 disc image

- Fix incorrect pregap calculation preventing images from showing correct data.

### - CICM metadata

- Can now get dump hardware information from images.

### - cdrdao disc image

- Fix audio track endian.
- Fix when disc catalog number uses whole ASCII and not only numeric digits.

### - CDRWin disc image

- Fix when disc catalog number uses whole ASCII and not only numeric digits.

### - CloneCD disc image

- Fix when disc catalog number uses whole ASCII and not only numeric digits.

### - Checksums

- Correct CD ECC.
- Correct CD EDC.
- Fix CRC16 returning a 32-bit value.
- Fix CRC64 endian.
- Fix Fletcher-16.
- Fix Fletcher-32.

### - Create sidecar

- Add filesystems only to the appropriate partition and track.
- Fix CD first track pregap, TOC and XGD tags.
- Fix diameter setting.
- Fix SCSI MODE SENSE.
- Fix USB descriptors.

### - DART disk image

- Fixed endian.

### - Devices

- Fix sending READ LONG commands to ATA devices.
- Fixed crashing with some rogue SCSI MMC firmwares.

### - Dumping

- Correctly detect CD-i, CD+ and CD-ROM XA.
- Correctly detect Mode 2 Form 1 and Form 2.
- Do not retry when retry passes are zero.
- Do not try to read multisession lead-out/lead-in as they result in errors that are not really there.
- Get correct track flags.
- Retry only the number of times requested.
- Return drive to previous error correction status.
- Send error recovery MODE before retrying sectors.

### - HDCopy disk image

- Fix sector calculation.

### - Image comparison

- Fix when sessions are null.

### - Image verification

- Corrected status printing.

### - ISO9660 filesystem

- Do not try to read past partition if El Torito indicates image goes beyond limits.
- Fix when root directory is outside of device.
- Skip null terminated strings in ISO9660 fields.

### - Lisa filesystem

- Corrected character set encoding.

### - Macintosh filesystem

- Corrected character set encoding.

### - PC-98 Partition Table

- Prevent some FAT BPBs to false positive as PC-98 partition tables.

### - RT-11 filesystem

- Use Radix-50 character set encoding.

### - System V filesystem

- Fix partition bounds.

### - VirtualPC disk image

- Corrected reading non-allocated blocks.

## Changes

- Added command to convert disc images.
- Added command to get information about an image and its contents.
- Added D/CAS-25, D/CAS-85 and D/CAS-103 formats.
- Added IRC notifications for Travis CI.
- Added measured dimensions from an UMD.
- Added media types for NEO GEO CD, PC-FX.
- Added new image format designed to store as much information about media as a drive returns: dicformat.
- Added numeric values to media types.
- Added project to create test filesystems on 16-bit OS/2.
- Added project to create test filesystems on 32-bit OS/2.
- Added project to create test filesystems on DOS.
- Added project to create test filesystems on Mac OS.
- Added size of 640MiB magneto-optical disk.
- Added support for writing disc images.
- Compliant with GDPR.
- Corrected floptical geometry to data according to IRIX.
- Do not assume pointers are 32-bit in several Windows device calls.
- Fixed when statistics settings are null.
- Minimum .NET Framework version is now 4.6.1.
- Sort verbs list.
- Support newest XDG Base Directory Specification for Linux.

# [4.0.1.0] - 2018-01-06

## Fixes

### Apple DOS and ProDOS interleaved disk images

- Fixed interleaving values.

### Apple Nibble disk image

- Fixed detection of DOS vs ProDOS sector order.

### Apple 2IMG disk image

- Fixed deinterleaving of DOS and ProDOS sector order.
- Fixed denibblizing images.

### Apple ProDOS filesystem

- Fixed detection on Apple II disks.

### UCSD Pascal filesystem

- Added support for Apple II variants (two physical sectors per logical sector and little endian fields).

# [4.0.0.0] - 2017-12-25

## Added

### - Advanced Disc Filing System

- Added support for ADFS-S, ADFS-M, ADFS-L, ADFS-D, ADFS-E, ADFS-E+, ADFS-F, ADFS-F+ and ADFS-G.

### - Apple Partition Map

- Added support for decoding Driver Description Map.
- Added support for maps without Driver Description Map.
- Added support for old partition table.

### - Commands

- Added separate application to debug commands sent to devices.
- list-devices: Lists devices that can be used for device dependent commands.
- list-encodings: Lists supported character encodings.

### - Create Sidecar command

- Added support for hashing DiscFerret flux images.
- Added support for hashing KryoFlux STREAM flux images.
- Added support for hashing SuperCardPro flux images.
- Added support for tape dumps where each tape-file is a separate dumped file.
- Calculate checksum of contents not only of image file.
- Consider each optical disc track as a separate partition.
- Store superblock modification time on sidecar.
- Support tracks.
- Use dump drive information from images that support it.

### - Decoders

- Xbox DMI.
- Xbox Security Sectors.

### - Devices

- MMC.
- PCMCIA block devices.
- SCSI Streaming Devices (aka "tapes").
- SecureDigital.

### - Device commands

- Add ATA and SCSI commands support for FreeBSD.
- Add ATA commands support for Windows.
- Add retrieval of USB information on Windows.
- Add SecureDigital/MMC commands support for Windows.

### - Disc images.

- Alcohol 120%.
- Anex86.
- Apple DOS interleaved (.do).
- Apple New Disk Image Format (aka NDIF, aka img, aka DiskCopy 6).
- Apple Nibble (aka NIB).
- Apple ProDOS interleaved (.po).
- Apple Universal Disk Image Format (aka UDIF, aka dmg).
- BlindWrite 4.
- BlindWrite 5.
- CisCopy (aka DC-File or DCF).
- CloneCD.
- CopyQM.
- CPCEMU Disk File.
- CPCEMU Extended Disk File.
- D64.
- D71.
- D81.
- Digital Research's DiskCopy.
- DiscJuggler.
- HD-Copy.
- IBM SaveDskF.
- IMD.
- MAME Compressed Hunks of Data (aka CHD).
- Parallels Hard Disk Image (aka HDD).
- Partclone disk images
- Partimage disk images
- QEMU Copy-On-Write (aka QCOW).
- QEMU Copy-On-Write v2.
- QEMU Enhanced Disk (aka QED).
- Quasi88 (.D77/.D88).
- Ray Arachelian's Disk IMage (.DIM).
- RS-IDE hard disk images.
- Spectrum floppy disk image (.FDI)
- T98.
- VHDX.
- Virtual98.
- VMware.
- X68k .DIM.

### - DiskCopy 4.2 disk image

- Added support for invalid images that use little-endian values.
- Added support for images created by macOS that don't have a format byte set.
- Use resource fork to get DiskCopy version used to create them.

### - Dumping

- Added the ability to resume a partially done dump, even on a separate drive.
- Added the ability to skip dumping the Lead-in.
- Allow creation of a separate subchannel file.
- Create dump log.
- Dumping optical media creates an Alcohol 120% descriptor file.
- Raw dump of DVD with Matshita recorders.
- XGD with Kreon drives.

### - ext2/3/4 filesystem

- Added new superblock fields.
- Added support for devices with sectors bigger than 512 bytes.

### - FAT filesystem

- Added DEC Rainbow's hard-wired BPB.
- Added support for volumes with 256 bytes/sector.
- Added support for ACT Apricot BPB.
- Gets volume label, creation time and modification time from root directory if available.

### - Filesystems

- Apple DOS.
- CP/M.
- Detecting AO-DOS.
- Detecting AtheOS.
- Detecting CD-i.
- Detecting Commodore 1540/1541/1571/1581.
- Detecting cram.
- Detecting Cray UNICOS.
- Detecting dump(8) (Old historic BSD, AIX, UFS and UFS2 types).
- Detecting ECMA-67.
- Detecting exFAT.
- Detecting Extent File System (aka SGI EFS).
- Detecting F2FS.
- Detecting FAT+.
- Detecting fossil.
- Detecting HAMMER.
- Detecting High Sierra Format.
- Detecting HP Logical Interchange Format.
- Detecting IBM JFS.
- Detecting Locus.
- Detecting MicroDOS file system.
- Detecting NILFS2.
- Detecting OS-9 Random Block File (aka RBF).
- Detecting Professional File System (aka PFS).
- Detecting QNX 4.
- Detecting QNX 6.
- Detecting Reiser.
- Detecting Reiser4.
- Detecting RT-11.
- Detecting SmartFileSystem (aka SFS, aka Standard File System).
- Detecting Squash.
- Detecting Universal Disk Format (aka UDF).
- Detecting Veritas.
- Detecting VMware.
- Detecting Xbox.
- Detecting XFS.
- Detecting Zettabyte File System (aka ZFS).
- UCSD Pascal.

### - Filters

- AppleDouble.
- Apple PCExchange.
- AppleSingle.
- BZIP2.
- GZIP.
- LZIP.
- MacBinary.
- XZ.

### - GUID Partition Table

- New type GUIDs.

### - ISO9660 filesystem

- Added detection of AAIP extensions.
- Added detection of Apple extensions.
- Added detection of EFI Platform ID for El Torito.
- Added detection of RRIP extensions.
- Added detection of SUSP extensions.
- Added detection of XA extensions.
- Added detection of ziso extensions.

### - Lisa filesystem

- Full read-only support.

### - Media types

- DDS, DDS-2, DDS-3, DDS-4.
- HiFD.
- IOMEGA Clik! (aka PocketZip).
- IOMEGA JAZ.
- LS-120, LS-240, FD32MB.
- NEC floppies.
- Old DEC hard disks
- SHARP floppies.
- XGD3.

### - Partitions

- Acorn FileCore.
- ACT Apricot.
- BSD disklabels.
- DEC disklabels.
- DragonFly BSD.
- Human68k.
- MINIX subpartitions.
- NEC PC-9800.
- Plan9 partition table.
- Rio Karma.
- SGI Disk Volume Headers.
- UNIX hardwired partition tables.
- UNIX VTOC.
- XENIX partition table.

### - SCSI decoding

- Handling of EVPDs smaller than length field.
- Handling of modes 02h, 04h and 1Ch smaller than expected.
- Prettyfying of mode 0Bh.

### - SmartFileSystem

- Added support for version 2.

### - Statistics

- Added version and operating system statistics.

### - Sun disklabel

- Added bound checks.
- Added support for 16-entries VTOC.
- Added support for pre-VTOC disklabels.
- Corrected structures for 8-entries VTOC.

### - System V filesystem

- Added COHERENT offsets.
- Check for it starting on second cylinder.
- Corrected cluster size calculation.
- Corrected detection between Release 2 and Release 4.
- Corrected Release 2 superblock parameters.
- Enlarged NICFREE for Version 7.

### TeleDisk images

- Added support for Advanced Compression.
- Added support for floppy lead-out.
- Added variable sectors per track support.

## Fixes

### - AmigaDOS filesystem

- Corrected checksum calculation.
- Corrected cluster size calculation.
- Corrected root block location.
- Corrected support for AROS i386 variant that has a PC bootblock before the AmigaDOS bootblock itself.
- Detection on hard disks or with clusters bigger than 1 sector.
- Tested FFS2.

### - Apple Partition Map

- Added bound checks.
- Added support for decoding Driver Description Map.
- Added support for maps without Driver Description Map.
- Added support for old partition table.
- Corrected partition start when map it's not on start of device.
- Corrected support for misaligned maps, like on CDs.
- Cut partitions that span outside the device.

### - cdrdao

- Audio track matching.
- Corrected images that start with comments.
- Prevent reading binary files.

### - CDRWin

- CD-Text detection.
- CD+G data return.
- Fixed composer parsing.
- Prevent reading binary files.

### - CP/M filesystem

- Corrected cluster count calculation.
- Corrected directory location on CP/M-86.
- Corrected sector reading.
- Skip media types that were never used as a CP/M disk.

### - Create Sidecar command

- Corrected creation when path is absolute.

### - Device commands

- Do not send SCSI INQUIRY to non-SCSI paths on Linux.

### - Device reports

- Call ATA READ LONG last, as it confuses some drives.
- Try SCSI READ LONG (10) until max block size (65535).

### - DiskCopy 4.2

- Corrected track order for Lisa and Macintosh Twiggy.

### - Dreamcast GDI images

- Prevent reading binary files.

### - Dumping

- Calculation of streaming device dumping speed.
- Corrected dumping CD-R and CD-RW.
- Optical media with 2048 bytes/sector now get ".iso" file extension.
- Retry when SCSI devices return reset status.
- Streaming Devices now store block size changes in metadata sidecar.
- Wait for SCSI devices to exit ASC 28h (MEDIUM CHANGE) status.

### - ext2/3/4 filesystem

- Use os type as XML system identifier.

### - FAT filesystem

- Behaviour with some non-compliant media descriptors.
- Corrected 5.25" MD1DD detection.
- Corrected boot code detection.
- Corrected misaligned volumes on optical media.
- Rewritten to better detect Atari, MSX, *-DOS and ANDOS variants.
- Use OEM name as XML system identifier.

### - Guid Partition Table

- Added bound checks.
- Corrected misaligned tables on optical media.
- Corrected when table is smaller than one sector.

### - HFS filesystem

- Corrected detection of a PowerPC only bootable volume (no boot sector).
- Corrected misaligned volumes on optical media.
- Corrected volume serial number case.

### - HFS+ filesystem

- Corrected misaligned volumes on optical media.
- Corrected misalignment of fields in Volume Header.
- Use last mount version as XML system identifier.

### - HPFS filesystem

- Corrected cluster size.
- Detect boot code.
- Show NT flags.
- Use OEM name as XML system identifier.

### - ISO9660 filesystem

- Complete rewrite.
- Check that date fields start with a number.

### - Master Boot Record partitioning scheme

- Check real presence of a GPT.
- Corrected infinite looping on extended partitions.
- Remove disklabels support.
- Support misaligned MBRs on optical media.
- Support NEC extensions.
- Support OnTrack extensions.

### - MINIX filesystem

- Added support for v1 and v2 created on MINIX 3.
- Corrected misaligned volumes on optical media.

### - Nero Burning ROM

- Corrected track handling.
- Corrected typo on parsing v2 images.
- Disc types.
- Do not identify positively if footer version is unknown.
- Lead-In handling.
- Mode2 RAW sectors.
- Session count.

### - NeXT partition table

- Added missing fields.
- Corrected offsets.
- Cut partitions that span outside the device.

### - ODS filesystem

- Corrected cluster size calculation.
- Corrected misaligned volumes on optical media.

### - ProDOS filesystem

- Corrected cluster size calculation.
- Corrected misaligned volumes on optical media.
- Volume size.

### - Rigid Disk Block partition scheme

- Corrected AMIX mappings.

### - SCSI decoding

- Handling of EVPDs smaller than length field.
- Handling of modes 02h, 04h and 1Ch smaller than expected.
- Prevented overflow on MMC FEATURES decoding.
- Prevented overflow on SCSI MODE PAGE decoding.

### - SmartFileSystem

- Added support for version 2.

### - Sun disklabel

- Added bound checks.
- Corrected structures for 8-entries VTOC.

### - System V filesystem

- Check for it starting on second cylinder.
- Corrected cluster size calculation.
- Corrected detection between Release 2 and Release 4.
- Corrected Release 2 superblock parameters.
- Enlarged NICFREE for Version 7.

### - UFS filesystem

- Corrected superblock locations.
- Move superblock to a single structure and marshal it, corrects detection of several variants.

## Changes

- Added a public changelog.
- Added a side application to create device reports under Linux without a .NET environment.
- Added operating system version statistics.
- Added partitioning scheme name to partition structures.
- Added several internal tests to prevent regression on changes.
- Added support for different character encodings.
- Added support for filters.
- Added support for nested partitioning schemes.
- Added support for propagating disk geometry, needed by PC-98 partitions and old MBRs.
- Better support for decoding multibyte encodings from C, Pascal and space-padded strings.
- Changed handling of compressed files, using temporary files and caching.
- Corrected casting on big-endian marshalling that was failing on some .NET Framework versions.
- Corrected filter list reuse.
- Disabled EDC check on CDs because it is not working (TODO).
- Filesystems now have access to full partition structure.
- Filters no longer return their own extension when requested for filename.
- Moved Claunia.RsrcFork to NuGet.
- Priam tags.
- Support drive firmware inside disc images.
- Support subchannel with only Q channel.

# [3.0.0.0] - 2016-07-19

## Added

### - Commands

- benchmark: Tests speed for checksum algorithms.
- create-sidecar: Creates an XML sidecar with metadata.
- decode: Decodes and prints a disk tag present on the image.
- device-info: Prints device information.
- dump-media: Dumps media to a disk image.
- entropy: Calculates disk entropy.
- media-info: Prints media information.
- scan-media: Scans media for errors.

### - Checksums

- Adler-32
- SpamSum

### - Devices

- ATA on Linux.
- ATA on Windows (untested).
- FireWire on Linux.
- SCSI on Linux.
- SCSI on Windows (untested).
- USB on Linux.

### - Disc images

- Apple 2IMG.
- CDRDAO.
- Dreamcast GDI.
- VirtualPC.

### - Fast File System (FFS)

- Atari UNIX variant.

### - Filesystems

- Acorn ADFS.
- AmigaDOS.
- Apple File System, aka APFS.
- Apple ProDOS.
- btrfs.
- Nintendo Gamecube.
- Nintendo Wii.

### - Partitions

- Amiga Rigid Disk Block (aka RDB).
- Atari.
- Sun.
- (U)EFI GPT.

## Changes

### - PrintHex command

- Allow to print several sectors.

## Fixes

### - Be filesystem

- Endianness.
- Support for Be CDs.

### - CDRWin disk image

- Behaviour on .NET Framework.
- Detection of CD-ROM XA.
- Flags.
- Partition calculations.

### - Fast File System (FFS)

- False positives with 7th Edition.

### - ISO9660

- Dreamcast IP.BIN decoding.
- Sega CD IP.BIN decoding.

### - System V Filesystem

- Big endian support

# [2.20] - 2014-08-28

## Added

### - Checksums

- Reed Solomon.

## Fixes

### - Apple Partition Map

- Disks with 2048 bytes/sector but a 512 bytes/sector map.

### - HFS

- Disks with 2048 bytes/sector but a 512 bytes/sector filesystem.

# [2.10] - 2014-08-25

## Added

### - Checksums

- CD EDC and ECC.
- CRC16.

### - Commands

- Verify: Verifies disk image contents, if supported.

### - Disc images

- Nero Burning ROM.

# [2.0] - 2014-07-03

## Added

### - Commands

- analyze: Gives information about disk image contents as well as detecting partitions and filesystems.
- checksum: Generates CRC32, CRC64, RIPEMD160, MD5, SHA1, SHA256, SHA384 and SHA512 checksums of disk image contents.
- compare: Compares two media images.
- printhex: Prints a hexadecimal output of a sector.

### - Disc images

- RAW (sector by sector).

### - Media types

- BD-R.
- BD-RE XL.
- FDFORMAT.

## Fixes

### - FAT filesystem

- Workaround FAT12 without BIOS Parameter Block.

### - MBR partitions

- Do not search for them on disks with less than 512 bytes/sector.

### - ODS-11 filesystem

- Do not search for them on disks with less than 512 bytes/sector.

# [1.10] - 2014-04-21

## Added

### - Disc images

- Sydex TeleDisk.

# [1.0] - 2014-04-17

## Added

### - Filesystems

- Detecting BeFS.
- Detecting ext.
- Detecting ext2.
- Detecting ext3.
- Detecting ext4.
- Detecting FAT12.
- Detecting FAT16.
- Detecting FAT32.
- Detecting FFS.
- Detecting HFS+.
- Detecting HFS.
- Detecting HPFS.
- Detecting ISO9660.
- Detecting LisaFS.
- Detecting MFS.
- Detecting MinixFS.
- Detecting NTFS.
- Detecting ODS-11.
- Detecting Opera.
- Detecting PCEngine.
- Detecting SolarFS.
- Detecting System V.
- Detecting UFS.
- Detecting UFS2.
- Detecting UnixWare boot.

### - Disc images

- Apple DiskCopy 4.2.
- CDRWin.

### - Partitions

- Apple Partition Map (aka APM).
- Master Boot Record (aka MBR).
- NeXT disklabels.

[6.0.0-beta.4]: https://github.com/aaru-dps/Aaru/releases/tag/v6.0.0-beta.4

[6.0.0-beta.3]: https://github.com/aaru-dps/Aaru/releases/tag/v6.0.0-beta.3

[6.0.0-beta.2]: https://github.com/aaru-dps/Aaru/releases/tag/v6.0.0-beta.2

[6.0.0-beta.1]: https://github.com/aaru-dps/Aaru/releases/tag/v6.0.0-beta.1

[6.0.0-alpha.19]: https://github.com/aaru-dps/Aaru/releases/tag/v6.0.0-alpha.19

[6.0.0-alpha.18]: https://github.com/aaru-dps/Aaru/releases/tag/v6.0.0-alpha.18

[6.0.0-alpha.17]: https://github.com/aaru-dps/Aaru/releases/tag/v6.0.0-alpha.17

[6.0.0-alpha.16]: https://github.com/aaru-dps/Aaru/releases/tag/v6.0.0-alpha.16

[6.0.0-alpha.15.1]: https://github.com/aaru-dps/Aaru/releases/tag/v6.0.0-alpha.15.1

[6.0.0-alpha.15]: https://github.com/aaru-dps/Aaru/releases/tag/v6.0.0-alpha.15

[6.0.0-alpha.14]: https://github.com/aaru-dps/Aaru/releases/tag/v6.0.0-alpha.14

[6.0.0-alpha.13]: https://github.com/aaru-dps/Aaru/releases/tag/v6.0.0-alpha.13

[6.0.0-alpha.12]: https://github.com/aaru-dps/Aaru/releases/tag/v6.0.0-alpha.12

[6.0.0-alpha.11]: https://github.com/aaru-dps/Aaru/releases/tag/v6.0.0-alpha.11

[5.4.1]: https://github.com/aaru-dps/Aaru/releases/tag/v5.4.1

[5.4]: https://github.com/aaru-dps/Aaru/releases/tag/v5.4

[6.0.0-alpha10]: https://github.com/aaru-dps/Aaru/releases/tag/v6.0.0-alpha10

[6.0.0-alpha9]: https://github.com/aaru-dps/Aaru/releases/tag/v6.0.0-alpha9

[5.3.2]: https://github.com/aaru-dps/Aaru/releases/tag/v5.3.2

[5.3.1]: https://github.com/aaru-dps/Aaru/releases/tag/v5.3.1

[5.3.0]: https://github.com/aaru-dps/Aaru/releases/tag/v5.3.0

[5.2.0.3330]: https://github.com/aaru-dps/Aaru/releases/tag/v5.2.0.3330

[5.1.0.3214]: https://github.com/aaru-dps/Aaru/releases/tag/v5.1.0.3214

[5.0.1.2884]: https://github.com/aaru-dps/Aaru/releases/tag/v5.0.1.2884

[5.0.0.2879]: https://github.com/aaru-dps/Aaru/releases/tag/v5.0.0.2879

[4.5.1.1692]: https://github.com/aaru-dps/Aaru/releases/tag/v4.5.1.1692

[4.5.0.1663]: https://github.com/aaru-dps/Aaru/releases/tag/v4.5.0.1663

[4.0.1.0]: https://github.com/aaru-dps/Aaru/releases/tag/v4.0.1.0

[4.0.0.0]: https://github.com/aaru-dps/Aaru/releases/tag/v4.0.0.0

[3.0.0.0]: https://github.com/aaru-dps/Aaru/releases/tag/v3.0.0.0

[2.20]: https://github.com/aaru-dps/Aaru/releases/tag/v2.2

[2.10]: https://github.com/aaru-dps/Aaru/releases/tag/v2.1

[2.0]: https://github.com/aaru-dps/Aaru/releases/tag/v2.0
