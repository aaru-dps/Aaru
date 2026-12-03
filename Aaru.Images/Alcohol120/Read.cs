// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Read.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Disc image plugins.
//
// --[ Description ] ----------------------------------------------------------
//
//     Reads Alcohol 120% disc images.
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
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Decoders.DVD;
using Aaru.Helpers;
using Aaru.Logging;
using Humanizer;
using DMI = Aaru.Decoders.Xbox.DMI;
using Marshal = Aaru.Helpers.Marshal;
using Sector = Aaru.Decoders.CD.Sector;

namespace Aaru.Images;

public sealed partial class Alcohol120
{
#region IWritableOpticalImage Members

    /// <inheritdoc />
    public ErrorNumber Open(IFilter imageFilter)
    {
        Stream stream = imageFilter.GetDataForkStream();
        stream.Seek(0, SeekOrigin.Begin);

        if(stream.Length < 88) return ErrorNumber.InvalidArgument;

        _isDvd = false;
        var hdr = new byte[88];
        stream.EnsureRead(hdr, 0, 88);
        _header = Marshal.ByteArrayToStructureLittleEndian<Header>(hdr);

        AaruLogging.Debug(MODULE_NAME, "header.signature = {0}", Encoding.ASCII.GetString(_header.signature));

        AaruLogging.Debug(MODULE_NAME, "header.version = {0}.{1}", _header.version[0], _header.version[1]);

        AaruLogging.Debug(MODULE_NAME, "header.type = {0}",     _header.type);
        AaruLogging.Debug(MODULE_NAME, "header.sessions = {0}", _header.sessions);

        for(var i = 0; i < _header.unknown1.Length; i++)
            AaruLogging.Debug(MODULE_NAME, "header.unknown1[{1}] = 0x{0:X4}", _header.unknown1[i], i);

        AaruLogging.Debug(MODULE_NAME, "header.bcaLength = {0}", _header.bcaLength);

        for(var i = 0; i < _header.unknown2.Length; i++)
            AaruLogging.Debug(MODULE_NAME, "header.unknown2[{1}] = 0x{0:X8}", _header.unknown2[i], i);

        AaruLogging.Debug(MODULE_NAME, "header.bcaOffset = {0}", _header.bcaOffset);

        for(var i = 0; i < _header.unknown3.Length; i++)
            AaruLogging.Debug(MODULE_NAME, "header.unknown3[{1}] = 0x{0:X8}", _header.unknown3[i], i);

        AaruLogging.Debug(MODULE_NAME, "header.structuresOffset = {0}", _header.structuresOffset);

        for(var i = 0; i < _header.unknown4.Length; i++)
            AaruLogging.Debug(MODULE_NAME, "header.unknown4[{1}] = 0x{0:X8}", _header.unknown4[i], i);

        AaruLogging.Debug(MODULE_NAME, "header.sessionOffset = {0}",      _header.sessionOffset);
        AaruLogging.Debug(MODULE_NAME, "header.discMetadataOffset = {0}", _header.discMetadataOffset);

        if(_header.version[0] > MAXIMUM_SUPPORTED_VERSION) return ErrorNumber.NotSupported;

        _dpm        = null;
        _readErrors = [];

        if(_header.discMetadataOffset != 0) ReadDiscMetadataBlocks(stream);

        stream.Seek(_header.sessionOffset, SeekOrigin.Begin);
        _alcSessions = new Dictionary<int, Session>();

        for(var i = 0; i < _header.sessions; i++)
        {
            var sesHdr = new byte[24];
            stream.EnsureRead(sesHdr, 0, 24);
            Session session = Marshal.SpanToStructureLittleEndian<Session>(sesHdr);

            AaruLogging.Debug(MODULE_NAME, "session[{1}].sessionStart = {0}", session.sessionStart, i);

            AaruLogging.Debug(MODULE_NAME, "session[{1}].sessionEnd = {0}", session.sessionEnd, i);

            AaruLogging.Debug(MODULE_NAME, "session[{1}].sessionSequence = {0}", session.sessionSequence, i);

            AaruLogging.Debug(MODULE_NAME, "session[{1}].allBlocks = {0}", session.allBlocks, i);

            AaruLogging.Debug(MODULE_NAME, "session[{1}].nonTrackBlocks = {0}", session.nonTrackBlocks, i);

            AaruLogging.Debug(MODULE_NAME, "session[{1}].firstTrack = {0}", session.firstTrack, i);

            AaruLogging.Debug(MODULE_NAME, "session[{1}].lastTrack = {0}", session.lastTrack, i);

            AaruLogging.Debug(MODULE_NAME, "session[{1}].unknown = 0x{0:X8}", session.unknown, i);

            AaruLogging.Debug(MODULE_NAME, "session[{1}].trackOffset = {0}", session.trackOffset, i);

            _alcSessions.Add(session.sessionSequence, session);
        }

        long footerOff         = 0;
        var  oldIncorrectImage = false;

        _alcTracks = new Dictionary<int, Track>();
        _alcToc    = new Dictionary<int, Dictionary<int, Track>>();
        uint track1Index1 = 0;

        foreach(Session session in _alcSessions.Values)
        {
            stream.Seek(session.trackOffset, SeekOrigin.Begin);
            Dictionary<int, Track> sesToc = new();

            for(var i = 0; i < session.allBlocks; i++)
            {
                var trkHdr = new byte[80];
                stream.EnsureRead(trkHdr, 0, 80);
                Track track = Marshal.ByteArrayToStructureLittleEndian<Track>(trkHdr);

                if(track.mode is TrackMode.Mode2F1Alt or TrackMode.Mode2F1Alt) oldIncorrectImage = true;

                // Solve our own mistake here, sorry, but anyway seems Alcohol doesn't support DDCD
                if(track is { zero: > 0, point: >= 1 and <= 99 })
                {
                    track.pmin        += (byte)(track.zero * 60);
                    track.zero        =  0;
                    oldIncorrectImage =  true;
                }

                AaruLogging.Debug(MODULE_NAME,
                                  "session[{2}].track[{1}].mode = {0}",
                                  track.mode,
                                  track.point,
                                  session.sessionSequence);

                AaruLogging.Debug(MODULE_NAME,
                                  "session[{2}].track[{1}].subMode = {0}",
                                  track.subMode,
                                  track.point,
                                  session.sessionSequence);

                AaruLogging.Debug(MODULE_NAME,
                                  "session[{2}].track[{1}].adrCtl = {0}",
                                  track.adrCtl,
                                  track.point,
                                  session.sessionSequence);

                AaruLogging.Debug(MODULE_NAME,
                                  "session[{2}].track[{1}].tno = {0}",
                                  track.tno,
                                  track.point,
                                  session.sessionSequence);

                AaruLogging.Debug(MODULE_NAME,
                                  "session[{2}].track[{1}].point = {0:X2}",
                                  track.point,
                                  track.point,
                                  session.sessionSequence);

                AaruLogging.Debug(MODULE_NAME,
                                  "session[{2}].track[{1}].min = {0}",
                                  track.min,
                                  track.point,
                                  session.sessionSequence);

                AaruLogging.Debug(MODULE_NAME,
                                  "session[{2}].track[{1}].sec = {0}",
                                  track.sec,
                                  track.point,
                                  session.sessionSequence);

                AaruLogging.Debug(MODULE_NAME,
                                  "session[{2}].track[{1}].frame = {0}",
                                  track.frame,
                                  track.point,
                                  session.sessionSequence);

                AaruLogging.Debug(MODULE_NAME,
                                  "session[{2}].track[{1}].zero = {0}",
                                  track.zero,
                                  track.point,
                                  session.sessionSequence);

                AaruLogging.Debug(MODULE_NAME,
                                  "session[{2}].track[{1}].pmin = {0}",
                                  track.pmin,
                                  track.point,
                                  session.sessionSequence);

                AaruLogging.Debug(MODULE_NAME,
                                  "session[{2}].track[{1}].psec = {0}",
                                  track.psec,
                                  track.point,
                                  session.sessionSequence);

                AaruLogging.Debug(MODULE_NAME,
                                  "session[{2}].track[{1}].pframe = {0}",
                                  track.pframe,
                                  track.point,
                                  session.sessionSequence);

                AaruLogging.Debug(MODULE_NAME,
                                  "session[{2}].track[{1}].extraOffset = {0}",
                                  track.extraOffset,
                                  track.point,
                                  session.sessionSequence);

                AaruLogging.Debug(MODULE_NAME,
                                  "session[{2}].track[{1}].sectorSize = {0}",
                                  track.sectorSize,
                                  track.point,
                                  session.sessionSequence);

                //for(int j = 0; j < track.unknown.Length; j++)
                //    AaruLogging.DebugWriteLine(MODULE_NAME, "session[{2}].track[{1}].unknown[{2}] = {0}", track.unknown[j], i, j, session.sessionSequence);
                AaruLogging.Debug(MODULE_NAME,
                                  "session[{2}].track[{1}].startLba = {0}",
                                  track.startLba,
                                  track.point,
                                  session.sessionSequence);

                AaruLogging.Debug(MODULE_NAME,
                                  "session[{2}].track[{1}].startOffset = {0}",
                                  track.startOffset,
                                  track.point,
                                  session.sessionSequence);

                AaruLogging.Debug(MODULE_NAME,
                                  "session[{2}].track[{1}].files = {0}",
                                  track.files,
                                  track.point,
                                  session.sessionSequence);

                AaruLogging.Debug(MODULE_NAME,
                                  "session[{2}].track[{1}].footerOffset = {0}",
                                  track.footerOffset,
                                  track.point,
                                  session.sessionSequence);

                //for(int j = 0; j < track.unknown2.Length; j++)
                //    AaruLogging.DebugWriteLine(MODULE_NAME, "session[{2}].track[{1}].unknown2[{2}] = {0}", track.unknown2[j], i, j, session.sessionSequence);

                if(track.subMode == SubchannelMode.Interleaved) track.sectorSize -= 96;

                // Discs mastered against the CD specification can repeat a track number, the drive then reads the
                // first track with that number again, so only the first one is used
                bool duplicate = track.point < 0xA0 && _alcTracks.ContainsKey(track.point);

                if(duplicate)
                {
                    AaruLogging.WriteLine(Localization.Session_0_repeats_track_1_ignoring_it,
                                          session.sessionSequence,
                                          track.point);
                }
                else if(track is { point: 1, startLba: > 0 })
                {
                    AaruLogging.Error(Localization
                                         .The_disc_this_image_represents_contained_a_hidden_track_in_the_first_pregap_that_this_image_format_cannot_store_This_dump_is_therefore_incorrect);

                    track1Index1   = track.startLba;
                    track.startLba = 0;
                }

                sesToc.TryAdd(track.point, track);

                if(track.point < 0xA0 && !duplicate) _alcTracks.Add(track.point, track);

                if(footerOff == 0) footerOff = track.footerOffset;

                _isDvd |= track.mode == TrackMode.DVD;
            }

            _alcToc.Add(session.sessionSequence, sesToc);
        }

        _alcTrackExtras = new Dictionary<int, TrackExtra>();

        foreach(Track track in _alcTracks.Values)
        {
            if(track.extraOffset > 0 && !_isDvd)
            {
                var extHdr = new byte[8];
                stream.Seek(track.extraOffset, SeekOrigin.Begin);
                stream.EnsureRead(extHdr, 0, 8);
                TrackExtra extra = Marshal.SpanToStructureLittleEndian<TrackExtra>(extHdr);

                AaruLogging.Debug(MODULE_NAME, "track[{1}].extra.pregap = {0}", extra.pregap, track.point);

                AaruLogging.Debug(MODULE_NAME, "track[{1}].extra.sectors = {0}", extra.sectors, track.point);

                if(track.point == 1)
                {
                    extra.pregap  =  track1Index1 + 150; // Needed because faulty UltraISO implementation
                    extra.sectors += extra.pregap - 150;
                }

                _alcTrackExtras.Add(track.point, extra);
            }
            else if(_isDvd)
            {
                var extra = new TrackExtra
                {
                    sectors = track.extraOffset
                };

                _alcTrackExtras.Add(track.point, extra);
            }
        }

        if(footerOff > 0)
        {
            var footer = new byte[16];
            stream.Seek(footerOff, SeekOrigin.Begin);
            stream.EnsureRead(footer, 0, 16);
            _alcFooter = Marshal.SpanToStructureLittleEndian<Footer>(footer);

            AaruLogging.Debug(MODULE_NAME, "footer.filenameOffset = {0}", _alcFooter.filenameOffset);

            AaruLogging.Debug(MODULE_NAME, "footer.widechar = {0}",      _alcFooter.widechar);
            AaruLogging.Debug(MODULE_NAME, "footer.unknown1 = 0x{0:X8}", _alcFooter.unknown1);
            AaruLogging.Debug(MODULE_NAME, "footer.unknown2 = 0x{0:X8}", _alcFooter.unknown2);
        }

        var alcFile = "*.mdf";

        if(_alcFooter.filenameOffset > 0)
        {
            stream.Seek(_alcFooter.filenameOffset, SeekOrigin.Begin);

            byte[] filename = _header.discMetadataOffset == 0
                                  ? new byte[stream.Length              - stream.Position]
                                  : new byte[_header.discMetadataOffset - stream.Position];

            stream.EnsureRead(filename, 0, filename.Length);

            alcFile = _alcFooter.widechar == 1
                          ? StringHandlers.CToString(filename, Encoding.Unicode, true)
                          : StringHandlers.CToString(filename, Encoding.Default);

            AaruLogging.Debug(MODULE_NAME, "footer.filename = {0}", alcFile);
        }

        string alcDir         = Path.GetDirectoryName(imageFilter.BasePath) ?? "";
        string alcBaseName    = Path.GetFileNameWithoutExtension(imageFilter.BasePath);
        string defaultAlcFile = alcBaseName + ".mdf";

        if(Path.GetExtension(imageFilter.BasePath).Equals(".xmd", StringComparison.InvariantCultureIgnoreCase))
            defaultAlcFile = alcBaseName + ".xmf";

        // A wildcard name ("*.mdf", but also "*.img", "*.iso", "*.bin"...) means the data file has the same name
        // as the descriptor, with the given extension.
        if(_alcFooter.filenameOffset == 0)
            alcFile                                                         = defaultAlcFile;
        else if(alcFile.StartsWith("*.", StringComparison.Ordinal)) alcFile = alcBaseName + alcFile[1..];

        // The name comes from the image footer or is derived from the image name, in both cases without a
        // directory, so resolve it against the folder containing the image.
        alcFile = Path.Combine(alcDir, alcFile);

        AaruLogging.Debug(MODULE_NAME, Localization.Data_filename_0, alcFile);

        _alcImage = PluginRegister.Singleton.GetFilter(alcFile);

        // The data file may have been renamed to the usual extension, ignoring the one the descriptor names.
        if(_alcImage == null)
        {
            string defaultAlcPath = Path.Combine(alcDir, defaultAlcFile);

            if(!string.Equals(defaultAlcPath, alcFile, StringComparison.Ordinal))
            {
                AaruLogging.Debug(MODULE_NAME, Localization.Data_filename_0, defaultAlcPath);

                _alcImage = PluginRegister.Singleton.GetFilter(defaultAlcPath);
            }
        }

        if(_alcImage == null)
        {
            AaruLogging.Error(Localization.Cannot_open_data_file);

            return ErrorNumber.NoSuchFile;
        }

        if(!_isDvd)
        {
            SanitizeTracks();
            FindUnstoredPregaps();
        }

        if(_header is { bcaLength: > 0, bcaOffset: > 0 } && _isDvd)
        {
            _bca = new byte[_header.bcaLength];
            stream.Seek(_header.bcaOffset, SeekOrigin.Begin);
            int readBytes = stream.EnsureRead(_bca, 0, _bca.Length);

            if(readBytes == _bca.Length)
            {
                switch(_header.type)
                {
                    case MediumType.DVD:
                    case MediumType.DVDR:
                        _imageInfo.ReadableMediaTags.Add(MediaTagType.DVD_BCA);

                        break;
                }
            }
        }

        _imageInfo.MediaType = MediumTypeToMediaType(_header.type);

        Sessions = [];
        HashSet<int> usedTracks = [];

        foreach(Session alcSes in _alcSessions.Values)
        {
            var session = new CommonTypes.Structs.Session();

            // Tracks without data in the image, or repeated from a previous session, have been removed, so the
            // session spans the ones that remain
            int[] sessionTracks = _alcTracks.Keys.Where(t => t >= alcSes.firstTrack  &&
                                                             t <= alcSes.lastTrack   &&
                                                             !usedTracks.Contains(t) &&
                                                             _alcTrackExtras.ContainsKey(t))
                                            .Order()
                                            .ToArray();

            if(sessionTracks.Length == 0) continue;

            usedTracks.UnionWith(sessionTracks);

            Track      startingTrack      = _alcTracks[sessionTracks[0]];
            Track      endingTrack        = _alcTracks[sessionTracks[^1]];
            TrackExtra startingTrackExtra = _alcTrackExtras[sessionTracks[0]];
            TrackExtra endingTrackExtra   = _alcTrackExtras[sessionTracks[^1]];

            // Sessions start at index 0 of their first track, except the first one that starts at 0
            session.StartSector = startingTrack.startLba >= startingTrackExtra.pregap
                                      ? startingTrack.startLba - startingTrackExtra.pregap
                                      : startingTrack.startLba;

            session.StartTrack = (ushort)sessionTracks[0];
            session.Sequence   = alcSes.sessionSequence;
            session.EndSector  = endingTrack.startLba + endingTrackExtra.sectors - 1;
            session.EndTrack   = (ushort)sessionTracks[^1];

            Sessions.Add(session);

            if(session.EndSector > _imageInfo.Sectors) _imageInfo.Sectors = session.EndSector + 1;
        }

        if(_isDvd)
        {
            // TODO: Second layer
            if(_header.structuresOffset > 0)
            {
                var structures = new byte[4100];
                stream.Seek(_header.structuresOffset, SeekOrigin.Begin);
                stream.EnsureRead(structures, 0, 4100);
                _dmi = new byte[2052];
                _pfi = new byte[2052];

                // TODO: CMI
                Array.Copy(structures, 4,     _dmi, 4, 2048);
                Array.Copy(structures, 0x804, _pfi, 4, 2048);

                _pfi[0] = 0x08;
                _pfi[1] = 0x02;
                _dmi[0] = 0x08;
                _dmi[1] = 0x02;

                PFI.PhysicalFormatInformation? pfi0 = PFI.Decode(_pfi, _imageInfo.MediaType);

                // All discs I tested the disk category and part version (as well as the start PSN for DVD-RAM) where modified by Alcohol
                // So much for archival value
                if(pfi0.HasValue)
                {
                    _imageInfo.MediaType = pfi0.Value.DiskCategory switch
                                           {
                                               DiskCategory.DVDPR    => MediaType.DVDPR,
                                               DiskCategory.DVDPRDL  => MediaType.DVDPRDL,
                                               DiskCategory.DVDPRW   => MediaType.DVDPRW,
                                               DiskCategory.DVDPRWDL => MediaType.DVDPRWDL,
                                               DiskCategory.DVDR => pfi0.Value.PartVersion >= 6
                                                                        ? MediaType.DVDRDL
                                                                        : MediaType.DVDR,
                                               DiskCategory.DVDRAM => MediaType.DVDRAM,
                                               DiskCategory.DVDRW => pfi0.Value.PartVersion >= 15
                                                                         ? MediaType.DVDRWDL
                                                                         : MediaType.DVDRW,
                                               DiskCategory.HDDVDR   => MediaType.HDDVDR,
                                               DiskCategory.HDDVDRAM => MediaType.HDDVDRAM,
                                               DiskCategory.HDDVDROM => MediaType.HDDVDROM,
                                               DiskCategory.HDDVDRW  => MediaType.HDDVDRW,
                                               DiskCategory.Nintendo => pfi0.Value.DiscSize == DVDSize.Eighty
                                                                            ? MediaType.GOD
                                                                            : MediaType.WOD,
                                               DiskCategory.UMD => MediaType.UMD,
                                               _                => MediaType.DVDROM
                                           };

                    if(DMI.IsXbox(_dmi))
                        _imageInfo.MediaType                          = MediaType.XGD;
                    else if(DMI.IsXbox360(_dmi)) _imageInfo.MediaType = MediaType.XGD2;

                    var tmp = new byte[2048];
                    Array.Copy(_dmi, 4, tmp, 0, 2048);
                    _dmi = tmp;
                    tmp  = new byte[2048];
                    Array.Copy(_pfi, 4, tmp, 0, 2048);
                    _pfi = tmp;

                    _imageInfo.ReadableMediaTags.Add(MediaTagType.DVD_PFI);
                    _imageInfo.ReadableMediaTags.Add(MediaTagType.DVD_DMI);
                }
            }
        }
        else if(_header.type == MediumType.CD)
        {
            var data       = false;
            var mode2      = false;
            var firstAudio = false;
            var firstData  = false;
            var audio      = false;

            foreach(Track alcoholTrack in _alcTracks.Values)
            {
                // First track is audio
                firstAudio |= alcoholTrack is { point: 1, mode: TrackMode.Audio or TrackMode.AudioAlt };

                // First track is data
                firstData |= alcoholTrack.point == 1               &&
                             alcoholTrack.mode  != TrackMode.Audio &&
                             alcoholTrack.mode  != TrackMode.AudioAlt;

                // Any non first track is data
                data |= alcoholTrack.point != 1               &&
                        alcoholTrack.mode  != TrackMode.Audio &&
                        alcoholTrack.mode  != TrackMode.AudioAlt;

                // Any non first track is audio
                audio |= alcoholTrack.point != 1 && alcoholTrack.mode is TrackMode.Audio or TrackMode.AudioAlt;

                mode2 = alcoholTrack.mode switch
                        {
                            TrackMode.Mode2
                             or TrackMode.Mode2F1
                             or TrackMode.Mode2F2
                             or TrackMode.Mode2F1Alt
                             or TrackMode.Mode2F2Alt => true,
                            _ => mode2
                        };
            }

            if(!data && !firstData)
                _imageInfo.MediaType = MediaType.CDDA;
            else if(firstAudio && data && Sessions.Count > 1 && mode2)
                _imageInfo.MediaType = MediaType.CDPLUS;
            else if(firstData && audio || mode2)
                _imageInfo.MediaType = MediaType.CDROMXA;
            else if(!audio)
                _imageInfo.MediaType = MediaType.CDROM;
            else
                _imageInfo.MediaType = MediaType.CD;
        }

        AaruLogging.Debug(MODULE_NAME, "ImageInfo.mediaType = {0}", _imageInfo.MediaType);

        Partitions = [];
        _offsetMap = new Dictionary<uint, ulong>();

        foreach(Track trk in _alcTracks.Values)
        {
            if(_alcTrackExtras.TryGetValue(trk.point, out TrackExtra extra))
            {
                var partition = new Partition
                {
                    Name     = string.Format(Localization.Track_0, trk.point),
                    Start    = trk.startLba,
                    Size     = extra.sectors * trk.sectorSize,
                    Length   = extra.sectors,
                    Sequence = trk.point,
                    Offset   = trk.startOffset,
                    Type     = TrackModeToTrackType(trk.mode).Humanize(),
                    Scheme   = Localization.Optical_disc_track
                };

                Partitions.Add(partition);
            }

            if(trk.startLba >= extra.pregap)
                _offsetMap[trk.point] = trk.startLba - extra.pregap;
            else
                _offsetMap[trk.point] = trk.startLba;

            switch(trk.mode)
            {
                case TrackMode.Mode1:
                case TrackMode.Mode1Alt:
                case TrackMode.Mode2F1:
                case TrackMode.Mode2F1Alt:
                    if(!_imageInfo.ReadableSectorTags.Contains(SectorTagType.CdSectorSync))
                        _imageInfo.ReadableSectorTags.Add(SectorTagType.CdSectorSync);

                    if(!_imageInfo.ReadableSectorTags.Contains(SectorTagType.CdSectorHeader))
                        _imageInfo.ReadableSectorTags.Add(SectorTagType.CdSectorHeader);

                    if(!_imageInfo.ReadableSectorTags.Contains(SectorTagType.CdSectorSubHeader))
                        _imageInfo.ReadableSectorTags.Add(SectorTagType.CdSectorSubHeader);

                    if(!_imageInfo.ReadableSectorTags.Contains(SectorTagType.CdSectorEcc))
                        _imageInfo.ReadableSectorTags.Add(SectorTagType.CdSectorEcc);

                    if(!_imageInfo.ReadableSectorTags.Contains(SectorTagType.CdSectorEccP))
                        _imageInfo.ReadableSectorTags.Add(SectorTagType.CdSectorEccP);

                    if(!_imageInfo.ReadableSectorTags.Contains(SectorTagType.CdSectorEccQ))
                        _imageInfo.ReadableSectorTags.Add(SectorTagType.CdSectorEccQ);

                    if(!_imageInfo.ReadableSectorTags.Contains(SectorTagType.CdSectorEdc))
                        _imageInfo.ReadableSectorTags.Add(SectorTagType.CdSectorEdc);

                    if(_imageInfo.SectorSize < 2048) _imageInfo.SectorSize = 2048;

                    break;
                case TrackMode.Mode2:
                    if(!_imageInfo.ReadableSectorTags.Contains(SectorTagType.CdSectorSync))
                        _imageInfo.ReadableSectorTags.Add(SectorTagType.CdSectorSync);

                    if(!_imageInfo.ReadableSectorTags.Contains(SectorTagType.CdSectorHeader))
                        _imageInfo.ReadableSectorTags.Add(SectorTagType.CdSectorHeader);

                    if(!_imageInfo.ReadableSectorTags.Contains(SectorTagType.CdSectorSubHeader))
                        _imageInfo.ReadableSectorTags.Add(SectorTagType.CdSectorSubHeader);

                    if(_imageInfo.SectorSize < 2336) _imageInfo.SectorSize = 2336;

                    break;
                case TrackMode.Mode2F2:
                case TrackMode.Mode2F2Alt:
                    if(!_imageInfo.ReadableSectorTags.Contains(SectorTagType.CdSectorSync))
                        _imageInfo.ReadableSectorTags.Add(SectorTagType.CdSectorSync);

                    if(!_imageInfo.ReadableSectorTags.Contains(SectorTagType.CdSectorHeader))
                        _imageInfo.ReadableSectorTags.Add(SectorTagType.CdSectorHeader);

                    if(!_imageInfo.ReadableSectorTags.Contains(SectorTagType.CdSectorSubHeader))
                        _imageInfo.ReadableSectorTags.Add(SectorTagType.CdSectorSubHeader);

                    if(!_imageInfo.ReadableSectorTags.Contains(SectorTagType.CdSectorEdc))
                        _imageInfo.ReadableSectorTags.Add(SectorTagType.CdSectorEdc);

                    if(_imageInfo.SectorSize < 2324) _imageInfo.SectorSize = 2324;

                    break;
                case TrackMode.DVD:
                    _imageInfo.SectorSize = 2048;

                    break;
                default:
                    _imageInfo.SectorSize = 2352;

                    break;
            }

            if(trk.subMode != SubchannelMode.None &&
               !_imageInfo.ReadableSectorTags.Contains(SectorTagType.CdSectorSubchannel))
                _imageInfo.ReadableSectorTags.Add(SectorTagType.CdSectorSubchannel);
        }

        AaruLogging.Debug(MODULE_NAME, Localization.printing_partition_map);

        foreach(Partition partition in Partitions)
        {
            AaruLogging.Debug(MODULE_NAME, Localization.Partition_sequence_0,    partition.Sequence);
            AaruLogging.Debug(MODULE_NAME, "\t" + Localization.Partition_name_0, partition.Name);

            AaruLogging.Debug(MODULE_NAME, "\t" + Localization.Partition_description_0, partition.Description);

            AaruLogging.Debug(MODULE_NAME, "\t" + Localization.Partition_type_0, partition.Type);

            AaruLogging.Debug(MODULE_NAME, "\t" + Localization.Partition_starting_sector_0, partition.Start);

            AaruLogging.Debug(MODULE_NAME, "\t" + Localization.Partition_sectors_0, partition.Length);

            AaruLogging.Debug(MODULE_NAME, "\t" + Localization.Partition_starting_offset_0, partition.Offset);

            AaruLogging.Debug(MODULE_NAME, "\t" + Localization.Partition_size_in_bytes_0, partition.Size);
        }

        _imageInfo.Application = "Alcohol 120%";

        _imageInfo.ImageSize            = (ulong)_alcImage.DataForkLength;
        _imageInfo.CreationTime         = _alcImage.CreationTime;
        _imageInfo.LastModificationTime = _alcImage.LastWriteTime;
        _imageInfo.MetadataMediaType    = MetadataMediaType.OpticalDisc;
        _imageInfo.Version              = $"{_header.version[0]}.{_header.version[1]}";

        if(!_isDvd)
        {
            AaruLogging.Debug(MODULE_NAME, Localization.Rebuilding_TOC);
            byte firstSession = byte.MaxValue;
            byte lastSession  = 0;
            var  tocMs        = new MemoryStream();

            tocMs.Write(new byte[2], 0, 2); // Reserved for TOC session numbers

            foreach(KeyValuePair<int, Dictionary<int, Track>> sessionToc in _alcToc)
            {
                if(sessionToc.Key < firstSession) firstSession = (byte)sessionToc.Key;

                if(sessionToc.Key > lastSession) lastSession = (byte)sessionToc.Key;

                foreach(Track sessionTrack in sessionToc.Value.Values)
                {
                    tocMs.WriteByte((byte)sessionToc.Key);
                    tocMs.WriteByte(sessionTrack.adrCtl);
                    tocMs.WriteByte(sessionTrack.tno);
                    tocMs.WriteByte(sessionTrack.point);
                    tocMs.WriteByte(sessionTrack.min);
                    tocMs.WriteByte(sessionTrack.sec);
                    tocMs.WriteByte(sessionTrack.frame);
                    tocMs.WriteByte(sessionTrack.zero);
                    tocMs.WriteByte(sessionTrack.pmin);
                    tocMs.WriteByte(sessionTrack.psec);
                    tocMs.WriteByte(sessionTrack.pframe);
                }
            }

            _fullToc    = tocMs.ToArray();
            _fullToc[0] = firstSession;
            _fullToc[1] = lastSession;

            _imageInfo.ReadableMediaTags.Add(MediaTagType.CD_FullTOC);
            _imageInfo.ReadableSectorTags.Add(SectorTagType.CdTrackFlags);
        }

        if(_imageInfo is { MediaType: MediaType.XGD2, Sectors: 25063 or 4229664 or 4246304 })

            // Wxripper unlock
            _imageInfo.MediaType = MediaType.XGD3;

        AaruLogging.Verbose(Localization.Alcohol_120_image_describes_a_disc_of_type_0, _imageInfo.MediaType);

        if(oldIncorrectImage)
        {
            AaruLogging.WriteLine(Localization
                                     .Incorrect_Alcohol_120_image_created_by_an_old_version_of_Aaru_Convert_image_to_correct_it);
        }

        return ErrorNumber.NoError;
    }

    /// <summary>
    ///     Checks the tracks against the lead-out of their session and against the data file. Discs mastered against
    ///     the CD specification can have tracks starting inside or after the lead-out, with lengths that do not make
    ///     sense, and Alcohol 120% only stores what the drive could read of them. Tracks are truncated to the data the
    ///     image holds, and those that have no data in the image are removed.
    /// </summary>
    void SanitizeTracks()
    {
        foreach(Session alcSes in _alcSessions.Values)
        {
            foreach(Track track in _alcTracks.Values.Where(t => t.point           >= alcSes.firstTrack &&
                                                                t.point           <= alcSes.lastTrack  &&
                                                                alcSes.sessionEnd > 0                  &&
                                                                t.startLba        >= alcSes.sessionEnd))
            {
                AaruLogging.WriteLine(Localization.Track_0_starts_at_1_after_the_lead_out_at_2,
                                      track.point,
                                      track.startLba,
                                      alcSes.sessionEnd);
            }
        }

        long fileLength = _alcImage.DataForkLength;

        foreach(Track track in _alcTracks.Values.ToArray())
        {
            if(!_alcTrackExtras.TryGetValue(track.point, out TrackExtra extra) || track.sectorSize == 0) continue;

            // The sector size in the track has already had the interleaved subchannel removed
            long stride = track.sectorSize + (track.subMode == SubchannelMode.Interleaved ? 96 : 0);

            long available = track.startOffset < (ulong)fileLength
                                 ? (fileLength - (long)track.startOffset) / stride
                                 : 0;

            // The extra pregap of the first track, from faulty UltraISO images, is counted but not stored
            long notStored = track.point == 1 && extra.pregap > 150 ? extra.pregap - 150 : 0;

            if(extra.sectors - notStored <= available) continue;

            if(available == 0)
            {
                AaruLogging.WriteLine(Localization.Track_0_has_no_data_in_the_image_ignoring_it, track.point);

                _alcTracks.Remove(track.point);
                _alcTrackExtras.Remove(track.point);

                continue;
            }

            extra.sectors                = (uint)(available + notStored);
            _alcTrackExtras[track.point] = extra;

            AaruLogging.WriteLine(Localization.Track_0_goes_past_the_end_of_the_image_truncating_it_to_1,
                                  track.point,
                                  extra.sectors);
        }
    }

    /// <summary>
    ///     Finds the pregaps the image does not store. Alcohol 120% stores the data of each track from index 1, so the
    ///     pregap of every track after the first is missing, unless it is stored just before the track, as Aaru does.
    ///     What is between the end of the previous track and the start of a track is what the image holds of its
    ///     pregap.
    /// </summary>
    void FindUnstoredPregaps()
    {
        _unstoredPregaps = [];

        Track[] byOffset = _alcTracks.Values.OrderBy(static t => t.startOffset).ToArray();

        for(var i = 1; i < byOffset.Length; i++)
        {
            Track track    = byOffset[i];
            Track previous = byOffset[i - 1];

            if(!_alcTrackExtras.TryGetValue(track.point,    out TrackExtra extra)         ||
               !_alcTrackExtras.TryGetValue(previous.point, out TrackExtra previousExtra) ||
               extra.pregap   == 0                                                        ||
               track.startLba < extra.pregap)
                continue;

            long stride         = track.sectorSize    + (track.subMode    == SubchannelMode.Interleaved ? 96 : 0);
            long previousStride = previous.sectorSize + (previous.subMode == SubchannelMode.Interleaved ? 96 : 0);

            // The extra pregap of the first track, from faulty UltraISO images, is counted but not stored
            long previousSectors = previousExtra.sectors;

            if(previous.point == 1 && previousExtra.pregap > 150) previousSectors -= previousExtra.pregap - 150;

            long previousEnd  = (long)previous.startOffset + previousSectors * previousStride;
            long storedPregap = Math.Clamp(((long)track.startOffset - previousEnd) / stride, 0, extra.pregap);

            if(storedPregap < extra.pregap) _unstoredPregaps[track.point] = (uint)(extra.pregap - storedPregap);
        }
    }

    /// <summary>
    ///     Reads sectors of a track, leaving empty those at its start that are in a pregap the image does not store
    /// </summary>
    /// <param name="track">Track number</param>
    /// <param name="fileOffset">Offset in the image of the first sector of the track</param>
    /// <param name="sectorAddress">First sector to read, relative to the start of the track</param>
    /// <param name="length">Sectors to read</param>
    /// <param name="stride">Bytes each sector takes in the image</param>
    /// <returns>The sectors, <paramref name="stride" /> bytes each</returns>
    byte[] ReadStoredSectors(int track, long fileOffset, ulong sectorAddress, uint length, uint stride)
    {
        var  buffer   = new byte[stride * length];
        uint unstored = 0;

        if(_unstoredPregaps.TryGetValue(track, out uint pregap) && sectorAddress < pregap)
            unstored = (uint)Math.Min(length, pregap - sectorAddress);

        if(unstored == length) return buffer;

        _imageStream.Seek(fileOffset + (long)((sectorAddress + unstored) * stride), SeekOrigin.Begin);
        _imageStream.EnsureRead(buffer, (int)(unstored * stride), (int)((length - unstored) * stride));

        return buffer;
    }

    /// <inheritdoc />
    public ErrorNumber ReadDpm(out DataPositionMeasurement dpm)
    {
        dpm = _dpm ?? default(DataPositionMeasurement);

        return _dpm.HasValue ? ErrorNumber.NoError : ErrorNumber.NoData;
    }

    /// <summary>
    ///     Reads the disc metadata blocks: the DPM, type 1, and the list of sectors that could not be read, type 2, in
    ///     any order
    /// </summary>
    /// <param name="stream">Descriptor stream</param>
    void ReadDiscMetadataBlocks(Stream stream)
    {
        var buffer = new byte[16];

        stream.Seek(_header.discMetadataOffset, SeekOrigin.Begin);
        stream.EnsureRead(buffer, 0, 4);
        uint blockCount = BinaryPrimitives.ReadUInt32LittleEndian(buffer);

        if(blockCount == 0 || _header.discMetadataOffset + 4 + (long)blockCount * 4 > stream.Length) return;

        var blockOffsets = new byte[blockCount * 4];
        stream.EnsureRead(blockOffsets, 0, blockOffsets.Length);

        for(int i = 0; i < blockCount; i++)
        {
            uint blockOffset = BinaryPrimitives.ReadUInt32LittleEndian(blockOffsets.AsSpan(i * 4));

            if(blockOffset + 16L > stream.Length) continue;

            stream.Seek(blockOffset, SeekOrigin.Begin);
            stream.EnsureRead(buffer, 0, 16);

            uint type  = BinaryPrimitives.ReadUInt32LittleEndian(buffer);
            uint count = BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(12));

            AaruLogging.Debug(MODULE_NAME,
                              "Disc metadata block {0}: type {1}, fields {2} and {3}, {4} entries",
                              i,
                              type,
                              BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(4)),
                              BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(8)),
                              count);

            if(count == 0 || blockOffset + 16L + count * 4L > stream.Length) continue;

            var values = new byte[count * 4];
            stream.EnsureRead(values, 0, values.Length);

            var entries = new uint[count];

            for(int e = 0; e < entries.Length; e++)
                entries[e] = BinaryPrimitives.ReadUInt32LittleEndian(values.AsSpan(e * 4));

            switch(type)
            {
                case DPM_BLOCK_TYPE when !_dpm.HasValue:
                {
                    DpmBlock header = Marshal.SpanToStructureLittleEndian<DpmBlock>(buffer.AsSpan(4));

                    _dpm = Dpm.FromGrid(header.dpmStartSector, header.dpmResolution, entries);

                    if(_dpm is null) AaruLogging.Debug(MODULE_NAME, "Invalid DPM block, ignoring it.");

                    break;
                }

                // The meaning of the two fields after the type is unknown
                case READ_ERRORS_BLOCK_TYPE:
                    foreach(uint sector in entries) _readErrors.Add(sector);

                    break;
            }
        }
    }

    /// <summary>Status of a sector, errored if it could not be read when the image was created</summary>
    /// <param name="track">Track</param>
    /// <param name="sectorAddress">Sector address relative to the track</param>
    SectorStatus StatusOf(uint track, ulong sectorAddress)
    {
        if(_unstoredPregaps.TryGetValue((int)track, out uint unstored) && sectorAddress < unstored)
            return SectorStatus.NotDumped;

        if(_readErrors.Count == 0 || !_offsetMap.TryGetValue(track, out ulong trackStart)) return SectorStatus.Dumped;

        return _readErrors.Contains(trackStart + sectorAddress) ? SectorStatus.Errored : SectorStatus.Dumped;
    }

    /// <inheritdoc />
    public ErrorNumber ReadMediaTag(MediaTagType tag, out byte[] buffer)
    {
        buffer = null;

        switch(tag)
        {
            case MediaTagType.DVD_BCA:
                buffer = _bca?.Clone() as byte[];

                return buffer != null ? ErrorNumber.NoError : ErrorNumber.NoData;

            case MediaTagType.DVD_PFI:
                buffer = _pfi?.Clone() as byte[];

                return buffer != null ? ErrorNumber.NoError : ErrorNumber.NoData;

            case MediaTagType.DVD_DMI:
                buffer = _dmi?.Clone() as byte[];

                return buffer != null ? ErrorNumber.NoError : ErrorNumber.NoData;

            case MediaTagType.CD_FullTOC:
                buffer = _fullToc?.Clone() as byte[];

                return buffer != null ? ErrorNumber.NoError : ErrorNumber.NoData;

            default:
                return ErrorNumber.NotSupported;
        }
    }

    /// <inheritdoc />
    public ErrorNumber ReadSector(ulong sectorAddress, bool negative, out byte[] buffer, out SectorStatus sectorStatus)
    {
        ErrorNumber errno = ReadSectors(sectorAddress, false, 1, out buffer, out SectorStatus[] status);
        sectorStatus = status?.Length > 0 ? status[0] : SectorStatus.Dumped;

        return errno;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectorTag(ulong sectorAddress, bool negative, SectorTagType tag, out byte[] buffer) =>
        ReadSectorsTag(sectorAddress, negative, 1, tag, out buffer);

    /// <inheritdoc />
    public ErrorNumber ReadSector(ulong sectorAddress, uint track, out byte[] buffer, out SectorStatus sectorStatus)
    {
        ErrorNumber errno = ReadSectors(sectorAddress, 1, track, out buffer, out SectorStatus[] status);
        sectorStatus = status?.Length > 0 ? status[0] : SectorStatus.Dumped;

        return errno;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectorTag(ulong sectorAddress, uint track, SectorTagType tag, out byte[] buffer) =>
        ReadSectorsTag(sectorAddress, 1, track, tag, out buffer);

    /// <inheritdoc />
    public ErrorNumber ReadSectors(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                   out SectorStatus[] sectorStatus)
    {
        buffer       = null;
        sectorStatus = null;

        if(negative) return ErrorNumber.NotSupported;

        foreach(KeyValuePair<uint, ulong> kvp in _offsetMap)
        {
            if(sectorAddress < kvp.Value) continue;

            foreach(Track track in _alcTracks.Values)
            {
                if(track.point != kvp.Key || !_alcTrackExtras.TryGetValue(track.point, out TrackExtra extra)) continue;

                if(sectorAddress - kvp.Value >= extra.sectors + extra.pregap) continue;

                return ReadSectors(sectorAddress - kvp.Value, length, kvp.Key, out buffer, out sectorStatus);
            }
        }

        return ErrorNumber.SectorNotFound;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectorsTag(ulong      sectorAddress, bool negative, uint length, SectorTagType tag,
                                      out byte[] buffer)
    {
        buffer = null;

        if(negative) return ErrorNumber.NotSupported;

        foreach(KeyValuePair<uint, ulong> kvp in _offsetMap)
        {
            if(sectorAddress < kvp.Value) continue;

            foreach(Track track in _alcTracks.Values)
            {
                if(track.point != kvp.Key || !_alcTrackExtras.TryGetValue(track.point, out TrackExtra extra)) continue;

                if(sectorAddress - kvp.Value >= extra.sectors + extra.pregap) continue;

                return ReadSectorsTag(sectorAddress - kvp.Value, length, kvp.Key, tag, out buffer);
            }
        }

        return ErrorNumber.SectorNotFound;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectors(ulong              sectorAddress, uint length, uint track, out byte[] buffer,
                                   out SectorStatus[] sectorStatus)
    {
        buffer       = null;
        sectorStatus = null;

        if(!_alcTracks.TryGetValue((int)track, out Track alcTrack) ||
           !_alcTrackExtras.TryGetValue((int)track, out TrackExtra alcExtra))
            return ErrorNumber.OutOfRange;

        if(length + sectorAddress > alcExtra.sectors + alcExtra.pregap) return ErrorNumber.OutOfRange;

        sectorStatus = new SectorStatus[length];
        for(uint i = 0; i < length; i++) sectorStatus[i] = StatusOf(track, sectorAddress + i);

        uint sectorOffset;
        uint sectorSize;
        uint sectorSkip;
        var  mode2 = false;

        switch(alcTrack.mode)
        {
            case TrackMode.Mode1:
            case TrackMode.Mode1Alt:
            {
                sectorOffset = 16;
                sectorSize   = 2048;
                sectorSkip   = 288;

                break;
            }

            case TrackMode.Mode2:
            case TrackMode.Mode2F1:
            case TrackMode.Mode2F1Alt:
            case TrackMode.Mode2F2:
            case TrackMode.Mode2F2Alt:
            {
                mode2        = true;
                sectorOffset = 0;
                sectorSize   = 2352;
                sectorSkip   = 0;

                break;
            }

            case TrackMode.Audio:
            case TrackMode.AudioAlt:
            {
                sectorOffset = 0;
                sectorSize   = 2352;
                sectorSkip   = 0;

                break;
            }

            case TrackMode.DVD:
            {
                sectorOffset = 0;
                sectorSize   = 2048;
                sectorSkip   = 0;

                break;
            }

            default:
                return ErrorNumber.NotSupported;
        }

        switch(alcTrack.subMode)
        {
            case SubchannelMode.None:
                sectorSkip += 0;

                break;
            case SubchannelMode.Interleaved:
                sectorSkip += 96;

                break;
            default:
                return ErrorNumber.NotSupported;
        }

        buffer = new byte[sectorSize * length];

        if(alcTrack.point == 1 && alcExtra.pregap > 150)
        {
            if(sectorAddress + 150 < alcExtra.pregap) return ErrorNumber.NoError;

            sectorAddress -= alcExtra.pregap - 150;
        }

        uint pregapBytes = alcExtra.pregap * (sectorOffset + sectorSize + sectorSkip);
        var  fileOffset  = (long)alcTrack.startOffset;

        if(alcTrack.startOffset >= pregapBytes) fileOffset = (long)(alcTrack.startOffset - pregapBytes);

        _imageStream = _alcImage.GetDataForkStream();

        // Descriptors of discs mastered against the specification can point past the data that was dumped
        if(fileOffset + (long)((sectorAddress + length) * (sectorOffset + sectorSize + sectorSkip)) >
           _imageStream.Length)
            return ErrorNumber.SectorNotFound;

        uint   stride     = sectorOffset + sectorSize + sectorSkip;
        byte[] rawSectors = ReadStoredSectors(alcTrack.point, fileOffset, sectorAddress, length, stride);

        if(mode2)
        {
            var mode2Ms = new MemoryStream((int)(sectorSize * length));

            for(var i = 0; i < length; i++)
            {
                var sector = new byte[sectorSize];
                Array.Copy(rawSectors, stride * i, sector, 0, sectorSize);
                sector = Sector.GetUserDataFromMode2(sector);
                mode2Ms.Write(sector, 0, sector.Length);
            }

            buffer = mode2Ms.ToArray();
        }
        else
        {
            for(var i = 0; i < length; i++)
                Array.Copy(rawSectors, stride * i + sectorOffset, buffer, i * sectorSize, sectorSize);
        }

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectorsTag(ulong      sectorAddress, uint length, uint track, SectorTagType tag,
                                      out byte[] buffer)
    {
        buffer = null;

        if(tag == SectorTagType.CdTrackFlags) track = (uint)sectorAddress;

        if(!_alcTracks.TryGetValue((int)track, out Track alcTrack) ||
           !_alcTrackExtras.TryGetValue((int)track, out TrackExtra alcExtra))
            return ErrorNumber.SectorNotFound;

        if(length + sectorAddress > alcExtra.sectors + alcExtra.pregap) return ErrorNumber.OutOfRange;

        uint sectorOffset;
        uint sectorSize;
        uint sectorSkip;

        if(alcTrack.mode == TrackMode.DVD) return ErrorNumber.NotSupported;

        switch(tag)
        {
            case SectorTagType.CdSectorEcc:
            case SectorTagType.CdSectorEccP:
            case SectorTagType.CdSectorEccQ:
            case SectorTagType.CdSectorEdc:
            case SectorTagType.CdSectorHeader:
            case SectorTagType.CdSectorSubchannel:
            case SectorTagType.CdSectorSubHeader:
            case SectorTagType.CdSectorSync:
                break;
            case SectorTagType.CdTrackFlags:
                buffer = [(byte)(alcTrack.adrCtl & 0x0F)];

                return ErrorNumber.NoError;
            default:
                return ErrorNumber.NotSupported;
        }

        switch(alcTrack.mode)
        {
            case TrackMode.Mode1:
            case TrackMode.Mode1Alt:
                switch(tag)
                {
                    case SectorTagType.CdSectorSync:
                    {
                        sectorOffset = 0;
                        sectorSize   = 12;
                        sectorSkip   = 2340;

                        break;
                    }

                    case SectorTagType.CdSectorHeader:
                    {
                        sectorOffset = 12;
                        sectorSize   = 4;
                        sectorSkip   = 2336;

                        break;
                    }

                    case SectorTagType.CdSectorSubHeader:
                        return ErrorNumber.NotSupported;
                    case SectorTagType.CdSectorEcc:
                    {
                        sectorOffset = 2076;
                        sectorSize   = 276;
                        sectorSkip   = 0;

                        break;
                    }

                    case SectorTagType.CdSectorEccP:
                    {
                        sectorOffset = 2076;
                        sectorSize   = 172;
                        sectorSkip   = 104;

                        break;
                    }

                    case SectorTagType.CdSectorEccQ:
                    {
                        sectorOffset = 2248;
                        sectorSize   = 104;
                        sectorSkip   = 0;

                        break;
                    }

                    case SectorTagType.CdSectorEdc:
                    {
                        sectorOffset = 2064;
                        sectorSize   = 4;
                        sectorSkip   = 284;

                        break;
                    }

                    case SectorTagType.CdSectorSubchannel:
                    {
                        switch(alcTrack.subMode)
                        {
                            case SubchannelMode.Interleaved:

                                sectorOffset = 2352;
                                sectorSize   = 96;
                                sectorSkip   = 0;

                                break;
                            default:
                                return ErrorNumber.NotSupported;
                        }

                        break;
                    }

                    default:
                        return ErrorNumber.NotSupported;
                }

                break;
            case TrackMode.Mode2:
            {
                switch(tag)
                {
                    case SectorTagType.CdSectorSync:
                    case SectorTagType.CdSectorHeader:
                    case SectorTagType.CdSectorEcc:
                    case SectorTagType.CdSectorEccP:
                    case SectorTagType.CdSectorEccQ:
                        return ErrorNumber.NotSupported;
                    case SectorTagType.CdSectorSubHeader:
                    {
                        sectorOffset = 0;
                        sectorSize   = 8;
                        sectorSkip   = 2328;

                        break;
                    }

                    case SectorTagType.CdSectorEdc:
                    {
                        sectorOffset = 2332;
                        sectorSize   = 4;
                        sectorSkip   = 0;

                        break;
                    }

                    case SectorTagType.CdSectorSubchannel:
                    {
                        switch(alcTrack.subMode)
                        {
                            case SubchannelMode.Interleaved:

                                sectorOffset = 2352;
                                sectorSize   = 96;
                                sectorSkip   = 0;

                                break;
                            default:
                                return ErrorNumber.NotSupported;
                        }

                        break;
                    }

                    default:
                        return ErrorNumber.NotSupported;
                }

                break;
            }

            case TrackMode.Mode2F1:
            case TrackMode.Mode2F1Alt:
                switch(tag)
                {
                    case SectorTagType.CdSectorSync:
                    {
                        sectorOffset = 0;
                        sectorSize   = 12;
                        sectorSkip   = 2340;

                        break;
                    }

                    case SectorTagType.CdSectorHeader:
                    {
                        sectorOffset = 12;
                        sectorSize   = 4;
                        sectorSkip   = 2336;

                        break;
                    }

                    case SectorTagType.CdSectorSubHeader:
                    {
                        sectorOffset = 16;
                        sectorSize   = 8;
                        sectorSkip   = 2328;

                        break;
                    }

                    case SectorTagType.CdSectorEcc:
                    {
                        sectorOffset = 2076;
                        sectorSize   = 276;
                        sectorSkip   = 0;

                        break;
                    }

                    case SectorTagType.CdSectorEccP:
                    {
                        sectorOffset = 2076;
                        sectorSize   = 172;
                        sectorSkip   = 104;

                        break;
                    }

                    case SectorTagType.CdSectorEccQ:
                    {
                        sectorOffset = 2248;
                        sectorSize   = 104;
                        sectorSkip   = 0;

                        break;
                    }

                    case SectorTagType.CdSectorEdc:
                    {
                        sectorOffset = 2072;
                        sectorSize   = 4;
                        sectorSkip   = 276;

                        break;
                    }

                    case SectorTagType.CdSectorSubchannel:
                    {
                        switch(alcTrack.subMode)
                        {
                            case SubchannelMode.Interleaved:

                                sectorOffset = 2352;
                                sectorSize   = 96;
                                sectorSkip   = 0;

                                break;
                            default:
                                return ErrorNumber.NotSupported;
                        }

                        break;
                    }

                    default:
                        return ErrorNumber.NotSupported;
                }

                break;
            case TrackMode.Mode2F2:
            case TrackMode.Mode2F2Alt:
                switch(tag)
                {
                    case SectorTagType.CdSectorSync:
                    {
                        sectorOffset = 0;
                        sectorSize   = 12;
                        sectorSkip   = 2340;

                        break;
                    }

                    case SectorTagType.CdSectorHeader:
                    {
                        sectorOffset = 12;
                        sectorSize   = 4;
                        sectorSkip   = 2336;

                        break;
                    }

                    case SectorTagType.CdSectorSubHeader:
                    {
                        sectorOffset = 16;
                        sectorSize   = 8;
                        sectorSkip   = 2328;

                        break;
                    }

                    case SectorTagType.CdSectorEdc:
                    {
                        sectorOffset = 2348;
                        sectorSize   = 4;
                        sectorSkip   = 0;

                        break;
                    }

                    case SectorTagType.CdSectorSubchannel:
                    {
                        switch(alcTrack.subMode)
                        {
                            case SubchannelMode.Interleaved:

                                sectorOffset = 2352;
                                sectorSize   = 96;
                                sectorSkip   = 0;

                                break;
                            default:
                                return ErrorNumber.NotSupported;
                        }

                        break;
                    }

                    default:
                        return ErrorNumber.NotSupported;
                }

                break;
            case TrackMode.Audio:
            case TrackMode.AudioAlt:
            {
                switch(tag)
                {
                    case SectorTagType.CdSectorSubchannel:
                    {
                        switch(alcTrack.subMode)
                        {
                            case SubchannelMode.Interleaved:

                                sectorOffset = 2352;
                                sectorSize   = 96;
                                sectorSkip   = 0;

                                break;
                            default:
                                return ErrorNumber.NotSupported;
                        }

                        break;
                    }

                    default:
                        return ErrorNumber.NotSupported;
                }

                break;
            }

            default:
                return ErrorNumber.NotSupported;
        }

        switch(alcTrack.subMode)
        {
            case SubchannelMode.None:
                sectorSkip += 0;

                break;
            case SubchannelMode.Interleaved:
                if(tag != SectorTagType.CdSectorSubchannel) sectorSkip += 96;

                break;
            default:
                return ErrorNumber.NotSupported;
        }

        buffer = new byte[sectorSize * length];

        if(alcTrack.point == 1 && alcExtra.pregap > 150)
        {
            if(sectorAddress + 150 < alcExtra.pregap) return ErrorNumber.NoError;

            sectorAddress -= alcExtra.pregap - 150;
        }

        uint pregapBytes = alcExtra.pregap * (sectorOffset + sectorSize + sectorSkip);
        var  fileOffset  = (long)alcTrack.startOffset;

        if(alcTrack.startOffset >= pregapBytes) fileOffset = (long)(alcTrack.startOffset - pregapBytes);

        _imageStream = _alcImage.GetDataForkStream();

        // Descriptors of discs mastered against the specification can point past the data that was dumped
        if(fileOffset + (long)((sectorAddress + length) * (sectorOffset + sectorSize + sectorSkip)) >
           _imageStream.Length)
            return ErrorNumber.SectorNotFound;

        uint   stride     = sectorOffset + sectorSize + sectorSkip;
        byte[] rawSectors = ReadStoredSectors(alcTrack.point, fileOffset, sectorAddress, length, stride);

        for(var i = 0; i < length; i++)
            Array.Copy(rawSectors, stride * i + sectorOffset, buffer, i * sectorSize, sectorSize);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectorLong(ulong            sectorAddress, bool negative, out byte[] buffer,
                                      out SectorStatus sectorStatus)
    {
        ErrorNumber errno = ReadSectorsLong(sectorAddress, false, 1, out buffer, out SectorStatus[] status);
        sectorStatus = status?.Length > 0 ? status[0] : SectorStatus.Dumped;

        return errno;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectorLong(ulong sectorAddress, uint track, out byte[] buffer, out SectorStatus sectorStatus)
    {
        ErrorNumber errno = ReadSectorsLong(sectorAddress, 1, track, out buffer, out SectorStatus[] status);
        sectorStatus = status?.Length > 0 ? status[0] : SectorStatus.Dumped;

        return errno;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectorsLong(ulong              sectorAddress, bool negative, uint length, out byte[] buffer,
                                       out SectorStatus[] sectorStatus)
    {
        buffer       = null;
        sectorStatus = null;

        if(negative) return ErrorNumber.NotSupported;

        foreach(KeyValuePair<uint, ulong> kvp in _offsetMap)
        {
            if(sectorAddress < kvp.Value) continue;

            foreach(Track alcTrack in _alcTracks.Values)
            {
                if(alcTrack.point != kvp.Key || !_alcTrackExtras.TryGetValue(alcTrack.point, out TrackExtra alcExtra))
                    continue;

                if(sectorAddress - kvp.Value >= alcExtra.sectors + alcExtra.pregap) continue;

                return ReadSectorsLong(sectorAddress - kvp.Value, length, kvp.Key, out buffer, out sectorStatus);
            }
        }

        return ErrorNumber.SectorNotFound;
    }

    /// <inheritdoc />
    public ErrorNumber ReadSectorsLong(ulong              sectorAddress, uint length, uint track, out byte[] buffer,
                                       out SectorStatus[] sectorStatus)
    {
        buffer       = null;
        sectorStatus = null;

        if(!_alcTracks.TryGetValue((int)track, out Track alcTrack) ||
           !_alcTrackExtras.TryGetValue((int)track, out TrackExtra alcExtra))
            return ErrorNumber.SectorNotFound;

        if(length + sectorAddress > alcExtra.sectors + alcExtra.pregap) return ErrorNumber.OutOfRange;

        sectorStatus = new SectorStatus[length];
        for(uint i = 0; i < length; i++) sectorStatus[i] = StatusOf(track, sectorAddress + i);

        uint sectorOffset;
        uint sectorSize;
        uint sectorSkip;

        switch(alcTrack.mode)
        {
            case TrackMode.Mode1:
            case TrackMode.Mode1Alt:
            case TrackMode.Mode2:
            case TrackMode.Mode2F1:
            case TrackMode.Mode2F1Alt:
            case TrackMode.Mode2F2:
            case TrackMode.Mode2F2Alt:
            case TrackMode.Audio:
            case TrackMode.AudioAlt:
            case TrackMode.DVD:
            {
                sectorOffset = 0;
                sectorSize   = alcTrack.sectorSize;
                sectorSkip   = 0;

                break;
            }

            default:
                return ErrorNumber.NotSupported;
        }

        if(alcTrack.subMode == SubchannelMode.Interleaved) sectorSkip = 96;

        buffer = new byte[sectorSize * length];

        if(alcTrack.point == 1 && alcExtra.pregap > 150)
        {
            if(sectorAddress + 150 < alcExtra.pregap) return ErrorNumber.NoError;

            sectorAddress -= alcExtra.pregap - 150;
        }

        uint pregapBytes = alcExtra.pregap * (sectorSize + sectorSkip);
        var  fileOffset  = (long)alcTrack.startOffset;

        if(alcTrack.startOffset >= pregapBytes) fileOffset = (long)(alcTrack.startOffset - pregapBytes);

        _imageStream = _alcImage.GetDataForkStream();

        // Descriptors of discs mastered against the specification can point past the data that was dumped
        if(fileOffset + (long)((sectorAddress + length) * (sectorSize + sectorSkip)) > _imageStream.Length)
            return ErrorNumber.SectorNotFound;

        uint   stride     = sectorSize + sectorSkip;
        byte[] rawSectors = ReadStoredSectors(alcTrack.point, fileOffset, sectorAddress, length, stride);

        for(var i = 0; i < length; i++) Array.Copy(rawSectors, stride * i, buffer, i * sectorSize, sectorSize);

        return ErrorNumber.NoError;
    }

    /// <inheritdoc />
    public List<CommonTypes.Structs.Track> GetSessionTracks(CommonTypes.Structs.Session session) =>
        Sessions.Contains(session) ? GetSessionTracks(session.Sequence) : null;

    /// <inheritdoc />
    public List<CommonTypes.Structs.Track> GetSessionTracks(ushort session)
    {
        return Tracks.Where(t => t.Session == session).OrderBy(static t => t.Sequence).ToList();
    }

#endregion
}