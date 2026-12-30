using System;
using System.Linq;
using NUnit.Framework;
using Pinta.Tools;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class ToolDefaultsTest
{
	private static ToolOption GetOption (string id)
		=> ToolDefaults.Options.Single (option => option.Id == id);

	[Test]
	public void OptionsAreConsistent ()
	{
		foreach (ToolOption option in ToolDefaults.Options) {

			Assert.That (option.SettingKeys, Is.Not.Empty, option.Id);

			switch (option.Kind) {
				case ToolOptionKind.Choice:
					Assert.That (option.Choices.Select (c => (object) c.Value), Does.Contain (option.FactoryDefault), option.Id);
					break;
				case ToolOptionKind.Number:
					Assert.That (option.FactoryDefault, Is.InRange (option.Minimum, option.Maximum), option.Id);
					break;
				case ToolOptionKind.Switch:
					Assert.That (option.FactoryDefault, Is.TypeOf<bool> (), option.Id);
					break;
				default:
					Assert.That (option.FactoryDefault, Is.TypeOf<string> (), option.Id);
					break;
			}
		}

		string[] ids = ToolDefaults.Options.Select (option => option.Id).ToArray ();
		string[] keys = ToolDefaults.Options.SelectMany (option => option.SettingKeys).ToArray ();
		Assert.That (ids, Is.Unique);
		Assert.That (keys, Is.Unique);
	}

	[Test]
	public void ApplyCopiesDefaultsToAllTools ()
	{
		MockSettings settings = new ();
		settings.PutSetting ("paintbrushtool-brush-width", 99); // From the previous session

		ToolDefaults.SetDefault (settings, GetOption ("brush-width"), 7);
		ToolDefaults.Apply (settings);

		Assert.That (settings.GetSetting ("paintbrushtool-brush-width", 0), Is.EqualTo (7));
		Assert.That (settings.GetSetting ("rectangletool-brush-width", 0), Is.EqualTo (7));
		Assert.That (settings.GetSetting ("text-font", string.Empty), Is.EqualTo ("Sans 12"));
	}

	[Test]
	public void LoadFromToolBarPrefersCurrentTool ()
	{
		MockSettings settings = new ();
		settings.PutSetting ("paintbrushtool-brush-width", 5);
		settings.PutSetting ("recolor-tolerance", 30);

		ToolDefaults.LoadFromToolBar (settings, currentTool: null);
		Assert.That (ToolDefaults.GetDefault<int> (settings, GetOption ("brush-width")), Is.EqualTo (5));

		ToolDefaults.Reset (settings);
		Assert.That (ToolDefaults.GetDefault<int> (settings, GetOption ("brush-width")), Is.EqualTo (BaseTool.DEFAULT_BRUSH_WIDTH));
		Assert.That (ToolDefaults.GetDefaultTool (settings), Is.EqualTo (ToolDefaults.FactoryDefaultTool));
	}

	[Test]
	public void ValuesOfWrongTypeAreIgnored ()
	{
		MockSettings settings = new ();
		ToolOption width = GetOption ("brush-width");

		settings.PutSetting (width.DefaultKey, "wide");

		Assert.That (ToolDefaults.GetDefault<int> (settings, width), Is.EqualTo (BaseTool.DEFAULT_BRUSH_WIDTH));
		Assert.Throws<ArgumentException> (() => ToolDefaults.SetDefault (settings, width, "wide"));
	}
}
