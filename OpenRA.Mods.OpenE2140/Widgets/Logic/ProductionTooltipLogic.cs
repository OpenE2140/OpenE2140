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

using System.Globalization;
using JetBrains.Annotations;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.Common.Widgets.Logic;
using OpenRA.Mods.OpenE2140.Extensions;
using OpenRA.Mods.OpenE2140.Traits.Mcu;
using OpenRA.Mods.OpenE2140.Traits.Power;
using OpenRA.Mods.OpenE2140.Traits.Research;
using OpenRA.Mods.OpenE2140.Traits.WaterBase;
using OpenRA.Primitives;
using OpenRA.Widgets;
using PowerInfo = OpenRA.Mods.OpenE2140.Traits.Power.PowerInfo;

namespace OpenRA.Mods.OpenE2140.Widgets.Logic;

[UsedImplicitly]
public class ProductionTooltipLogic : ChromeLogic
{
	[ObjectCreator.UseCtor]
	public ProductionTooltipLogic(Widget widget, TooltipContainerWidget tooltipContainer, Player player, Func<ProductionIcon?> getTooltipIcon)
	{
		foreach (var id in new[] { "COST_ICON", "TIME_ICON", "POWER_ICON" })
			new AddPlayerFactionSuffixLogic(widget.Get<Widget>(id), player);

		var world = player.World;
		var pm = player.PlayerActor.TraitOrDefault<PowerManagerBase>();
		var pr = player.PlayerActor.Trait<PlayerResources>();

		widget.IsVisible = () => getTooltipIcon() != null && getTooltipIcon()?.Actor != null;

		var nameLabel = widget.Get<LabelWidget>("NAME");
		var hotkeyLabel = widget.Get<LabelWidget>("HOTKEY");
		var requiresLabel = widget.Get<LabelWidget>("REQUIRES");
		var powerLabel = widget.Get<LabelWidget>("POWER");
		var powerIcon = widget.Get<ImageWidget>("POWER_ICON");
		var timeLabel = widget.Get<LabelWidget>("TIME");
		var timeIcon = widget.Get<ImageWidget>("TIME_ICON");
		var costLabel = widget.Get<LabelWidget>("COST");
		var costIcon = widget.Get<ImageWidget>("COST_ICON");
		var descLabel = widget.Get<LabelWidget>("DESC");

		var iconMargin = timeIcon.Bounds.X;

		var font = Game.Renderer.Fonts[nameLabel.Font];
		var descFont = Game.Renderer.Fonts[descLabel.Font];
		var requiresFont = Game.Renderer.Fonts[requiresLabel.Font];
		var formatBuildTime = new CachedTransform<int, string>(time => WidgetUtils.FormatTime(time, world.Timestep));

		ActorInfo? lastActor = null;
		var lastHotkey = Hotkey.Invalid;
		var lastPowerState = pm?.Power ?? 0;
		var descLabelY = descLabel.Bounds.Y;
		var descLabelPadding = descLabel.Bounds.Height;

		tooltipContainer.BeforeRender = () =>
		{
			var tooltipIcon = getTooltipIcon();

			if (tooltipIcon == null || tooltipIcon.Actor == null)
				return;

			// Fetch data
			var actor = tooltipIcon.Actor;
			var hotkey = tooltipIcon.Hotkey?.GetValue() ?? Hotkey.Invalid;
			var powerState = pm?.Power ?? 0;
			if (actor == lastActor && hotkey == lastHotkey && powerState == lastPowerState)
				return;

			var cost = 0;
			if (tooltipIcon.ProductionQueue != null)
				cost = tooltipIcon.ProductionQueue.GetProductionCost(actor);
			else
			{
				var valued = actor.TraitInfoOrDefault<ValuedInfo>();
				if (valued != null)
					cost = valued.Cost;
			}

			var buildable = actor.TraitInfo<BuildableInfo>();

			var power = 0;
			if (McuUtils.TryGetTargetBuilding(player.World, actor, out var targetBuilding))
			{
				power = GetPowerRequirements(player.World, actor, targetBuilding);
				actor = targetBuilding;
			}

			var tooltip = actor.TraitInfos<TooltipInfo>().FirstOrDefault(info => info.EnabledByDefault);
			var name = tooltip != null ? FluentProvider.GetMessage(tooltip.Name) : actor.Name;

			var missingResearch = player.PlayerActor.TraitsImplementing<Researchable>()
				.Where(researchable => researchable.RemainingDuration != 0 && buildable.Prerequisites.Contains(researchable.Info.Id))
				.Select(researchable => researchable.Info.Name)
				.ToList();

			// Name
			nameLabel.GetText = () => name;
			var nameSize = font.Measure(name);

			// Hotkey
			var hotkeyWidth = 0;
			hotkeyLabel.Visible = hotkey.IsValid();

			if (hotkeyLabel.Visible)
			{
				var hotkeyText = $"({hotkey.DisplayString()})";

				hotkeyWidth = font.Measure(hotkeyText).X + 2 * nameLabel.Bounds.X;
				hotkeyLabel.GetText = () => hotkeyText;
				hotkeyLabel.Bounds.X = nameSize.X + 2 * nameLabel.Bounds.X;
			}

			var requiresSize = int2.Zero;
			if (missingResearch.Count > 0)
			{
				var requiresText = missingResearch.Select(r => FluentProvider.GetMessage(r)).JoinWith(", ");
				requiresLabel.GetText = () => requiresText;
				requiresLabel.GetColor = () => Color.Red;
				requiresSize = requiresFont.Measure(requiresText);
				requiresLabel.Visible = true;
				descLabel.Bounds.Y = descLabelY + requiresLabel.Bounds.Height;
			}
			else
			{
				requiresLabel.Visible = false;
				descLabel.Bounds.Y = descLabelY;
			}

			// Power
			var powerSize = new int2(0, 0);
			var powerText = power.ToString(NumberFormatInfo.CurrentInfo);
			powerLabel.GetText = () => powerText;
			powerLabel.GetColor = () => power > 0 ? Color.Green :
				pm == null || -power > pm.Power ? Color.Red : Color.White;
			powerLabel.Visible = power != 0;
			powerIcon.Visible = power != 0;
			powerSize = font.Measure(powerText);

			// Time
			var timeText = formatBuildTime.Update(buildable.BuildDuration);
			timeLabel.GetText = () => timeText;
			timeLabel.Visible = buildable.BuildDuration != 0;
			timeIcon.Visible = buildable.BuildDuration != 0;
			var timeSize = font.Measure(timeText);

			// Cost
			var costText = cost.ToString(NumberFormatInfo.CurrentInfo);
			costLabel.GetText = () => costText;
			costLabel.GetColor = () => cost < 0 ? Color.Green :
				cost > pr.Cash + pr.Resources ? Color.Red : Color.White;
			costLabel.Visible = true;
			costIcon.Visible = true;
			var costSize = font.Measure(costText);

			// Description
			var desc = string.IsNullOrEmpty(buildable.Description) ? "" : FluentProvider.GetMessage(buildable.Description.Replace("\\n", "\n"));
			descLabel.GetText = () => desc;
			var descSize = descFont.Measure(desc);
			descLabel.Bounds.Width = descSize.X;
			descLabel.Bounds.Height = descSize.Y + descLabelPadding;

			var leftWidth = new[] { nameSize.X + hotkeyWidth, requiresSize.X, descSize.X }.Aggregate(Math.Max);
			var rightWidth = new[] { powerSize.X, timeSize.X, costSize.X }.Aggregate(Math.Max);

			timeIcon.Bounds.X = powerIcon.Bounds.X = costIcon.Bounds.X = leftWidth + 2 * nameLabel.Bounds.X;
			timeLabel.Bounds.X = powerLabel.Bounds.X = costLabel.Bounds.X = timeIcon.Bounds.Right + iconMargin;
			widget.Bounds.Width = leftWidth + rightWidth + 3 * nameLabel.Bounds.X + timeIcon.Bounds.Width + iconMargin;

			// Set the bottom margin to match the left margin
			var leftHeight = descLabel.Bounds.Bottom + descLabel.Bounds.X;

			// Set the bottom margin to match the top margin
			var rightHeight = (powerLabel.Visible ? powerIcon.Bounds.Bottom : timeIcon.Bounds.Bottom) + costIcon.Bounds.Top;

			widget.Bounds.Height = Math.Max(leftHeight, rightHeight);

			lastActor = actor;
			lastHotkey = hotkey;
			lastPowerState = powerState;
		};
	}

	private static int GetPowerRequirements(World world, ActorInfo mcuActor, ActorInfo buildingActor)
	{
		// Special handling for Water Base: it's the dock that produces naval actors and requires power.
		if (mcuActor.TryGetTrait<WaterBaseTransformsInfo>(out var waterBaseTransformsInfo))
			buildingActor = world.Map.Rules.Actors[waterBaseTransformsInfo.DockActor];

		return buildingActor.TraitInfos<PowerInfo>().Sum(i => i.Amount);
	}
}
