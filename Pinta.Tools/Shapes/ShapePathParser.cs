using System;
using System.Globalization;
using Cairo;
using Pinta.Core;

namespace Pinta.Tools;

/// <summary>
/// Reads the short text form of a path that is used in XAML and SVG files, such as "M 0,0 L 10,0 10,10 Z".
/// Uppercase commands have absolute coordinates, and lowercase commands are relative to the previous point.
/// </summary>
public static class ShapePathParser
{
	private enum CurveKind { None, Cubic, Quadratic }

	/// <exception cref="FormatException">The text is not a valid path.</exception>
	public static ShapePath Parse (string text)
	{
		Reader reader = new (text);
		ShapePathBuilder builder = new ();

		// In XAML files, the fill rule is optional and is placed at the beginning.
		FillRule fillRule = FillRule.EvenOdd;

		if (reader.TryReadCommand () is char first) {
			if (char.ToUpperInvariant (first) == 'F')
				fillRule = reader.ReadFlag () ? FillRule.Winding : FillRule.EvenOdd;
			else
				reader.UndoCommand ();
		}

		PointD lastControl = PointD.Zero;
		CurveKind lastCurve = CurveKind.None;
		bool hasStarted = false;

		while (reader.TryReadCommand () is char command) {

			bool isRelative = char.IsLower (command);
			char kind = char.ToUpperInvariant (command);

			if (!hasStarted && kind != 'M')
				throw new FormatException ("The path does not begin with a start point.");

			hasStarted = true;

			if (kind == 'Z') {
				builder.Close ();
				lastCurve = CurveKind.None;
				continue;
			}

			bool isFirst = true;

			// A command can be followed by the values for several segments.
			while (isFirst || reader.HasNumber ()) {

				PointD current = builder.CurrentPoint;
				PointD origin = isRelative ? current : PointD.Zero;
				PointD ReadPoint () => origin + new PointD (reader.ReadNumber (), reader.ReadNumber ());

				CurveKind curve = CurveKind.None;

				switch (kind) {
					case 'M':
						if (isFirst)
							builder.MoveTo (ReadPoint ());
						else
							builder.LineTo (ReadPoint ());
						break;

					case 'L':
						builder.LineTo (ReadPoint ());
						break;

					case 'H':
						builder.LineTo (current with { X = origin.X + reader.ReadNumber () });
						break;

					case 'V':
						builder.LineTo (current with { Y = origin.Y + reader.ReadNumber () });
						break;

					case 'C':
					case 'S': {
							PointD control1 =
								kind == 'C' ? ReadPoint ()
								: lastCurve == CurveKind.Cubic ? current + (current - lastControl)
								: current;
							PointD control2 = ReadPoint ();
							builder.CurveTo (control1, control2, ReadPoint ());
							lastControl = control2;
							curve = CurveKind.Cubic;
							break;
						}

					case 'Q':
					case 'T': {
							PointD control =
								kind == 'Q' ? ReadPoint ()
								: lastCurve == CurveKind.Quadratic ? current + (current - lastControl)
								: current;
							builder.QuadraticCurveTo (control, ReadPoint ());
							lastControl = control;
							curve = CurveKind.Quadratic;
							break;
						}

					case 'A': {
							double radiusX = reader.ReadNumber ();
							double radiusY = reader.ReadNumber ();
							double rotation = reader.ReadNumber ();
							bool isLargeArc = reader.ReadFlag ();
							bool isClockwise = reader.ReadFlag ();
							builder.ArcTo (radiusX, radiusY, rotation, isLargeArc, isClockwise, ReadPoint ());
							break;
						}

					default:
						throw new FormatException ($"The path contains the unknown command '{command}'.");
				}

				lastCurve = curve;
				isFirst = false;
			}
		}

		reader.EnsureEnd ();

		return builder.Build (fillRule);
	}

	/// <summary>
	/// Reads a list of numbers that are separated by spaces or commas.
	/// </summary>
	/// <exception cref="FormatException">The text contains anything else.</exception>
	public static double[] ParseNumbers (string text)
	{
		Reader reader = new (text);
		System.Collections.Generic.List<double> result = [];

		while (reader.HasNumber ())
			result.Add (reader.ReadNumber ());

		reader.EnsureEnd ();

		return [.. result];
	}

	private sealed class Reader (string text)
	{
		private int position = 0;

		private char? Current => position < text.Length ? text[position] : null;

		private void SkipSeparators ()
		{
			while (Current is char c && (char.IsWhiteSpace (c) || c == ','))
				position++;
		}

		public char? TryReadCommand ()
		{
			SkipSeparators ();

			if (Current is not char c || !char.IsAsciiLetter (c))
				return null;

			position++;
			return c;
		}

		public void UndoCommand () => position--;

		public bool HasNumber ()
		{
			SkipSeparators ();
			return Current is char c && (char.IsAsciiDigit (c) || c is '+' or '-' or '.');
		}

		/// <summary>
		/// Flags can directly be followed by the next value, for example "01-5".
		/// </summary>
		public bool ReadFlag ()
		{
			SkipSeparators ();

			if (Current is not ('0' or '1'))
				throw CreateException ();

			return text[position++] == '1';
		}

		public double ReadNumber ()
		{
			SkipSeparators ();

			int start = position;

			SkipSign ();
			SkipDigits ();

			if (Current == '.') {
				position++;
				SkipDigits ();
			}

			if (Current is 'e' or 'E') {
				position++;
				SkipSign ();
				SkipDigits ();
			}

			if (!double.TryParse (text.AsSpan (start, position - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double result) || !double.IsFinite (result)) {
				position = start;
				throw CreateException ();
			}

			return result;
		}

		public void EnsureEnd ()
		{
			SkipSeparators ();

			if (Current is not null)
				throw CreateException ();
		}

		private void SkipSign ()
		{
			if (Current is '+' or '-')
				position++;
		}

		private void SkipDigits ()
		{
			while (Current is char c && char.IsAsciiDigit (c))
				position++;
		}

		private FormatException CreateException ()
			=> new (Current is char c
				? $"The path contains the unexpected character '{c}' at position {position + 1}."
				: "The path ends unexpectedly.");
	}
}
