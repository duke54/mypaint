using System.Collections.Generic;
using ClipperLib;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class SelectionTextFormatTest
{
	[Test]
	public void ParsesDocumentedExample ()
	{
		var polygons = SelectionTextFormat.Parse ("""{ "polygonList": [ "3,4,9,4,9,19,3,19,3,4" ] }""");

		Assert.That (polygons, Is.Not.Null);
		Assert.That (polygons, Has.Count.EqualTo (1));
		Assert.That (polygons![0], Is.EqualTo (new IntPoint[] { new (3, 4), new (9, 4), new (9, 19), new (3, 19), new (3, 4) }));
	}

	[Test]
	public void RoundTrip ()
	{
		List<List<IntPoint>> polygons = [
			[new (0, 0), new (10, 0), new (10, 10), new (0, 0)],
			[new (20, 20), new (30, 20), new (30, 30), new (20, 30), new (20, 20)],
		];

		Assert.That (SelectionTextFormat.Parse (SelectionTextFormat.Serialize (polygons)), Is.EqualTo (polygons));
	}

	[Test]
	public void ClosesOpenPolygons ()
	{
		string text = SelectionTextFormat.Serialize ([[new (1, 2), new (3, 4), new (5, 6)]]);

		Assert.That (text, Does.Contain ("\"1,2,3,4,5,6,1,2\""));
	}

	[Test]
	[SetCulture ("de-DE")]
	public void DoesNotDependOnCulture ()
	{
		var polygons = SelectionTextFormat.Parse ("""{ "polygonList": [ "1.6,2,3,4,5,6" ] }""");

		Assert.That (polygons![0][0], Is.EqualTo (new IntPoint (2, 2)));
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
