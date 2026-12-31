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

using OpenRA.Mods.Common.Traits;

namespace OpenRA.Mods.OpenE2140.Traits.AttachedActors;

[Desc($"Specialized version of {nameof(Passenger)}, used by {nameof(AttachedCargo)}. " +
	$"Passengers with this trait are rendered and can attack while loaded.")]
public class AttachedPassengerInfo : PassengerInfo
{
	public override object Create(ActorInitializer init) { return new AttachedPassenger(this); }
}

public class AttachedPassenger : Passenger
{
	public AttachedPassenger(AttachedPassengerInfo info)
		: base(info)
	{
	}
}
