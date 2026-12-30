namespace Pinta.Core;

/// <summary>
/// Describes how the pixels of a DDS file are converted to its format.
/// </summary>
/// <param name="Bc7Partitions">How many divisions of the blocks are tried for BC7</param>
/// <param name="IsPerceptual">
/// Whether differences of the colors count as much as they are visible. The eye is most sensitive to green, and least to blue.
/// This only affects the colors of BC1 to BC3.
/// </param>
/// <param name="HasDithering">
/// Whether the errors of pixels are compensated by their neighbors. This only affects the colors of BC1 to BC3,
/// and of formats with less than 8 bits per channel.
/// </param>
internal readonly record struct DdsEncodingOptions (int Bc7Partitions = 0, bool IsPerceptual = false, bool HasDithering = false);
