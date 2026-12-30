// 
// TgaExporter.cs
//  
// Author:
//       Maia Kozheva <sikon@ubuntu.com>
// 
// Copyright (c) 2010 Maia Kozheva <sikon@ubuntu.com>
// 
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
// 
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
// 
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.
//
// Portions of the code originate from:
//
/////////////////////////////////////////////////////////////////////////////////
// Paint.NET                                                                   //
// Copyright (C) dotPDN LLC, Rick Brewster, Tom Jackson, and contributors.     //
// Portions Copyright (C) Microsoft Corporation. All Rights Reserved.          //
// See license-pdn.txt for full licensing and attribution details.             //
//                                                                             //
// Ported to Pinta by: Maia Kozheva <sikon@ubuntu.com>                         //
/////////////////////////////////////////////////////////////////////////////////

using System;
using System.Collections.Immutable;
using System.IO;
using System.Threading;
using Cairo;

namespace Pinta.Core;

public sealed class TgaExporter : ConfigurableExporter
{
	private record struct TgaHeader (
		byte idLength,      // Image ID Field Length
		byte cmapType,      // Color Map Type
		byte imageType,     // Image Type
		ushort cmapIndex,   // First Entry Index
		ushort cmapLength,  // Color Map Length
		byte cmapEntrySize, // Color Map Entry Size
		ushort xOrigin,     // X-origin of Image
		ushort yOrigin,     // Y-origin of Image
		ushort imageWidth,  // Image Width
		ushort imageHeight, // Image Height
		byte pixelDepth,    // Pixel Depth
		byte imageDesc)     // Image Descriptor
	{
		public readonly void WriteTo (BinaryWriter output)
		{
			output.Write (idLength);
			output.Write (cmapType);
			output.Write (imageType);

			output.Write (cmapIndex);
			output.Write (cmapLength);
			output.Write (cmapEntrySize);

			output.Write (xOrigin);
			output.Write (yOrigin);
			output.Write (imageWidth);
			output.Write (imageHeight);
			output.Write (pixelDepth);
			output.Write (imageDesc);
		}
	}

	/// <summary>
	/// The image ID field contents. It is important for this field to be non-empty, since
	/// GDK incorrectly identifies the mime type as image/x-win-bitmap if the idLength
	/// value is 0 (see bug #987641).
	/// </summary>
	private static ReadOnlySpan<byte> ImageIdField => "Peters Paint"u8;

	internal const string BIT_DEPTH = "bit-depth";
	internal const string COMPRESS = "compress";

	// The order of the choices for the bit depth. 0 stands for automatic.
	private static readonly ImmutableArray<int> bit_depths = [0, 32, 24];

	private const byte UNCOMPRESSED_RGB = 2;
	private const byte RUN_LENGTH_ENCODED_RGB = 10;

	/// <summary>
	/// The largest number of pixels in a packet of a compressed file.
	/// </summary>
	private const int MAXIMUM_PACKET_LENGTH = 128;

	public override string Id => "tga";

	public override ImmutableArray<SaveOption> Options { get; } = [
		new () {
			Id = BIT_DEPTH,
			Kind = SaveOptionKind.Choice,
			Label = Translations.GetString ("Bit Depth"),
			Description = Translations.GetString ("Auto-detect chooses the smallest bit depth that doesn't change the image."),
			Default = 0,
			Choices = [
				Translations.GetString ("Auto-detect"),
				Translations.GetString ("32-bit"),
				Translations.GetString ("24-bit"),
			],
		},
		new () {
			Id = COMPRESS,
			Kind = SaveOptionKind.Switch,
			Label = Translations.GetString ("Compress (RLE)"),
			Default = 1,
		},
	];

	public override EncodedImage Encode (ImageSurface image, SaveOptions options, CancellationToken cancellation = default)
	{
		if (image.Width > ushort.MaxValue || image.Height > ushort.MaxValue)
			throw new ArgumentException (Translations.GetString ("The width and the height of a TGA image can't be larger than {0} pixels.", ushort.MaxValue));

		bool compress = options.IsOn (COMPRESS);
		int bitDepth = bit_depths[options[BIT_DEPTH]];

		if (bitDepth == 0)
			bitDepth = PixelConversion.IsOpaque (image) ? 24 : 32;

		bool hasAlpha = bitDepth == 32;
		ColorBgra[] pixels = hasAlpha ? PixelConversion.ToStraightAlpha (image) : PixelConversion.ToOpaque (image);

		using MemoryStream stream = new ();
		using BinaryWriter writer = new (stream);

		TgaHeader header = new (
			idLength: (byte) ImageIdField.Length,
			cmapType: 0,
			imageType: compress ? RUN_LENGTH_ENCODED_RGB : UNCOMPRESSED_RGB,
			cmapIndex: 0,
			cmapLength: 0,
			cmapEntrySize: 0,
			xOrigin: 0,
			yOrigin: 0,
			imageWidth: (ushort) image.Width,
			imageHeight: (ushort) image.Height,
			pixelDepth: (byte) bitDepth,
			imageDesc: (byte) (hasAlpha ? 8 : 0)); // Number of alpha bits. The origin is at the lower left.

		header.WriteTo (writer);
		writer.Write (ImageIdField);

		for (int y = image.Height - 1; y >= 0; y--) {

			cancellation.ThrowIfCancellationRequested ();

			ReadOnlySpan<ColorBgra> row = pixels.AsSpan (y * image.Width, image.Width);

			if (compress)
				WriteCompressedRow (writer, row, hasAlpha);
			else
				WritePixels (writer, row, hasAlpha);
		}

		writer.Flush ();

		return new EncodedImage (
			stream.ToArray (),
			hasAlpha ? image.GetReadOnlyPixelData ().ToArray () : pixels);
	}

	private static void WritePixels (BinaryWriter writer, ReadOnlySpan<ColorBgra> pixels, bool hasAlpha)
	{
		foreach (ColorBgra pixel in pixels) {

			writer.Write (pixel.B);
			writer.Write (pixel.G);
			writer.Write (pixel.R);

			if (hasAlpha)
				writer.Write (pixel.A);
		}
	}

	/// <summary>
	/// Equal pixels are written as a single pixel with the number of repetitions.
	/// The highest bit of the first byte of a packet distinguishes them from other pixels.
	/// </summary>
	private static void WriteCompressedRow (BinaryWriter writer, ReadOnlySpan<ColorBgra> row, bool hasAlpha)
	{
		while (!row.IsEmpty) {

			int equalPixels = CountEqualPixels (row);

			if (equalPixels > 1) {
				writer.Write ((byte) (0x80 | equalPixels - 1));
				WritePixels (writer, row[..1], hasAlpha);
				row = row[equalPixels..];
				continue;
			}

			int differentPixels = 1;

			while (
				differentPixels < Math.Min (row.Length, MAXIMUM_PACKET_LENGTH)
				&& CountEqualPixels (row[differentPixels..]) == 1)
				differentPixels++;

			writer.Write ((byte) (differentPixels - 1));
			WritePixels (writer, row[..differentPixels], hasAlpha);
			row = row[differentPixels..];
		}
	}

	private static int CountEqualPixels (ReadOnlySpan<ColorBgra> row)
	{
		int result = 1;

		while (result < Math.Min (row.Length, MAXIMUM_PACKET_LENGTH) && row[result] == row[0])
			result++;

		return result;
	}
}
