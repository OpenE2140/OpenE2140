#region Copyright & License Information

/*
 * Copyright (c) The OpenE2140 Developers and Contributors
 * This file is part of OpenE2140, which is free software. It is made
 * available to you under the terms of the GNU General Public License
 * as published by the Free Software Foundation, either version 3 of
 * the License, or (at your option) any later version. For more
 * information, see COPYING.
 */

#endregion

using JetBrains.Annotations;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenE2140.Traits;

[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
public class EncyclopediaInfo : TraitInfo
{
	[FluentReference(optional: true)]
	[Desc("Explains the purpose in the in-game encyclopedia.")]
	public readonly string? Description;

	[Desc("Number for ordering the list.")]
	public readonly int Order;

	[FieldLoader.Require]
	[FluentReference]
	[Desc("Group under this heading.")]
	public readonly string Category = null!;

	[Desc("The file with animation to play.",
		"Currently supported are all video formats that the OpenRA engine supports plus sprite sheets (in any supported format).")]
	public readonly string? Animation;

	[Desc("The long title.")]
	[FluentReference(optional: true)]
	public readonly string? Title;

	[Desc("Armor; cosmetic value just for encylopedia.")]
	[FluentReference(optional: true)]
	public readonly string? Armor;

	[Desc("Armament; cosmetic value just for encylopedia.")]
	[FluentReference(optional: true)]
	public readonly string? Armament;

	[Desc("Resistance; cosmetic value just for encylopedia.")]
	[FluentReference(optional: true)]
	public readonly string? Resistance;

	public override object Create(ActorInitializer init) { return Encyclopedia.Instance; }
}

public readonly struct Encyclopedia
{
	public static readonly object Instance = default(Encyclopedia);
}
