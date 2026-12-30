using System;

namespace Pinta.Core;

/// <summary>
/// An image can't be saved with the chosen options. The message is shown to the user.
/// </summary>
public sealed class UnsuitableImageException (string message) : Exception (message);
