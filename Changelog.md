# [6.0.0] - 2026-12-24

## Highlights

- **AaruFormat 2.** A new image format version, written and read through libaaruformat, storing flux captures, lead-in and lead-out sectors, twin sectors, Data Position Measurement and erasure coding that recovers damaged blocks.
- **Files from over 50 filesystems.** Files can be listed and extracted from more than 50 newly readable filesystems, including NTFS, ext2/3/4, HFS, HFS+, UDF, XFS, btrfs, NetWare and the Amiga, BeOS, QNX, UNIX and OS/2 filesystems. The new `image analyze` command finds the files hit by unreadable sectors.
- **Archives.** Over 20 archive formats are listed and extracted, from ACE, ARC, ARJ, LHA, RAR, Tar and ZIP to Compact Pro, DiskDoubler, StuffIt and Xbox 360 STFS packages, tested against the original archivers.
- **New dumping hardware and media.** OmniDrive units dump CDs, DVDs, Blu-rays, Xbox, GameCube and Wii discs raw. Drives returning scrambled sectors dump CDs raw, HL-DT-ST and Lite-On drives dump DVDs raw, and Retrode and other supported hardware dump game cartridges. PS3, Wii U and HD DVD discs are dumped and decrypted.
- **Smarter, safer dumps.** Retry passes are decided automatically, C2 pointers repair audio, paranoia mode checks every sector, sources can be re-read after dumping and compared with the image, free space is checked before starting, and lost remote connections and crashed MediaTek drives are recovered from.
- **Data Position Measurement.** Where data physically sits on CDs, DVDs and Blu-rays is measured while dumping, stored in the image, drawn, analyzed and compared between images.
- **A new graphical and terminal interface.** A new GUI dumps, scans, inspects and converts media with a metadata editor and DPM viewer. A terminal UI browses images, and the command line shows colors, tables and progress bars.
- **Many new image formats.** CHD laid out as MAME does, AFF, AFF4, EWF, PowerISO, UltraISO, MagicISO, CSO/ZSO, Redumper and flux formats are read. Alcohol 120%, CloneCD and CDRWin write multisession and hidden track images, and the virtual disks Aaru writes open in QEMU and VirtualBox.

## Upgrade notes

- Aaru requires .NET 10. FreeBSD support has been removed; use `aaruremote` to dump devices connected to FreeBSD systems.
- AaruFormat images are written as version 2. Version 1 images are still read.
- Aaru requires libaaruformat 1.0.0, Aaru.Checksums.Native 6.0.0 and Aaru.Compression.Native 6.0.0.
- CICM XML metadata sidecars are deprecated in favor of the JSON Aaru Metadata format. XML resume files are replaced automatically by JSON ones.
- `dump` writes AaruFormat with the `.aif` extension when neither a format nor an extension is given. ([#553](https://github.com/aaru-dps/Aaru/issues/553))
- CD, DVD and Blu-ray dumps measure the Data Position Measurement at the end. Use `--dpm false` to skip it.
- When `--retry-passes` is not given, dumps decide the number of retry passes automatically, up to `--max-retry-passes` (32 by default), instead of doing 5. ([#555](https://github.com/aaru-dps/Aaru/issues/555))
- Dumps stop before creating the image when there is not enough free disk space for the worst case, unless `--force` is given. ([#639](https://github.com/aaru-dps/Aaru/issues/639))
- `dump`, `media scan` and `media dpm` play a sound when they finish, unless `--sound false` is given. ([#715](https://github.com/aaru-dps/Aaru/issues/715))
- Dumping the CD Lead-Out is optional, with `--lead-out`, and C2 pointers are only read when the disc has audio tracks.
- Dumps no longer create a log file next to the image; use the global `--logfile` option.
- SpamSum has been removed, with the `--spamsum` option of `image checksum`, the `--enable-spamsum` option of `create-sidecar` and the `spamsum` option of AaruFormat. Sidecars containing it can still be read. ([#649](https://github.com/aaru-dps/Aaru/issues/649))
- Crash reports are sent to the developers only after asking for consent. ([#949](https://github.com/aaru-dps/Aaru/issues/949))
- When an empty or valid `aaru.json` or `aaru.settings.json` exists next to the executable, Aaru keeps its settings, databases, reports and statistics in the executable folder. ([#246](https://github.com/aaru-dps/Aaru/issues/246))
- Empty or relative `XDG_CONFIG_HOME` and `XDG_DATA_HOME` are taken as unset. Settings and databases that landed in the home directory because of them are no longer found there.
- The FFS filesystem is now named UFS.
- The MiniDisc media tags `MiniDiscD5` and `MiniDiscDTOC` are now `MiniDiscDefectList` and `MiniDiscPTOC`, keeping their values, and the DPM media tag type has been removed.
- Optical disc tracks are named the same way in every image format: "Optical disc track" scheme, "Track N." name, no description and the track type. ([#876](https://github.com/aaru-dps/Aaru/issues/876))
- Alcohol 120% images no longer declare they can store the Media Catalogue Number, as the format has no place for it.
- Extracting files from volumes of the same filesystem type sharing a name, such as the sessions of a multisession disc, adds a number to the directory of every volume after the first. ([#730](https://github.com/aaru-dps/Aaru/issues/730))
- Global options are accepted in any position of the command line.

## AaruFormat

- **New:** AaruFormat version 2, written and read through libaaruformat, with multi-level deduplication tables, LZMA and Zstandard compression, and erasure coding recovering damaged blocks.
- **New:** CD MODE 2 subheaders can be read and written as a sector tag.
- **New:** Data Position Measurement block, verified by its CRC and recoverable with erasure coding.
- **New:** Flux captures.
- **New:** Lead-in (negative) and lead-out (overflow) sectors, stored in the format of the adjacent track.
- **New:** PFI of UMDs is taken from the `.pfi.bin` sidecar next to the image when the image has none.
- **New:** Twin sectors: several physical sectors answering to the same address, as on copy protected floppies with duplicated sector IDs or CDs with the same MSF mastered twice, each with its own data, prefix, suffix, subchannel and tags.
- **New:** UTF-8 file names on Windows.
- **Fixed:** Converting and dumping lost the metadata given to the image, storing its own. ([#270](https://github.com/aaru-dps/Aaru/issues/270))

## Archives

- **New:** ACE, AMG, Ar, ARC (including ARC 7 "Trimmed" entries), ARJ and ARJZ, Cpio, HA, LHA, LARC and PMARC, PAK, RAR, Tar (including V7 headers), ZIP (with extended attributes and Deflate64, Implode, Reduce, Shrink, PPMd, WavPack and JPEG methods) and ZOO archives are listed and extracted.
- **New:** Compact Pro, DiskDoubler, StuffIt, StuffIt 5 and StuffIt X archives are listed and extracted.
- **New:** Expert Witness Compression Format (EWF) archives, Symbian installation files (SIS and SISX) and Xbox 360 Secure Transacted File System (STFS) packages are listed and extracted.

## Checksums

- **New:** Every checksum uses the native Aaru.Checksums.Native library when the host supports it.
- **New:** SIMD implementations: Adler-32 with SSSE3, CRC32 with ARM instructions and PCLMUL, CRC64 with PCLMUL, and Fletcher-32 with ARM NEON and SSSE3.
- **Changed:** SpamSum has been removed, as it cannot describe more than 192 GiB and hashing bigger media threw an exception. Existing sidecars containing it can still be read. ([#649](https://github.com/aaru-dps/Aaru/issues/649))
- **Fixed:** CD sector ECC and EDC tables could be used by another thread while they were still being built.
- **Fixed:** Checking CD sectors with subchannel reported every valid CD-TEXT pack as wrong, and a correct 2448 byte sector with a correct subchannel as unknown.
- **Fixed:** Hashing read-only files failed, as they were opened for writing.

## Command line

- **New:** `--overwrite` option of `filesystem extract`, extracting into an existing directory. ([#640](https://github.com/aaru-dps/Aaru/issues/640))
- **New:** All output uses colors, tables and progress bars, with humanized media types and the remaining time.
- **New:** Command generating the JSON schema of Aaru Metadata files.
- **New:** `formats`, given an image, lists the formats it can be converted to and what each of them would lose. ([#831](https://github.com/aaru-dps/Aaru/issues/831))
- **New:** Global `--logfile` option saving everything shown to a log file, with full exception details in debug output.
- **New:** `image analyze` command, finding the files affected by errored and undumped sectors in more than 50 filesystems.
- **New:** `image checksum` and `image compare` can use long sectors.
- **New:** `image compare` is specific about the contents of both images, and reports how many sectors differ, could not be read or were only present in the bigger image. ([#541](https://github.com/aaru-dps/Aaru/issues/541))
- **New:** `image verify` can verify only data tracks, shows absolute LBAs, and shows the mode and form of CD sectors in verbose mode.
- **New:** Option to select the volume when listing and extracting files.
- **New:** `write-metadata` command, writing metadata into AaruFormat images.
- **Changed:** Command line errors are shown plainly.
- **Fixed:** A directory with the same name as the output file was not considered as an existing file.
- **Fixed:** A filesystem plugin throwing an exception stopped identifying the rest of filesystems. Now it is skipped and the user is asked to report it.
- **Fixed:** A missing filesystem plugin crashed instead of showing an error. ([#561](https://github.com/aaru-dps/Aaru/issues/561))
- **Fixed:** Headerless CD-Text from images was not processed by `image info`. ([#662](https://github.com/aaru-dps/Aaru/issues/662))
- **Fixed:** `image entropy` returned NaN when a byte value never appeared, and its sector progress used the last sector of the track as maximum.

## Compression

- **New:** Apple KenCode ([#122](https://github.com/aaru-dps/Aaru/issues/122)), Apple LZH ([#121](https://github.com/aaru-dps/Aaru/issues/121)), LZO, LZVN, PKWARE Data Compression Library (Blast), Snappy and XZ algorithms.
- **New:** CisCopy LZW and SIXPACK decompressors.
- **New:** DiskDoubler (ADn, CompactPro, DDn, LZW, Method2 and Stac LZS) compression streams.
- **New:** LZFSE and Zstandard, when the native library is supported by the host.
- **New:** StuffIt (Arsenic, Compress, Huffman, Lzah, Method13, Method14, MW, Rle90 and ShrinkWrap ([#123](https://github.com/aaru-dps/Aaru/issues/123))) and StuffIt X (Blend, Brimstone, Cyanide, Darkhorse, Deflate, English, Iron and X86) compression streams.
- **New:** The native Aaru.Compression.Native library is used for Apple Data Compression, Apple RLE, BZip2, FLAC, LZIP, LZMA, LZVN and Zstandard when the host supports it, with multithreaded LZMA and Zstandard.
- **Changed:** Faster managed BZip2 implementation.

## Conversion

- **New:** AACS decryption, and CSS decryption moved to its own pipeline.
- **New:** Conversion can be aborted.
- **New:** GameCube and Wii pipeline with partition parsing, junk detection, `.bca` sidecars, media tags and metadata, Nintendo DVD descrambling and conversion of the negative sectors of Nintendo discs.
- **New:** Option to bypass PS3, Wii and Wii U decryption.
- **New:** PS3 pipeline with IRD files, disc key derivation, encryption map, SFO title and media tags.
- **New:** Wii U pipeline with TOC parsing, title key extraction, decryption and media tags.
- **Changed:** Converting lists everything the output format would lose before writing it, instead of stopping at the first lost tag, also checking indexes, pregaps, tracks, negative and overflow sectors, DPM, flux, Aaru Metadata and dump hardware.

## Data Position Measurement

- **New:** Analysis of a DPM with the density and sectors per turn of every bin, a summary of every layer, the rotation speed at every calibration, a spiral fitted to every layer and the bands deviating from it beyond the measurement noise.
- **New:** Comparison of two DPMs, resampling them onto a common grid, removing the calibration scale and reporting the regions whose density differs.
- **New:** `dpm` command, measuring the Data Position Measurement of a medium already dumped to an AaruFormat image and adding it to the image, with `--eject`.
- **New:** `image dpm-graph` command, and `image compare` comparing the DPMs of both images with `--dpm-graph`, with selectable graph sizes.
- **New:** Measured while dumping CDs, DVDs and Blu-rays with any number of layers, and Xbox Game Discs with OmniDrive units and unlocked Kreon drives, handling unreadable sectors, speed changes, audio sectors and DVD layer breaks, with calibration falling back to slower speeds.
- **New:** Read and written in AaruFormat and Alcohol 120% images, read from BlindWrite 4 and 5 BWA files, converted between image formats, shown by `image info` and drawn as a graph of data density and rotation speed next to the image.

## Decoders

- **New:** CD+G and CD+EG graphics rendering following IEC 60908, with R-W subchannel de-interleaving, error correction and Q parity checking.
- **New:** CD+MIDI, black and white VideoNow, and VideoNow Color, Jr and XP decoders.
- **New:** CD-Text is parsed into album and track information, with genres, languages and character sets, and shown readably in media info, image info, decode and the GUI.
- **New:** Headers of Apple Widget blocks, and Lisa tags decoded by the type the image reports them as.
- **Fixed:** EVPD page 80h could crash, and the EVPD prettifier formatted strings wrongly.
- **Fixed:** MODE SENSE (10) pages in page 0 format were decoded wrongly, and corrupt MODE SENSE (6) block descriptors were not handled. ([#842](https://github.com/aaru-dps/Aaru/issues/842))
- **Fixed:** PCMCIA CIS null tuples looped forever.
- **Fixed:** PCMCIA level 1 version tuples showed wrong product and additional strings.
- **Fixed:** PFI with parallel track path was not handled, and the layer 0 end was printed wrongly.
- **Fixed:** SCSI SENSE was not decoded if the VALID bit was set. ([#824](https://github.com/aaru-dps/Aaru/issues/824))
- **Fixed:** Sony tags had their next and previous blocks taken from the wrong bytes, giving 0x0007 for the end of the chain.

## Devices

- **New:** Device reports of USB optical drives probe ATAPI IDENTIFY through SCSI/ATA translation.
- **New:** More vendor IDs for MultiMediaCard and SecureDigital devices.
- **New:** On Windows, PCMCIA cards are detected and their CIS read ([#126](https://github.com/aaru-dps/Aaru/issues/126)), and FireWire devices report their GUID, vendor and model ([#125](https://github.com/aaru-dps/Aaru/issues/125)).
- **New:** Remote devices report a lost connection, failing every following command instead of throwing.
- **Changed:** A clear message is shown when a device cannot be opened.
- **Changed:** CD device reports take the lead-out from the TOC as the media size when READ CAPACITY fails.
- **Changed:** Device reports try other commands when one fails, logging them, find the buffer size for raw DVD reading dynamically, and no longer test GD-ROM drives with trap discs.
- **Changed:** Finding read commands probes several blocks instead of only LBA 0.
- **Changed:** MODE SENSE (6) and MODE SENSE (10) avoid oddly sized buffers that some devices do not like.
- **Changed:** On Linux, the SCSI generic device is preferred when available.
- **Changed:** On Windows, ATA devices are accessed with APTD.
- **Fixed:** Adaptec, Plextor and SyQuest vendor commands were built wrongly.
- **Fixed:** ATA: READ SECTORS in LBA48 mode issued a 28-bit read, the physical sector size was zero for large exponents, and several commands did not transfer data.
- **Fixed:** Devices were not closed and their buffers not freed when disposed.
- **Fixed:** GD-ROM: READ FULL TOC retries after the disc swap, and reads past the disc bounds in the high density area.
- **Fixed:** Incorrect MMC features returned by the drive crashed, and BD-R discs were not detected when the drive reported the wrong profile.
- **Fixed:** Kreon SCSI commands were not sent as 10-byte CDBs on Linux.
- **Fixed:** Linux: successful reads were marked as failed, SD/MMC cards were not detected, and MMC command timeouts overflowed.
- **Fixed:** MMC: READ CAPACITY block sizes were parsed wrongly, READ TOC/PMA/ATIP reused a stale allocation length, and the first session Lead-Out was off by 150 sectors.
- **Fixed:** Remote Windows devices could not be opened, as their path was mangled.
- **Fixed:** Remote: headers split across network packets were corrupted, server lengths were not validated, and sockets leaked.
- **Fixed:** SCSI: MODE SELECT(10), READ(16) and READ REVERSE(16) built wrong commands, and READ(16) crashed on every call.
- **Fixed:** SCSI: page 83h parsing, READ LONG detection and allocation lengths wrapping on maximum-size data.
- **Fixed:** SD/MMC: MMC cards were misdetected as SD cards.
- **Fixed:** Windows: device handles and descriptor memory leaked for every device, SD/MMC command data was overwritten, and USB field sizes were wrong on 64-bit systems.

## Dumping

- **New:** `--cd-text` option, to not read CD-TEXT from the lead-in. ([#819](https://github.com/aaru-dps/Aaru/issues/819))
- **New:** `--no-retry-sectors` option, with sectors or ranges that are neither trimmed nor retried, and option to skip retrying the sectors SafeDisc usually damages.
- **New:** `--reread-verify` option, re-reading ATA, SCSI block, SecureDigital, MultiMediaCard, Retrode and CD devices after dumping and listing the sectors that do not match the image. ([#751](https://github.com/aaru-dps/Aaru/issues/751))
- **New:** `--sound` option, playing a ta-da when the dump finishes. ([#715](https://github.com/aaru-dps/Aaru/issues/715))
- **New:** Atari Jaguar CD offset is calculated from the boot header, and the session 2 pregap is dumped.
- **New:** Atari Lynx, Nintendo (NES, Super Nintendo, Nintendo 64, Game Boy, Game Boy Color and Game Boy Advance) and Sega (Master System, Mega Drive, 32X, Pico and Game Gear) cartridges are dumped with Retrode and other supported hardware.
- **New:** C2 error pointer detection and concealed audio convergence repair for secure audio CD reading, with the `--c2-repair` option.
- **New:** CD dumps recover from the firmware crash of MediaTek drives, which answer every command with invalid field in CDB, by cycling the tray.
- **New:** CD-R(W) run-out sectors are handled, with the `--ignore-cdr-runouts` option. ([#620](https://github.com/aaru-dps/Aaru/issues/620))
- **New:** Compact Discs are dumped raw with Plextor's READ CD-DA command, or reading data sectors as audio with READ CD, on drives that return them scrambled, descrambling them, fixing the offset and gathering C2 pointers. ([#100](https://github.com/aaru-dps/Aaru/issues/100))
- **New:** CSS keys are found with a pattern attack.
- **New:** Dumps, media scans and DPM measurements stop gracefully and save their resume file when the connection to the remote is lost. ([#416](https://github.com/aaru-dps/Aaru/issues/416))
- **New:** DVD lead-in and lead-out, the PFI of the second layer of dual layer DVDs, and the pre-recorded information, media identifier, recordable physical information, layer capacity, middle zone start, jump interval size and manual layer jump start of DVD-R DL and DVD-RW DL discs are read.
- **New:** DVDs are read raw with HL-DT-ST and Lite-On drives, showing the dumping speed.
- **New:** Error recovery option, start retrying errors in reverse, and remaining time estimation.
- **New:** Fixing subchannels corrects CD+G, CD+EG and CD+MIDI packs with their Reed-Solomon parity, also when converting and merging images.
- **New:** Free disk space is checked against the worst case of the dump before creating the image. ([#639](https://github.com/aaru-dps/Aaru/issues/639))
- **New:** HD DVD AACS, PS3, PS5 DI and BCA, Wii U and Nintendo GameCube and Wii discs are dumped, with an option to bypass Wii decryption.
- **New:** MiniDisc dumps read every TOC sector in use and send D8h as Sony's drivers do.
- **New:** OmniDrive units dump audio, data tracks, first track pregaps and lead-outs, DVDs, raw Blu-rays, Xbox Game Discs 1, 2 and 3, and GameCube and Wii discs, with hyper and ludicrous speeds.
- **New:** On Linux, mounted filesystems of the device are detected, offering to unmount them before dumping. ([#569](https://github.com/aaru-dps/Aaru/issues/569))
- **New:** Optional Lead-Out dumping with `--lead-out`.
- **New:** Paranoia mode checking the integrity of sectors before writing them to the image, with an option to fix sectors that did not pass the checks.
- **New:** Retry passes are decided automatically from how much data each pass recovers, for sectors, CD subchannels, DVD title keys, the Kreon video partition and C2 convergence of audio sectors, limited by `--max-retry-passes`. ([#555](https://github.com/aaru-dps/Aaru/issues/555))
- **New:** The MHDD log is drawn as an image, and the dump status is drawn as a spiral for most spiral media and as a block map for the rest, continuing from the existing graph when resuming.
- **New:** VideoNow, VideoNow Color and VideoNow XP discs are detected and their offset set. ([#889](https://github.com/aaru-dps/Aaru/issues/889))
- **Changed:** All CD ECC code was reworked and corrects more errors.
- **Changed:** All drive speed settings are clamped to the speed you set.
- **Changed:** Blocks between the failed read probes and the first readable block are marked as bad.
- **Changed:** C2 pointers are only read when the disc has audio tracks.
- **Changed:** DI and BCA are dumped from all Blu-ray derived media types.
- **Changed:** Dumps, media scans, conversions, merges and sidecar creation report the abort reason, and say they were aborted instead of finished.
- **Changed:** Only pregap sectors at track type changes are re-read.
- **Changed:** Retrying and trimming show determinate progress.
- **Changed:** The drive is spun up before retrying errors, as the first retried sector otherwise usually fails.
- **Changed:** The total dump time includes trimming and retrying, for every kind of media.
- **Fixed:** CD-i discs with no tracks in the TOC and an audio lead-out did not get track 1 as data.
- **Fixed:** CD: the ISRC was set on discs without one, BCD subchannel was always detected, retried subchannel used the wrong LBA, and the hidden track start was wrong when resuming.
- **Fixed:** Compact Discs, SecureDigital and MultiMediaCard devices, and Xbox discs in Kreon drives, could not be dumped when their first block was unreadable. ([#427](https://github.com/aaru-dps/Aaru/issues/427))
- **Fixed:** Devices reading one sector at a time could not be dumped, as guessing the transfer length never tried a single sector.
- **Fixed:** Dumping crashed when the output or sidecar image did not support the needed operations.
- **Fixed:** DVD title keys were resumed on discs that are not DVD Video. ([#827](https://github.com/aaru-dps/Aaru/issues/827))
- **Fixed:** Fixing subchannels wiped the R-W subchannel of sectors whose packs have no mode, losing the end of every CD+G graphics burst.
- **Fixed:** ImgBurn logs were always set as the HDD profile.
- **Fixed:** Kreon drives did not handle read errors in the video partition.
- **Fixed:** Resume bookkeeping, skipped block counts and error placeholders were wrong in several ATA, Kreon, SBC, SSC and Xbox Game Disc paths.
- **Fixed:** Scrambled reads with Plextor drives, and trimming or retrying in scrambled mode, did not check sector validity nor fix the offset, as the drive can return errored data reporting no error.
- **Fixed:** Sectors that were attempted and failed were not always recorded as errored in the image.
- **Fixed:** Subchannels were reported unreadable when they were not dumped, and the subchannel log was written to when there was none.
- **Fixed:** The speed was shown as "0x" instead of "MAX" when dumping CDs.
- **Fixed:** Xbox Game Disc protection extent fills were not recorded as errored.

## Extracting files

- **New:** Audio tracks are extracted as WAV files. ([#353](https://github.com/aaru-dps/Aaru/issues/353))
- **New:** CD+G and CD+EG graphics are extracted as .cdg and AVI files. ([#354](https://github.com/aaru-dps/Aaru/issues/354))
- **New:** CD+MIDI data is extracted as Standard MIDI Files. ([#392](https://github.com/aaru-dps/Aaru/issues/392))
- **New:** Symbolic links are created in the host filesystem. ([#756](https://github.com/aaru-dps/Aaru/issues/756))
- **New:** VideoNow, VideoNow Color, Jr and XP discs are extracted as a single AVI file.
- **Fixed:** Sessions of multisession discs sharing a volume name were extracted on top of each other. ([#730](https://github.com/aaru-dps/Aaru/issues/730))
- **Fixed:** Volume names containing '/' or '\' created wrong directories.

## Filesystems

- **New:** AmigaDOS long name volumes (DOS\6 and DOS\7), and DOS type flags decoded as the FastFileSystem does.
- **New:** AmigaOS 4 JXFileSystem, read-only, with extent-stored files, soft links, comments, owners and protection bits.
- **New:** BOFS version 2 volumes.
- **New:** CP/M Excalibur 64 disks, and CP/M tried on 400 and 800 KiB Apple Sony raw images.
- **New:** Files can be read from Acer File System, Extended Acer File System, Acorn ADFS, AmigaDOS, AO-DOS, AtheOS, BeOS (BeFS and old), BFS, btrfs, Coherent, Commodore 1540/1541/1571/1581, Cramfs, DEC Files-11 ODS-2/5 ([#130](https://github.com/aaru-dps/Aaru/issues/130)), DEC RT-11, ECMA-67, EFS, exFAT ([#686](https://github.com/aaru-dps/Aaru/issues/686)), ext, ext2/3/4, F2FS, GDFX/XDVDFS, HFS ([#391](https://github.com/aaru-dps/Aaru/issues/391)), HFS+, HP LIF, HPFS, JFS, Locus, MicroDOS, MINIX, the Nintendo optical filesystem, NILFS2, NTFS, OS-9 RBF, PFS, PlayStation File System, ProDOS, QNX4, QNX6, ReiserFS, Reiser4, SFS, SquashFS, System V, UDF ([#446](https://github.com/aaru-dps/Aaru/issues/446)), UFS, UNIX 7th Edition, Veritas, XENIX, Xia and XFS.
- **New:** HFS+ zlib and LZFSE compressed files, all extended attributes, BSD permissions and Finder information.
- **New:** HPOFS rewritten from the verified on-disk format and fully readable, with WORM volumes, OS/2 extended attributes, codepages including EBCDIC, and real free space.
- **New:** Lisa Office System namespace in LisaFS, showing tools, documents and folders by the names and in the folders the Desktop Manager gives them.
- **New:** MiniDisc File System (MDFS), read-only.
- **New:** NetWare 286 file system (NetWare 2.x), read-only, with hot fix redirections, trustees, and Macintosh names and resource forks.
- **New:** NetWare 386 file system (NetWare 3.x to 5.x), read-only, with hotfix redirections, block suballocation, sparse and compressed files, the DOS, Macintosh, NFS and long name spaces, trustees, Macintosh forks and OS/2 extended attributes.
- **New:** Novell Storage Services, read-only, including 64-bit pools, compressed files, hard and symbolic links, and UNIX authorization model volumes. ([#119](https://github.com/aaru-dps/Aaru/issues/119))
- **New:** SCO DeskTop File System (DTFS), read-only. ([#779](https://github.com/aaru-dps/Aaru/issues/779))
- **New:** SCO High Throughput File System (HTFS) with 32-bit inodes, read-only, with indirect blocks, holes, fast symbolic links, versioned directory entries and hidden intent logs. ([#781](https://github.com/aaru-dps/Aaru/issues/781))
- **New:** UCSD Pascal filesystems in either endianness, with text decoding option, consistency checks and machine type detection.
- **New:** UDF volumes on raw (non-compatible mode) MRW media. ([#284](https://github.com/aaru-dps/Aaru/issues/284))
- **New:** UFS superblock variants of A/UX, 386BSD, RISC/os, Sun, OSF/1, HP-UX and Ultrix are detected.
- **Changed:** FFS is now named UFS.
- **Fixed:** Amstrad CP/M sidedness, second side sector numbers and the system attribute were wrong.
- **Fixed:** COHERENT filesystems with a volume name were not detected. ([#771](https://github.com/aaru-dps/Aaru/issues/771))
- **Fixed:** CP/M crashed when a disk definition did not map every directory sector.
- **Fixed:** CP/M disks with reserved tracks, such as Kaypro II, XtalDOS, Otrona Attaché, Amstrad system disks and Sharp Personal CP/M, were read from the wrong sectors, and disk definitions were not tried properly.
- **Fixed:** CP/M files with a slash in their names could not be opened, files with blank names were listed as a copy of the root directory, and the cluster count was wrong.
- **Fixed:** FAT crashed on BPBs whose reserved area exceeds the volume ([#642](https://github.com/aaru-dps/Aaru/issues/642)), on overflowing cluster numbers and on corrupt long file name entries.
- **Fixed:** LisaFS did not identify ProFile volumes nor images reporting Lisa tags as Profile, Widget or Priam tags, read MDDF fields, file versions and parent IDs from the wrong places, could not find files inside subdirectories, read only the first part of the file map, parsed v3 catalog records into free space, reported catalogs as empty files and failed on files with no blocks.

## Filters

- **New:** BinHex 4.0 and Zstandard compressed files.
- **New:** The resource fork of files is read natively on macOS, and from the AFP_Resource alternate data stream on Windows. ([#156](https://github.com/aaru-dps/Aaru/issues/156), [#157](https://github.com/aaru-dps/Aaru/issues/157))

## Formats

- **New:** A2R, DiscFerret, KryoFlux and SuperCard Pro flux captures, aligned with the index, and HxCStream images.
- **New:** Advanced Forensic Format images written by AFFLIB, read-only, including split directories (AFD) and metadata for raw images (AFM), with zlib, LZMA and zero pages, unreadable sector detection and hash verification.
- **New:** AFF4 disk images, read-only, standard and pre-standard, following maps and symbolic streams, with Snappy, LZ4 and deflate chunks and stream hash verification. ([#759](https://github.com/aaru-dps/Aaru/issues/759))
- **New:** Cartridge dumps are supported by `print`, `convert`, `info`, `entropy`, `checksum`, `compare` and `create sidecar`, with iNES and NES 2.0, `z64` and `n64`, and Mega Drive `smd` and `bin` formats.
- **New:** CisCopy compressed images, with LZW and LZHUF compression.
- **New:** CrunchDisk, D88 old style ([#834](https://github.com/aaru-dps/Aaru/issues/834)), Disk eXPress (DXP), Expert Witness Compression Format (EWF), HyperFlex floppies, partclone v0002 ([#260](https://github.com/aaru-dps/Aaru/issues/260)), Quick Release Sector Transfer (QRST) including PKWARE-compressed V5 images, Software Pirates SNATCH-IT, Sydex CopyQM+ Self-eXtracting Disk (SXD) and The Duplicator images.
- **New:** Flux images can be merged.
- **New:** NDIF, UDIF and DART images compressed with LZH, KenCode and StuffIt, and UDIF images compressed with LZFSE (ULFO) and XZ (ULMO).
- **New:** Raw images with `.dvd` and `.bd` extensions are identified as DVD and Blu-ray, and raw MiniDisc images read their media tag sidecars.
- **New:** XPACK compressed diskette images (.XDI), read-only.
- **Changed:** AppleNIB verifies the address and data field checksums of every Apple GCR sector.
- **Changed:** DiskCopy 4.2 Twiggy sector ordering approximates real media more precisely, with the spare bad block sector track, reading disks with remapped sectors.
- **Changed:** NDIF verifies its CRC ([#88](https://github.com/aaru-dps/Aaru/issues/88)), and Partimage and Partclone verify their CRC32, including the legacy x64 bug ([#89](https://github.com/aaru-dps/Aaru/issues/89), [#90](https://github.com/aaru-dps/Aaru/issues/90)).
- **Changed:** SaveDskF supports LZMW compression. ([#108](https://github.com/aaru-dps/Aaru/issues/108))
- **Fixed:** Apridisk images being written failed when writing the last sector of any track, and writing several sectors at once stored all of them in the place of the first one.
- **Fixed:** BLU and DiskCopy 4.2 reported ProFile, Widget and Priam DataTower tags as Sony tags and dropped them when converting, and DiskCopy 4.2 wrote tags over the header and the data.
- **Fixed:** BLU images being written failed to close, multi-block writes were written over the first block, and Widget images were named as 10 MB ProFiles.
- **Fixed:** Crafted or corrupt images crashed, hung or ran out of memory in Apridisk, AppleNIB, BlindWrite 4, CHD, CopyQM, CPCDSK, DiscJuggler, DiskCopy 4.2, DiskDupe, HDCopy, KryoFlux, SaveDskF, SuperCardPro, TeleDisk and UkvFdi.
- **Fixed:** DART Apple II images failed to open, RayDIM tracks past track 0 were shifted, and DriDiskCopy NEC 2HD images seeked past the end of the file.
- **Fixed:** GDI, DIM and DiscFerret sector tags, sizes and track maps were wrong.
- **Fixed:** IMD returned zero-filled sectors from truncated images as dumped.
- **Fixed:** NDIF segmented images and UDIF chunks were read wrongly.
- **Fixed:** Partimage scanned its bitmap wrongly, Virtual98 accepted any file, and CopyTape dropped the last file without a trailing filemark.
- **Fixed:** Raw images rebuilt sectors with wrong numbering, seeked long sectors wrongly, and showed CD tags as readable for media that is not a CD.
- **Fixed:** RayDIM wrote tracks without the byte per sector that follows them, with the wrong disk type, and for media without a known geometry.

## GUI

- **New:** A new graphical interface, with device and media information, media scanning, dumping with every option, connection to AaruRemote servers, and ImgBurn and MHDD log viewers.
- **New:** Aaru Metadata editor, including the version list of each required operating system, and a window to edit the basic metadata of AaruFormat images.
- **New:** Dark mode with media type icons and logos, icons in menus, buttons and tabs, hotkeys, and a setting to share crash reports.
- **New:** Data Position Measurement tab in the image information, and a DPM viewer with density, deviation, status and rotation speed panels, zoom and pan, tables of layers, bands and calibrations, comparison with another image, and PNG and CSV export.
- **New:** The encoding and namespace of a filesystem can be changed from its context menu, and directories show whether they can be expanded before they are clicked.
- **New:** The sector viewer shows negative sectors and highlights long Blu-ray sectors.

## Image merging

- **New:** `image merge` command, combining two images into a third, choosing every sector from the image that read it, copying the primary's bad blocks from the secondary, and writing a resume sidecar describing the merged image.
- **New:** Images with different sector counts, negative and overflow sectors, twin sectors and dump hardware are merged, with an option to ignore sectors not found.

## ISO9660

- **New:** Acorn ARCHIMEDES extension: RISC OS application names, filetypes, load and execution addresses and attributes, and the RISC OS system area.
- **New:** Amiga Rock Ridge extension: protection bits and comments.
- **New:** Apple extensions: resource forks, Finder information, HFS and ProDOS types, and restored ProDOS filenames.
- **New:** Arbitrary Attribute Interchange Protocol attributes and POSIX ACLs.
- **New:** Full zisofs support.
- **New:** Rock Ridge sparse files and creation time, and detection of Rock Ridge from its extension identifier.
- **New:** Shift-JIS encoded volume identifiers.
- **Changed:** File name lookups use an index per directory. Directories with 100000 files took hours.
- **Changed:** MODE 2 subheaders are taken as present from the tags of the image, not from long sector contents.
- **Fixed:** Discs with a path table bigger than its entries failed. ([#958](https://github.com/aaru-dps/Aaru/issues/958))
- **Fixed:** Entries pointing at themselves or a parent, entries with empty filenames ([#836](https://github.com/aaru-dps/Aaru/issues/836)) and malformed System Use entries looped forever.
- **Fixed:** Filenames that are literally "." or ".;1" were modified. ([#956](https://github.com/aaru-dps/Aaru/issues/956))
- **Fixed:** Files lost their attributes when their record came after their associated file.
- **Fixed:** Files with multiple extents were read wrongly. ([#881](https://github.com/aaru-dps/Aaru/issues/881))
- **Fixed:** Invalid dates, directory records too small to have system areas, and 0-length files declaring an extended attribute they do not have were not handled.
- **Fixed:** Reading a file read all the data before the requested offset.
- **Fixed:** Rock Ridge symbolic links were truncated, file types and relocated directory attributes were wrong, and timestamps were shifted by twice the GMT offset.
- **Fixed:** Rock Ridge was read from the Joliet tree on discs that have both.

## Localization

- **New:** French, German and Japanese translations.
- **Changed:** Spanish translation uses Castilian Spanish.

## Media types and tags

- **New:** Floppy write protection, MiniDisc, PS3, PS5, Wii U and Wii U disc key media tags.
- **New:** Sony HyperStorage media type.

## Metadata

- **New:** JSON Aaru Metadata sidecars, more complete than CICM XML sidecars, which are deprecated.
- **New:** Resume files in JSON, replacing XML resume files automatically.
- **Changed:** Sidecars always store file names without paths.
- **Fixed:** Sidecars of optical disc images without supported filesystems were not created.

## Optical disc images

- **New:** Alcohol 120% list of sectors that could not be read, multisession image writing ([#438](https://github.com/aaru-dps/Aaru/issues/438)) and data files named with a wildcard in the descriptor, such as `*.img`, `*.iso` or `*.bin` ([#859](https://github.com/aaru-dps/Aaru/issues/859)).
- **New:** BlindWrite 5 images whose data file is an ISO with only user data, generating sync, header, EDC and ECC. ([#448](https://github.com/aaru-dps/Aaru/issues/448))
- **New:** CDRWin reads and writes hidden tracks as INDEX 00 of the first track, reads the CD-Text file referenced by CDTEXTFILE and writes CD-Text as TITLE, PERFORMER and SONGWRITER. ([#710](https://github.com/aaru-dps/Aaru/issues/710))
- **New:** CHD v5 ([#106](https://github.com/aaru-dps/Aaru/issues/106)) and compressed CD ([#107](https://github.com/aaru-dps/Aaru/issues/107)) images, laid out, decoded and verified as MAME does, with sessions and track flags.
- **New:** CloneCD reads and writes hidden tracks, writes multisession images and writes CD-i Ready discs, creating TOCs as CloneCD does. ([#606](https://github.com/aaru-dps/Aaru/issues/606))
- **New:** CSO and ZSO compressed ISO images, read-only, identifying UMD, PS2 CD and PS2 DVD media. Contributed by Ricardo Escobar.
- **New:** Easy CD Creator ([#443](https://github.com/aaru-dps/Aaru/issues/443)), MagicISO UIF ([#258](https://github.com/aaru-dps/Aaru/issues/258)), PowerISO and gBurner ([#254](https://github.com/aaru-dps/Aaru/issues/254)), UltraISO ([#255](https://github.com/aaru-dps/Aaru/issues/255)) and WinOnCD ([#599](https://github.com/aaru-dps/Aaru/issues/599)) disc images.
- **New:** ISO images with 2048 bytes per sector return long sectors, and MODE1/2352 images can be converted into ISO.
- **New:** Nero images expose CD-Text, and DAO images their Media Catalogue Number. ([#104](https://github.com/aaru-dps/Aaru/issues/104))
- **New:** Nintendo Wii U compressed disc images (WUX), and Redumper DVD and Blu-ray images.
- **New:** Xbox 360 Secure Virtual Optical Disc images used by Games on Demand, read-only, exposing the game partition with its GDF volume and verifying the SHA-1 hash tree. ([#863](https://github.com/aaru-dps/Aaru/issues/863))
- **Changed:** Alcohol 120% and CloneCD images ignore tracks repeating the number of a previous one, as the drive reads the first one again. ([#478](https://github.com/aaru-dps/Aaru/issues/478), [#488](https://github.com/aaru-dps/Aaru/issues/488))
- **Changed:** Alcohol 120%, BlindWrite 5 and CloneCD images truncate tracks to the data the image holds, ignore tracks without any, and warn when tracks start after the lead-out. ([#479](https://github.com/aaru-dps/Aaru/issues/479), [#482](https://github.com/aaru-dps/Aaru/issues/482), [#494](https://github.com/aaru-dps/Aaru/issues/494))
- **Changed:** CloneCD data tracks marked as audio take their type from their contents, the data past the lead-out extends the last track, and data before a first track starting past the lead-out is not taken as a hidden track. ([#493](https://github.com/aaru-dps/Aaru/issues/493))
- **Changed:** DiscJuggler indexes longer than their track are placed from the start of the track, dropping those past its end. ([#497](https://github.com/aaru-dps/Aaru/issues/497))
- **Fixed:** Alcohol 120% and CloneCD read the pregaps they do not store from the end of the previous track, instead of as not dumped.
- **Fixed:** Alcohol 120% descriptors were written with their signature overwritten by a track extra, writing long sectors crossing tracks failed, and sessions started at index 1 of their first track instead of index 0.
- **Fixed:** Alcohol 120% media tags were not read.
- **Fixed:** CDRDAO parsed INDEX positions wrongly and crashed on a second INDEX in a track.
- **Fixed:** CDRWin returned user data instead of long sectors after the missing pregap of the first track.
- **Fixed:** CloneCD discs starting at a track other than the first started 150 sectors before the disc, and track flags were only returned for some track types.
- **Fixed:** Data files of Alcohol 120%, BlindWrite 5, CDRDAO, CDRWin, CloneCD, GDI and VMware images were looked for in the current directory instead of next to the descriptor or cue sheet.
- **Fixed:** DiscJuggler tracks after the first got wrong sector headers and ECC.
- **Fixed:** Nero images let callers corrupt cached data.

## Packaging

- **New:** Application icon, desktop entry, and Debian and RPM packages, depending on the runtime libraries .NET 10 requires. ([#967](https://github.com/aaru-dps/Aaru/issues/967))
- **New:** The TUI is released as its own `aaru-tui` archive for every platform.

## Partitions

- **New:** AIX minidisks are traversed and enumerated. ([#7](https://github.com/aaru-dps/Aaru/issues/7))
- **New:** MBR decodes IBM Boot Manager, OS/2 LVM and Advanced Active Partition records, and follows the Ontrack Disk Manager 6 Dynamic Drive Overlay and the EZ-Drive relocated MBR.
- **New:** Sony APA partitioning scheme.
- **New:** UniPlus+ UNIX partitions of its Apple Lisa ProFile/Widget, Corvus and Priam drivers.
- **Fixed:** Acorn, DEC and Rio Karma partitions had size and length swapped.
- **Fixed:** Apple partition maps were read past the first sector of floppies whose first sector is smaller than the rest.
- **Fixed:** Apple, GPT, Human68k, MBR, PC-98, RDB and VTOC entries were not validated, and old Apple maps had start and size swapped.
- **Fixed:** Atari, BSD, NeXT, Plan 9, SGI, Sun and Xbox 360 partitions were misplaced or wrapped past 4 GiB.
- **Fixed:** Disk Manager extra entries were read out of order.
- **Fixed:** RDB chains could loop forever.
- **Fixed:** VTOC slices of SCO OpenServer 6 disks were misplaced, as their starts are absolute.
- **Fixed:** XENIX divisions used a wrong base, and were not found on SCO OpenServer 5 disks. ([#782](https://github.com/aaru-dps/Aaru/issues/782), [#783](https://github.com/aaru-dps/Aaru/issues/783))

## Performance

- **Changed:** Directory and path caches in the filesystems.
- **Changed:** Faster checksums, entropy calculation and sidecar creation.
- **Changed:** Faster sector reads in AaruFormat, CDRWin, CloneCD and raw images.

## Settings

- **New:** Portable mode, keeping settings, databases, reports and statistics next to the executable. ([#246](https://github.com/aaru-dps/Aaru/issues/246))
- **New:** Unhandled exceptions are reported to the developers with Sentry, after asking for consent. ([#949](https://github.com/aaru-dps/Aaru/issues/949))
- **Changed:** Database updates time out after 300 seconds.
- **Changed:** The unused Reports and Statistics folders are no longer created.
- **Fixed:** Empty `XDG_CONFIG_HOME` or `XDG_DATA_HOME` put settings and databases directly in the home directory.

## Speed and logs

- **New:** IBG and MHDD logs are resumed when resuming a dump, in every dumper.
- **New:** MHDD logs record the timing of trimming and retrying, and are written while they can still grow.
- **Changed:** Read speeds are measured in wall-clock time over a sliding window, and averages from the time the dump or scan took and the bytes read in this run.
- **Fixed:** ATA scans always took 0 seconds, and SecureDigital and SSC speeds were shown as bytes per second.
- **Fixed:** Failed reads, the first read, the first track pregap and lead-in and lead-out sectors were counted in speeds, averages and logs, and media scans showed a wrong average speed.
- **Fixed:** IBG logs stored a multiple of the peak speed, overcounted row durations, wrote rows with no speed and lost the last samples.
- **Fixed:** Scans crashed printing the results when they failed before reading any sector.

## TUI

- **New:** Terminal user interface browsing images, their filesystems and files, with a hex viewer.

## Virtual disks

- **New:** Parallels images are checked for header version, cluster size and BAT size, and disks of 2 TiB or more are written as WithouFreSpacExt images.
- **New:** QCOW, QCOW2 and QED differencing images read unallocated clusters from their backing file. ([#142](https://github.com/aaru-dps/Aaru/issues/142), [#143](https://github.com/aaru-dps/Aaru/issues/143), [#144](https://github.com/aaru-dps/Aaru/issues/144))
- **New:** QCOW2 images with Zstandard compressed clusters.
- **New:** VDI fixed and version 0 images, refusing versions VirtualBox does not support.
- **New:** VHDX images can be written, dynamic and fixed.
- **New:** VHDX logs are replayed in memory before reading, without modifying the file, and the valid header and region table with the highest sequence number are used.
- **New:** VMware stream optimized images, ESXi VMFSSPARSE and SESPARSE extents, ZERO extents without a file name, and VirtualBox fullDevice and partitionedDevice images whose extents are files.
- **Changed:** Parallels images align the data area to the cluster size and write multi-sector runs a cluster at a time.
- **Changed:** QCOW aligns new data clusters to the cluster size, and VDI aligns its block map and data to 1 MiB, as QEMU and VirtualBox do.
- **Changed:** VDI images cache whole blocks; reading files from filesystems inside them took minutes for a few megabytes.
- **Changed:** VHD checks the dynamic header magic, block size and block allocation table size, and VHDX header version, block size, sector sizes and virtual disk size.
- **Fixed:** Parallels images could not be read by QEMU and VirtualBox, computed and stored the data offset wrongly, kept old data in zeroed sectors and divided by zero on images without cylinders or heads.
- **Fixed:** QCOW empty images were too small to be read, images under 512 bytes could not be opened, and the modification time was not UTC.
- **Fixed:** QCOW2 ignored the all-zeros cluster flag, and its images had no refcounts for their metadata clusters, refcount entries written at wrong offsets, too small tables and no copied flags on L1 and L2 entries. ([#644](https://github.com/aaru-dps/Aaru/issues/644))
- **Fixed:** QED broke on large clusters, headers had wrong backing file name fields, images larger than the tables could address were created, and reserved bits of table offsets were not masked.
- **Fixed:** VDI images could not be opened by VirtualBox, had their version fields swapped and ignored block extra data.
- **Fixed:** VHD and VHDX differencing images never found their parent.
- **Fixed:** VHD data past 4 GiB in the file was read from and written to the wrong place.
- **Fixed:** VHD differencing images returned zeros for blocks not allocated in them, and their W2ku and W2ru parent locators were not read.
- **Fixed:** VHD images got a truncated unique ID, a local creation time, wrong geometry above the specification limits and only the first sector of multi-sector zero writes cleared.
- **Fixed:** VHDX BAT entries used the wrong layout, differencing images did not reach the last sector bitmap, parent locators were read from wrong offsets and in the wrong order, parents were not checked, and the creator kept its NUL padding.
- **Fixed:** VMware disks read their tail as zeros, used the redundant grain directory, the first extent's grain directory for every extent, a wrong number of grain directory entries and 32-bit extent sizes, and wrote an absolute extent file name and a short flat extent.

## For developers

- New `IArchive` plugins in Aaru.Archives, flux image interfaces, `ITwinSectorsImage` interface and `TwinSectorInfo` structure, `CanStoreDpm` optical image capability, and `WritableImageCapabilities` enumeration with the `Capabilities` property in `IBaseWritableImage`.
- The Data Position Measurement API uses a structure of control points instead of Alcohol 120% tables.
- Source generators swapping big endian and PDP endian structures replace the reflection based `SwapStructureMembersEndian` in every filesystem, filter, image and partition, and regular expressions are source generated.
- Image conversion is split into parts and moved into Aaru.Core.
- AVI writer with palettized RLE8 and RGB555 video and PCM audio, and Standard MIDI File writer.
- Helper fixes: `BigEndianBitConverter.ToGuid` skipped a byte, `ToString` overloads reversed the wrong bytes, corrupt timestamps threw, `ArrayFill` could loop forever, and `OffsetStream` reads dropped the last byte of the window, with async reads, seeking, positioning and writes at its end wrong.
- Code cleanup across the solution: nullable, trimming and analyzer warnings fixed, source-generated JSON contexts, readonly structs, static classes, collection expressions, static lambdas and async GUI code without `async void`.
- Corpus-free unit tests in `Aaru.Tests/Unit` including checksums against bit by bit references, tiered digest-based verification of filesystem contents, tests for archives from every supported archiver and block media images with an `AARU_TESTS_BUILD` mode regenerating their expectations, flux tests, Reed-Solomon tests, DPM simulator tests, and tests for virtual disks, ISO9660 extensions, CHD, conversion losses and the new filesystems. ([#484](https://github.com/aaru-dps/Aaru/issues/484))
- libaaruformat: `aaruf_flush` writing checkpoints of images being written, `aaruf_set_compression`, a `repair-cd-arena` tool command, install rules and a pkg-config file, GitHub Actions CI for Linux, macOS and Windows with QEMU jobs, twin sector table in the specification and the 010 Editor and ImHex templates.
- Aaru.Checksums.Native and Aaru.Compression.Native: unified API, scalar paths exported as `*_slicing` and tested, GitHub Actions CI, and the Aaru.Compression.Native test suite run through the C# wrappers.
- Removed the DotNetZip dependency, and SharpCompress is no longer used for BZip2 and LZMA.
- Uses .NET 10, libaaruformat 1.0.0, Aaru.Checksums.Native 6.0.0, Aaru.Compression.Native 6.0.0, Avalonia 12.2.0, Consolonia 12.0.3.13, Spectre.Console 0.57.2, SharpCompress 0.50.4, Sentry 6.10.0, Serilog 4.4.0 and SkiaSharp 4.151.2.
- Reed-Solomon coder fixes: only single errors were corrected, words with as many erasures as parity symbols were uncorrectable, out of range symbols read outside the tables, and erasure positions can be passed and corrected positions returned.
- Flux images are no longer media images, and are registered and listed in their own categories. DiscFerret implements `IFluxImage`.

# [5.4.2] - 2026-02-14

- Fixed publishing as a self-contained single file.

# [5.4.1] - 2025-08-14

- Updated EntityFrameworkCore due to compatibility issues.

# [5.4] - 2025-08-14

- Updated to run on more modern systems. No changes applied.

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

[6.0.0]: https://github.com/aaru-dps/Aaru/releases/tag/v6.0.0

[5.4.2]: https://github.com/aaru-dps/Aaru/releases/tag/v5.4.2

[5.4.1]: https://github.com/aaru-dps/Aaru/releases/tag/v5.4.1

[5.4]: https://github.com/aaru-dps/Aaru/releases/tag/v5.4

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
