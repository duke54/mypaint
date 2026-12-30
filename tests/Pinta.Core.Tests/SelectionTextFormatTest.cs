using System.Collections.Generic;
using ClipperLib;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class SelectionTextFormatTest
{
	private static IntPoint P (double x, double y)
		=> DocumentSelection.CreatePolygonPoint (x, y);

	[Test]
	public void ParsesDocumentedExample ()
	{
		var polygons = SelectionTextFormat.Parse ("""{ "polygonList": [ "3,4,9,4,9,19,3,19,3,4" ] }""");

		Assert.That (polygons, Is.Not.Null);
		Assert.That (polygons, Has.Count.EqualTo (1));
		Assert.That (polygons![0], Is.EqualTo (new[] { P (3, 4), P (9, 4), P (9, 19), P (3, 19), P (3, 4) }));
	}

	[Test]
	public void RoundTrip ()
	{
		List<List<IntPoint>> polygons = [
			[P (0, 0), P (10, 0), P (10, 10), P (0, 0)],
			[P (20.25, 20), P (30, 20.7), P (30, 30), P (20, 30.123), P (20.25, 20)],
		];

		Assert.That (SelectionTextFormat.Parse (SelectionTextFormat.Serialize (polygons)), Is.EqualTo (polygons));
	}

	[Test]
	public void ClosesOpenPolygons ()
	{
		string text = SelectionTextFormat.Serialize ([[P (1, 2), P (3, 4.5), P (5, 6)]]);

		Assert.That (text, Does.Contain ("\"1,2,3,4.5,5,6,1,2\""));
	}

	[Test]
	[SetCulture ("de-DE")]
	public void DoesNotDependOnCulture ()
	{
		Assert.That (SelectionTextFormat.Serialize ([[P (0.5, 0), P (3, 0), P (3, 3)]]), Does.Contain ("\"0.5,0,3,0,3,3,0.5,0\""));

		var polygons = SelectionTextFormat.Parse ("""{ "polygonList": [ "1.6,2,3,4,5,6" ] }""");

		Assert.That (polygons![0][0], Is.EqualTo (P (1.6, 2)));
	}

	[TestCase (null)]
	[TestCase ("")]
	[TestCase ("Some text")]
	[TestCase ("[]")]
	[TestCase ("{}")]
	[TestCase ("""{ "polygonList": 5 }""")]
	[TestCase ("""{ "polygonList": [] }""")]
	[TestCase ("""{ "polygonList": [ 5 ] }""")]
	[TestCase ("""{ "polygonList": [ "1,2,3,4" ] }""")]
	[TestCase ("""{ "polygonList": [ "1,2,3,4,5,6,7" ] }""")]
	[TestCase ("""{ "polygonList": [ "1,2,3,4,5,x" ] }""")]
	[TestCase ("""{ "polygonList": [ "1,2,3,4,5,NaN" ] }""")]
	[TestCase ("""{ "polygonList": [ "1,2,3,4,5,1e300" ] }""")]
	public void RejectsOtherText (string? text)
	{
		Assert.That (SelectionTextFormat.Parse (text), Is.Null);
	}
}
