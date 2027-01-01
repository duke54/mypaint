//
// TranslationManager.cs
//
// Author:
//       Jonathan Pobst <monkey@jpobst.com>
//
// Copyright (c) 2010 Jonathan Pobst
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

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NGettext;

namespace Pinta.Core;

public static class Translations
{
	private static ICatalog? catalog;

	/// <summary>
	/// Overrides the language of the system. This must be called before <see cref="Init"/>.
	/// </summary>
	/// <param name="language">Language code as used by gettext, such as "de" or "pt_BR".</param>
	public static void SetLanguage (string language)
	{
		CultureInfo culture = CultureInfo.GetCultureInfo (language.Replace ('_', '-'));
		CultureInfo.CurrentUICulture = culture;
		CultureInfo.DefaultThreadCurrentUICulture = culture;

		// The native version of gettext gives this variable precedence over LANG.
		GLib.Module.Initialize ();
		GLib.Functions.Setenv ("LANGUAGE", language, overwrite: true);
	}

	/// <summary>
	/// Lists the codes of the languages that have a compiled translation.
	/// </summary>
	public static IReadOnlyList<string> GetAvailableLanguages (string domain, string localeDir)
	{
		if (!Directory.Exists (localeDir))
			return [];

		return Directory.EnumerateDirectories (localeDir)
			.Where (dir => File.Exists (Path.Combine (dir, "LC_MESSAGES", $"{domain}.mo")))
			.Select (dir => Path.GetFileName (dir))
			.Order (StringComparer.Ordinal)
			.ToArray ();
	}

	/// <summary>
	/// Returns whether the interface can be shown in the language of this culture. This is always
	/// the case for English, which is the language of the texts in the source code.
	/// </summary>
	/// <param name="availableLanguages">Result of <see cref="GetAvailableLanguages"/></param>
	public static bool HasTranslation (CultureInfo culture, IReadOnlyList<string> availableLanguages)
	{
		string language = culture.TwoLetterISOLanguageName;
		return language == "en"
			|| availableLanguages.Contains (language)
			|| availableLanguages.Contains (culture.Name.Replace ('-', '_'));
	}

	/// <summary>
	/// Returns the name of a language in that language, such as "Deutsch" for "de".
	/// </summary>
	public static string GetLanguageName (string language)
	{
		try {
			CultureInfo culture = CultureInfo.GetCultureInfo (language.Replace ('_', '-'));
			string name = culture.NativeName;
			return name.Length > 0 ? culture.TextInfo.ToUpper (name[0]) + name[1..] : language;
		} catch (CultureNotFoundException) {
			return language;
		}
	}

	public static void Init (string domain, string locale_dir)
	{
		// Without a translation, the application is in English. Then GTK has to use English as well,
		// otherwise its dialogs would be in a different language than the rest of the interface.
		if (!HasTranslation (CultureInfo.CurrentUICulture, GetAvailableLanguages (domain, locale_dir)))
			SetLanguage ("en");

		CultureInfo cultureInfo = CultureInfo.CurrentUICulture;
		catalog = new Catalog (domain, locale_dir, cultureInfo);

		// The dotnet UI culture controls which translations are loaded for Pinta above.
		// The GTK / libadwaita libraries use the native version of gettext for their translations
		// (e.g. the About dialog), so here we set the LANG environment variable to be consistent.
		// Note we need to initialize the GLib module since this is called very early in startup,
		// before GTK is initialized.
		GLib.Module.Initialize ();
		string lang = cultureInfo.Name.Replace ('-', '_'); // convert names like en-CA to en_CA
		GLib.Functions.Setenv ("LANG", lang, overwrite: true);
	}

	public static string GetString (string text)
	{
		return catalog?.GetString (text) ?? text;
	}

	public static string GetString (string text, params object[] args)
	{
		return catalog?.GetString (text, args) ?? text;
	}
}
