using System;
using System.Collections.Generic;

namespace Pinta.Core.Tests;

/// <summary>
/// Keeps settings in memory, so that tests don't change the settings of the user.
/// </summary>
internal sealed class MockSettings : ISettingsService
{
	private readonly Dictionary<string, object> values = [];

	public event EventHandler? SaveSettingsBeforeQuit { add { } remove { } }

	public T GetSetting<T> (string key, T defaultValue)
		=> values.TryGetValue (key, out object? value) ? (T) value : defaultValue;

	public string GetUserSettingsDirectory ()
		=> throw new NotSupportedException ();

	public void PutSetting (string key, object value)
		=> values[key] = value;
}
