using System.Collections.Generic;
using NUnit.Framework;

namespace Pinta.Core.Tests;

/// <summary>
/// Tests the meaning of keys and mouse actions that should be the same as in Paint.NET.
/// </summary>
[TestFixture]
internal sealed class InputRulesTest
{
	[TestCase (MouseButton.Left, false, false, null)]
	[TestCase (MouseButton.Left, true, false, CombineMode.Union)]
	[TestCase (MouseButton.Left, false, true, CombineMode.Exclude)]
	[TestCase (MouseButton.Right, false, false, CombineMode.Exclude)]
	[TestCase (MouseButton.Right, true, false, CombineMode.Xor)]
	[TestCase (MouseButton.Right, false, true, CombineMode.Intersect)]
	public void SelectionModes (MouseButton button, bool isControlPressed, bool isAltPressed, CombineMode? expected)
	{
		Assert.That (SelectionModeHandler.GetCombineMode (button, isControlPressed, isAltPressed), Is.EqualTo (expected));
	}

	/// <summary>
	/// The names of the layers are written from the bottom to the top.
	/// </summary>
	[TestCase (0, 2, true, "BCAD")]
	[TestCase (0, 2, false, "BACD")]
	[TestCase (3, 1, true, "ABDC")]
	[TestCase (3, 1, false, "ADBC")]
	[TestCase (3, 0, false, "DABC")]
	[TestCase (0, 3, true, "BCDA")]
	[TestCase (1, 1, true, "ABCD")]
	[TestCase (1, 2, false, "ABCD")]
	[TestCase (1, 0, true, "ABCD")]
	public void LayerIsDropped (int oldIndex, int targetIndex, bool isAbove, string expected)
	{
		List<char> layers = [.. "ABCD"];
		char layer = layers[oldIndex];
		layers.RemoveAt (oldIndex);
		layers.Insert (LayerActions.GetNewIndex (oldIndex, targetIndex, isAbove), layer);
		Assert.That (string.Concat (layers), Is.EqualTo (expected));
	}
}
