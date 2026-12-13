// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : DecodeTest.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Aaru unit testing.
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
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aaru.CommonTypes;
using Aaru.CommonTypes.Enums;
using Aaru.CommonTypes.Interfaces;
using Aaru.CommonTypes.Structs;
using Aaru.Core;
using Aaru.Flux.Decoders;
using Aaru.Flux.Recovery;
using Aaru.Images;
using FluentAssertions;
using FluentAssertions.Execution;
using NUnit.Framework;

namespace Aaru.Tests.Images;

/// <summary>What decoding an image gave, track by track</summary>
/// <param name="Tracks">One line per track, in order: its address and what was read on it</param>
/// <param name="Good">Sectors read right, with their data, for comparing with a reference</param>
public sealed record DecodeResult(List<string> Tracks, List<byte[]> Good);

/// <summary>The expectations of an image, kept beside it</summary>
public sealed class DecodeSidecar
{
    /// <summary>Changes when what a line holds changes, making every sidecar stale</summary>
    public int Version { get; set; }
    /// <summary>Digest of every line</summary>
    public string Digest { get; set; }
    /// <summary>Tracks, sectors read right and errored, for people to read</summary>
    public string Summary { get; set; }
    /// <summary>One line per track</summary>
    public List<string> Tracks { get; set; }
}

/// <summary>
///     Decodes images and compares the result with the expectations beside each, as the filesystem tests do with
///     their contents: a fast path comparing one digest, a deep one (<c>AARU_TESTS_DEEP=1</c>, or the digest differing)
///     comparing track by track, and <see cref="Build" /> (<c>AARU_TESTS_BUILD=1</c>) writing the expectations. Where an
///     image has a sector reference in <see cref="ReferenceFolder" />, every sector read right must be in it.
/// </summary>
[Parallelizable(ParallelScope.Self)]
public abstract class DecodeTest
{
    const string DEEP_ENV       = "AARU_TESTS_DEEP";
    const string BUILD_ENV      = "AARU_TESTS_BUILD";
    const string SIDECAR_SUFFIX = ".decode.json";
    /// <summary>Version of the lines; raise it when they change</summary>
    const int VERSION = 1;

    static readonly JsonSerializerOptions _json = new()
    {
        WriteIndented = true
    };

    /// <summary>Folder of the images</summary>
    public abstract string DataFolder { get; }

    /// <summary>Folder of the sector references, named as the images</summary>
    public virtual string ReferenceFolder => Path.Combine(DataFolder, "raw");

    /// <summary>
    ///     Images whose reference is not a copy of the same disk as dumped, such as one made from another copy or cut
    ///     short: their sectors are not compared with it
    /// </summary>
    public virtual IEnumerable<string> InexactReferences => [];

    /// <summary>The images to test, paths relative to <see cref="DataFolder" /></summary>
    public abstract IEnumerable<string> Images();

    /// <summary>Decodes an image</summary>
    protected abstract DecodeResult Decode(string path);

    /// <summary>
    ///     Files of a set an image is made of, one per track, such as KryoFlux streams: where an image is a folder, the
    ///     first of them is opened
    /// </summary>
    protected virtual string SetPattern => null;

    /// <summary>The file to open for an image: itself, or the first file of its set</summary>
    protected string Resolve(string path) =>
        Directory.Exists(path) ? Directory.GetFiles(path, SetPattern ?? "*").Order().First() : path;

    /// <summary>Images of a folder: its files that match, or its sets, the folders holding files that match</summary>
    protected IEnumerable<string> Find(string pattern, bool sets = false) =>
        !Directory.Exists(DataFolder)
            ? []
            : sets
                ? Directory.GetDirectories(DataFolder, "*", SearchOption.AllDirectories)
                           .Where(d => Directory.GetFiles(d, pattern).Length > 0)
                           .Select(d => Path.GetRelativePath(DataFolder, d))
                           .Order()
                : Directory.GetFiles(DataFolder, pattern)
                           .Select(f => Path.GetFileName(f))
                           .Order();

    [OneTimeSetUp]
    public void InitTest() => PluginBase.Init();

    /// <summary>The decoders every image is decoded with</summary>
    protected static IRecoverableDecoder[] Decoders => [new IbmMfmDecoder(), new IbmFmDecoder(), new AmigaDecoder()];

    /// <summary>A short digest of bytes</summary>
    protected static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes))[..16];

    /// <summary>The line of a track: its sectors and what became of them, and a digest of those read right</summary>
    protected static string Line(string address, FloppyTrack track, bool recorded, ICollection<byte[]> good)
    {
        StringBuilder sectors = new();
        int           ok      = 0, errored = 0, weak = 0;

        foreach(FloppySectorInfo sector in track.Sectors)
        {
            if(sector.Status != SectorStatus.Dumped)
            {
                errored++;

                if((sector.Flags & FloppySectorFlags.Weak) != 0) weak++;

                continue;
            }

            ok++;
            byte[] data = track.Data.AsSpan((int)sector.Offset, (int)sector.Length).ToArray();
            good.Add(data);

            sectors.Append($"{sector.IdCylinder}/{sector.IdHead}/{sector.IdSector}/{sector.IdSizeCode}" +
                           $"#{sector.TwinIndex}:{Hash(data)};");
        }

        return $"{address} {(recorded ? "recorded" : "unformatted")} good={ok} errored={errored} weak={weak} " +
               $"sectors={Hash(Encoding.ASCII.GetBytes(sectors.ToString()))}";
    }

    static string SidecarPath(string image) => image.TrimEnd('/') + SIDECAR_SUFFIX;

    static string Digest(IEnumerable<string> lines) => Hash(Encoding.UTF8.GetBytes(string.Join('\n', lines)));

    /// <summary>The sector reference of an image, as its data in blocks of every size the sectors have</summary>
    HashSet<string> Reference(string image, IEnumerable<int> sizes)
    {
        if(!Directory.Exists(ReferenceFolder)) return null;

        string name = Path.GetFileName(image.TrimEnd('/'));

        if(name.EndsWith(".lz", StringComparison.Ordinal)) name = name[..^3];

        name = Path.GetFileNameWithoutExtension(name);

        string reference = Directory.GetFiles(ReferenceFolder, name + ".*")
                                    .FirstOrDefault(static f => !f.Contains(".woz") && !f.Contains(".decode."));

        if(reference is null) return null;

        HashSet<string> blocks = [];
        IFilter         filter = PluginRegister.Singleton.GetFilter(reference);

        IBaseImage format = ImageFormat.Detect(filter);

        // Raw sector images are cut by the sizes of the sectors read; others read through their plugin. A raw image
        // read through its plugin gives one sector size, which is wrong for disks of other sizes (BBC DFS, XDF).
        if(format is ZZZRawImage            ||
           reference.Contains(".img")       ||
           reference.Contains(".st.")       ||
           reference.EndsWith(".st")        ||
           reference.Contains(".d64")       ||
           reference.Contains(".adf"))
        {
            Stream stream = filter.GetDataForkStream();
            stream.Position = 0;
            byte[] all = new byte[stream.Length];
            stream.ReadExactly(all);

            // A sector need not start at a multiple of its own size: 2M lays its 2 KiB sectors at 512-byte steps.
            // Every size is taken at every 128 bytes, the smallest sector there is.
            foreach(int size in sizes.Distinct().Where(static s => s > 0))
            {
                for(int o = 0; o + size <= all.Length; o += 128) blocks.Add(Hash(all.AsSpan(o, size)));
            }

            return blocks;
        }

        if(format is not IMediaImage media || media.Open(filter) != ErrorNumber.NoError) return null;

        for(ulong s = 0; s < media.Info.Sectors; s++)
        {
            if(media.ReadSector(s, false, out byte[] data, out _) == ErrorNumber.NoError) blocks.Add(Hash(data));
        }

        return blocks;
    }

    [Test]
    public void Decodes()
    {
        bool deep = Environment.GetEnvironmentVariable(DEEP_ENV) == "1";

        using(new AssertionScope())
        {
            foreach(string relative in Images())
            {
                string image   = Path.Combine(DataFolder, relative);
                string sidecar = SidecarPath(image);

                File.Exists(sidecar).Should().BeTrue($"{sidecar} must exist; write it with {BUILD_ENV}=1");

                if(!File.Exists(sidecar)) continue;

                DecodeSidecar expected = JsonSerializer.Deserialize<DecodeSidecar>(File.ReadAllText(sidecar), _json);
                expected!.Version.Should().Be(VERSION, $"{sidecar} is stale; write it again with {BUILD_ENV}=1");

                DecodeResult result = Decode(image);

                if(deep || Digest(result.Tracks) != expected.Digest)
                {
                    for(int t = 0; t < Math.Max(result.Tracks.Count, expected.Tracks.Count); t++)
                    {
                        string got  = t < result.Tracks.Count ? result.Tracks[t] : "(none)";
                        string want = t < expected.Tracks.Count ? expected.Tracks[t] : "(none)";

                        got.Should().Be(want, $"track {t} of {relative}");
                    }
                }

                if(InexactReferences.Contains(relative)) continue;

                HashSet<string> reference = Reference(image, result.Good.Select(static g => g.Length));

                if(reference is null) continue;

                List<int> missing = result.Good.Select((g, i) => (g, i))
                                          .Where(x => !reference.Contains(Hash(x.g)))
                                          .Select(static x => x.i)
                                          .ToList();

                missing.Should()
                       .BeEmpty($"every sector of {relative} read right must be in its reference; " +
                                $"{missing.Count} of {result.Good.Count} are not, sizes " +
                                string.Join(",", missing.Select(m => result.Good[m].Length).Distinct()));
            }
        }
    }

    /// <summary>
    ///     Writes the expectations of every image. Not a test: run per fixture with AARU_TESTS_BUILD=1, e.g.
    ///     AARU_TESTS_BUILD=1 dotnet test --filter FullyQualifiedName~Images.Decoding.SuperCardPro
    /// </summary>
    [Test]
    public void Build()
    {
        if(Environment.GetEnvironmentVariable(BUILD_ENV) != "1")
            Assert.Ignore($"Not a test. Set {BUILD_ENV}=1 to regenerate expectation files.");

        List<string> mismatches = [];

        foreach(string relative in Images())
        {
            string       image = Path.Combine(DataFolder, relative);
            DecodeResult result;

            // An image that cannot be decoded is reported with the rest, not stopping them
            try
            {
                result = Decode(image);
            }
            catch(Exception ex)
            {
                mismatches.Add($"{relative}: {ex}");

                continue;
            }

            int good    = result.Tracks.Sum(static l => Count(l, "good="));
            int errored = result.Tracks.Sum(static l => Count(l, "errored="));

            DecodeSidecar sidecar = new()
            {
                Version = VERSION,
                Digest  = Digest(result.Tracks),
                Summary = $"{result.Tracks.Count} tracks, {good} sectors read right, {errored} errored",
                Tracks  = result.Tracks
            };

            File.WriteAllText(SidecarPath(image), JsonSerializer.Serialize(sidecar, _json));

            // The references are checked here too, so a mismatch shows without decoding everything again
            if(InexactReferences.Contains(relative)) continue;

            HashSet<string> reference = Reference(image, result.Good.Select(static g => g.Length));

            if(reference is null) continue;

            int missing = result.Good.Count(g => !reference.Contains(Hash(g)));

            if(missing > 0) mismatches.Add($"{relative}: {missing} of {result.Good.Count} not in its reference");
        }

        mismatches.Should().BeEmpty("every image must decode, and every sector read right be in its reference");
    }

    static int Count(string line, string field)
    {
        int at = line.IndexOf(field, StringComparison.Ordinal);

        if(at < 0) return 0;

        at += field.Length;
        int end = line.IndexOf(' ', at);

        return int.Parse(end < 0 ? line[at..] : line[at..end]);
    }
}