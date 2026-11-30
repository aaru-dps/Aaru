using Aaru.CommonTypes.AaruMetadata;
using Aaru.CommonTypes.Structs;
using System;
using System.Collections.Generic;
using Track = Aaru.CommonTypes.Structs.Track;
using Partition = Aaru.CommonTypes.Partition;

namespace Aaru.Images;

public partial class Cso
{
    #region IOpticalMediaImage Members

    private string _name = string.Empty;
    private string _format = string.Empty;

    /// <inheritdoc />
    // ReSharper disable once ConvertToAutoProperty
    public ImageInfo Info => _imageInfo;

    /// <inheritdoc />
    public string Name => _name;

    /// <inheritdoc />
    public Guid Id => new("B4E9E655-8B6D-4957-A0B0-95DE9A637548");

    /// <inheritdoc />
    public string Author => Authors.RicardoEscobar;

    /// <inheritdoc />
    public string Format => _format;

    /// <inheritdoc />
    public List<Partition> Partitions { get; private set; }

    /// <inheritdoc />
    public List<Track> Tracks { get; private set; }

    /// <inheritdoc />
    public List<Session> Sessions { get; private set; }

    /// <inheritdoc />
    public List<DumpHardware> DumpHardware => null;

    /// <inheritdoc />
    public Metadata AaruMetadata => null;

    #endregion
}