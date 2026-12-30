using System;
using System.Globalization;

namespace Pinta.Core;

public enum LengthUnit
{
	Inch,
	Centimeter,
}

/// <summary>
/// The number of pixels per inch or centimeter of a printed image. It doesn't change the pixels of the image.
/// </summary>
public readonly record struct ImageResolution (double Value, LengthUnit Unit)
{
	public const double CENTIMETERS_PER_INCH = 2.54;

	/// <summary>
	/// This is used for new images, and for files without this information.
	/// </summary>
	public static ImageResolution Default { get; } = new (96, LengthUnit.Inch);

	public const double MINIMUM = 0.01;
	public const double MAXIMUM = 65535;

	public bool IsValid => Value is >= MINIMUM and <= MAXIMUM;

	public ImageResolution ConvertTo (LengthUnit unit)
		=> new (GetPixelsPer (unit), unit);

	/// <summary>
	/// Formats a length for the user interface.
	/// </summary>
	/// <param name="unit">null for pixels</param>
	public string FormatLength (double pixels, LengthUnit? unit)
		=> unit is LengthUnit value
			? (pixels / GetPixelsPer (value)).ToString ("0.00", CultureInfo.CurrentCulture)
			: pixels.ToString ("0", CultureInfo.CurrentCulture);

	public double GetPixelsPer (LengthUnit unit)
		=> (Unit, unit) switch {
			(LengthUnit.Inch, LengthUnit.Centimeter) => Value / CENTIMETERS_PER_INCH,
			(LengthUnit.Centimeter, LengthUnit.Inch) => Value * CENTIMETERS_PER_INCH,
			_ => Value,
		};

	/// <summary>
	/// Many files contain a rounded number of pixels per meter. The result is the resolution that was probably meant.
	/// </summary>
	/// <returns>Null if the number is not valid</returns>
	public static ImageResolution? FromPixelsPerMeter (double pixelsPerMeter)
	{
		// The rounded number differs by half a pixel per meter, and a bit more if it was cut off.
		const double TOLERANCE = 0.026;

		double pixelsPerInch = pixelsPerMeter * CENTIMETERS_PER_INCH / 100;
		double rounded = Math.Round (pixelsPerInch);

		ImageResolution result = new (
			Math.Abs (rounded - pixelsPerInch) <= TOLERANCE ? rounded : Math.Round (pixelsPerInch, 2),
			LengthUnit.Inch);

		return result.IsValid ? result : null;
	}

	public double PixelsPerMeter => 100 * GetPixelsPer (LengthUnit.Centimeter);
}
