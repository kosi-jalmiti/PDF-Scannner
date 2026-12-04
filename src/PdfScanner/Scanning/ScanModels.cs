using System;

namespace PdfScanner.Scanning;

/// <summary>Colour depth requested from the scanner.</summary>
public enum ColorMode
{
    Color = 3,      // WIA_DATA_COLOR
    Grayscale = 2,  // WIA_DATA_GRAYSCALE
    BlackAndWhite = 0, // WIA_DATA_THRESHOLD
}

/// <summary>Where the paper is fed from.</summary>
public enum PaperSource
{
    Auto,
    Flatbed,
    Feeder,
}

public enum PageSizePreset
{
    Auto,
    Letter,
    Legal,
    A4,
}

public sealed class ScannerInfo
{
    public required string Id { get; init; }
    public required string Name { get; init; }

    public override string ToString() => Name;
}

public sealed class ScanRequest
{
    public string? DeviceId { get; set; }
    public int Dpi { get; set; } = 300;
    public ColorMode ColorMode { get; set; } = ColorMode.Color;
    public PaperSource Source { get; set; } = PaperSource.Auto;
    public bool Duplex { get; set; }
    public PageSizePreset PageSize { get; set; } = PageSizePreset.Auto;

    /// <summary>-1000..1000, 0 = leave at the driver default.</summary>
    public int Brightness { get; set; }

    /// <summary>-1000..1000, 0 = leave at the driver default.</summary>
    public int Contrast { get; set; }

    /// <summary>Safety cap so a misbehaving feeder cannot loop forever.</summary>
    public int MaxPages { get; set; } = 250;
}

public sealed class ScanProgress
{
    public int PagesCaptured { get; init; }
    public string Message { get; init; } = string.Empty;
}

/// <summary>A friendly, user-presentable scanning failure.</summary>
public sealed class ScanException : Exception
{
    public ScanException(string message, Exception? inner = null) : base(message, inner) { }
}
