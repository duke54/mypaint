using System.Globalization;
using NUnit.Framework;

namespace Pinta.Core.Tests;

[TestFixture]
internal sealed class TranslationsTest
{
	[TestCase ("en", true)]
	[TestCase ("en-US", true)]
	[TestCase ("en-GB", true)]
	[TestCase ("de-AT", true)]
	[TestCase ("pt-BR", true)]
	[TestCase ("pt-PT", false)]
	[TestCase ("fr", false)]
	public void HasTranslation (string culture, bool expected)
	{
		string[] available = ["de", "en_GB", "pt_BR"];
		Assert.That (Translations.HasTranslation (CultureInfo.GetCultureInfo (culture), available), Is.EqualTo (expected));
	}

	[Test]
	public void EnglishNeedsNoTranslation ()
	{
		Assert.That (Translations.HasTranslation (CultureInfo.GetCultureInfo ("en-US"), []), Is.True);
		Assert.That (Translations.HasTranslation (CultureInfo.InvariantCulture, []), Is.False);
	}
}
