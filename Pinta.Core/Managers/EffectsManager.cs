// 
// EffectsManager.cs
//  
// Author:
//	Jonathan Pobst <monkey@jpobst.com>
// 
// Copyright (c) 2011 Jonathan Pobst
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
using System.Linq;

namespace Pinta.Core;

/// <summary>
/// Provides methods for registering and unregistering effects and adjustments.
/// </summary>
public sealed class EffectsManager
{
	private readonly Dictionary<Type, Command> adjustments;

	private readonly Dictionary<Type, Command> effects;
	private readonly Dictionary<Type, string> effects_categories;

	private readonly ActionManager action_manager;
	private readonly ChromeManager chrome_manager;
	private readonly LivePreviewManager live_preview_manager;
	private readonly WorkspaceManager workspace_manager;

	/// <summary>
	/// The effect that was applied most recently, with the settings that were used.
	/// </summary>
	private BaseEffect? last_effect;
	private Type? last_effect_type;

	internal EffectsManager (
		ActionManager actionManager,
		ChromeManager chromeManager,
		LivePreviewManager livePreviewManager,
		WorkspaceManager workspaceManager)
	{
		adjustments = [];
		effects = [];
		effects_categories = [];

		action_manager = actionManager;
		chrome_manager = chromeManager;
		live_preview_manager = livePreviewManager;
		workspace_manager = workspaceManager;

		action_manager.Effects.RepeatEffect.Activated += (_, _) => RepeatLastEffect ();
	}

	/// <summary>
	/// Register a new adjustment with Pinta, causing it to be added to the Adjustments menu.
	/// </summary>
	/// <param name="adjustment">The adjustment to register</param>
	/// <returns>The action created for this adjustment</returns>
	public void RegisterAdjustment<T> (T adjustment) where T : BaseEffect
	{
#if false // For testing purposes to detect any missing icons. This implies more disk accesses on startup so we may not want this on by default.
		if (!GtkExtensions.GetDefaultIconTheme ().HasIcon (adjustment.Icon))
			Console.Error.WriteLine ($"Icon {adjustment.Icon} for adjustment {adjustment.Name} not found");
#endif
		Type adjustmentType = typeof (T);

		if (adjustments.ContainsKey (adjustmentType))
			throw new Exception ($"An adjustment of type {adjustmentType} is already registered");

		// Create a gtk action for each adjustment
		Command action = new (
			adjustmentType.Name,
			adjustment.Name + (adjustment.IsConfigurable ? Translations.GetString ("...") : ""),
			string.Empty,
			adjustment.Icon,
			shortcuts:
				adjustment.AdjustmentMenuKey is null
				? [] // If no key is specified, don't use an accelerated menu item
				: [adjustment.AdjustmentMenuKeyModifiers + adjustment.AdjustmentMenuKey]);

		action.Activated += (o, args) => { live_preview_manager.Start (adjustment); };

		action_manager.Adjustments.Actions.Add (action);

		chrome_manager.Application.AddCommand (action);

		chrome_manager.AdjustmentsMenu.AppendMenuItemSorted (action.CreateMenuItem ());

		adjustments.Add (adjustmentType, action);
	}

	/// <summary>
	/// Register a new effect with Pinta, causing it to be added to the Effects menu.
	/// </summary>
	/// <param name="effect">The effect to register</param>
	/// <returns>The action created for this effect</returns>
	public void RegisterEffect<T> (T effect) where T : BaseEffect
	{
#if false // For testing purposes to detect any missing icons. This implies more disk accesses on startup so we may not want this on by default.
		if (!GtkExtensions.GetDefaultIconTheme ().HasIcon (effect.Icon))
			Console.Error.WriteLine ($"Icon {effect.Icon} for effect {effect.Name} not found");
#endif
		Type effectType = typeof (T);

		if (effects.ContainsKey (effectType))
			throw new Exception ($"An effect of type {effectType} is already registered");

		// Create a gtk action and menu item for each effect
		Command action = new (
			effectType.Name,
			effect.Name + (effect.IsConfigurable ? Translations.GetString ("...") : ""),
			string.Empty,
			effect.Icon);

		chrome_manager.Application.AddCommand (action);
		action.Activated += (_, _) => ApplyEffect (effect, effectType);

		action_manager.Effects.AddEffect (effect.EffectMenuCategory, action);

		effects.Add (effectType, action);
		effects_categories.Add (effectType, effect.EffectMenuCategory);
	}

	/// <summary>
	/// The names of all adjustments and effects in the way in which they are found in the menus
	/// </summary>
	public IEnumerable<string> GetMenuPaths ()
	{
		string end = Translations.GetString ("...");

		IEnumerable<string> adjustmentPaths = adjustments.Values.Select (command => $"{Translations.GetString ("Adjustments")} > {GetName (command)}");
		IEnumerable<string> effectPaths = effects.Select (pair => $"{Translations.GetString ("Effects")} > {effects_categories[pair.Key]} > {GetName (pair.Value)}");

		return adjustmentPaths.Order ().Concat (effectPaths.Order ());

		string GetName (Command command)
			=> command.Label.EndsWith (end) ? command.Label[..^end.Length] : command.Label;
	}

	private async void ApplyEffect (BaseEffect effect, Type effectType)
	{
		if (!await live_preview_manager.RunAsync (effect, configure: true))
			return;

		// Store a copy, because the settings of the effect can be changed and then
		// cancelled the next time that its dialog is opened.
		last_effect = effect.Clone ();
		last_effect_type = effectType;

		action_manager.Effects.ShowRepeatEffect (effect.Name);
	}

	private async void RepeatLastEffect ()
	{
		if (last_effect is null || live_preview_manager.IsEnabled || !workspace_manager.HasOpenDocuments)
			return;

		await live_preview_manager.RunAsync (last_effect, configure: false);
	}

	/// <summary>
	/// Unregister an effect with Pinta, causing it to be removed from the Effects menu.
	/// </summary>
	/// <param name="effect_type">The type of the effect to unregister</param>
	public void UnregisterInstanceOfEffect<T> () where T : BaseEffect
	{
		Type effectType = typeof (T);

		if (!effects.TryGetValue (effectType, out var action))
			return;

		string category = effects_categories[effectType];

		effects.Remove (effectType);
		action_manager.Effects.RemoveEffect (category, action);
		effects_categories.Remove (effectType);

		if (last_effect_type == effectType) {
			last_effect = null;
			last_effect_type = null;
			action_manager.Effects.HideRepeatEffect ();
		}
	}

	/// <summary>
	/// Unregister an effect with Pinta, causing it to be removed from the Adjustments menu.
	/// </summary>
	/// <param name="adjustment_type">The type of the adjustment to unregister</param>
	public void UnregisterInstanceOfAdjustment<T> () where T : BaseEffect
	{
		Type adjustmentType = typeof (T);

		if (!adjustments.TryGetValue (adjustmentType, out var action))
			return;

		adjustments.Remove (adjustmentType);
		action_manager.Adjustments.Actions.Remove (action);
		chrome_manager.AdjustmentsMenu.Remove (action);
	}
}
