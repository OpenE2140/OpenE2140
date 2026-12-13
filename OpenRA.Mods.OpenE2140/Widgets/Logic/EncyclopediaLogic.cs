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
using OpenRA.Graphics;
using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.Common.Traits.Render;
using OpenRA.Mods.Common.Widgets;
using OpenRA.Mods.OpenE2140.Traits;
using OpenRA.Mods.OpenE2140.Traits.Mcu;
using OpenRA.Mods.OpenE2140.Traits.Research;
using OpenRA.Mods.OpenE2140.Widgets.Util;
using OpenRA.Primitives;
using OpenRA.Traits;
using OpenRA.Widgets;
using EncyclopediaInfo = OpenRA.Mods.OpenE2140.Traits.EncyclopediaInfo;
using PowerInfo = OpenRA.Mods.OpenE2140.Traits.Power.PowerInfo;

namespace OpenRA.Mods.OpenE2140.Widgets.Logic;

[UsedImplicitly]
public class EncyclopediaLogic : ChromeLogic
{
	private enum AnimationType { Video, Sprite }

	[FluentReference("armor")]
	private const string ArmorLabel = "actor-encyclopedia-armor-label";

	[FluentReference("armament")]
	private const string ArmamentLabel = "actor-encyclopedia-armament-label";

	[FluentReference("resistance")]
	private const string ResistanceLabel = "actor-encyclopedia-resistance-label";

	[FluentReference("price")]
	private const string PriceLabel = "actor-encyclopedia-price-label";

	[FluentReference]
	private const string EnergyNoneLabel = "actor-encyclopedia-energy-none";

	[FluentReference("amount")]
	private const string EnergySuppliesLabel = "actor-encyclopedia-energy-supplies";

	[FluentReference("amount")]
	private const string EnergyRequirementsLabel = "actor-encyclopedia-energy-requirements";

	[FluentReference("research")]
	private const string ResearchRequirementsLabel = "actor-encyclopedia-research-requirements";

	private readonly World world;
	private readonly ModData modData;

	private readonly ScrollPanelWidget descriptionPanel;
	private readonly LabelWidget descriptionLabel;
	private readonly SpriteFont descriptionFont;

	private readonly ScrollPanelWidget actorList;
	private readonly ScrollItemWidget headerTemplate;
	private readonly ScrollItemWidget template;
	private readonly ActorPreviewWidget previewWidget;
	private readonly LoopedVideoPlayerWidget videoAnimationWidget;
	private readonly SpriteAnimationWidget spriteAnimationWidget;
	private readonly string[] spriteExtensions;
	private readonly string[] videoExtensions;
	private readonly SpriteSheetProvider spriteSheetProvider;
	private readonly Dictionary<string, string> allProductionQueues;

	private ActorInfo? selectedActor;
	private AnimationType? animationType;
	private ScrollItemWidget? firstItem;

	[ObjectCreator.UseCtor]
	public EncyclopediaLogic(Widget widget, World world, ModData modData, Action onExit)
	{
		this.world = world;
		this.modData = modData;

		this.actorList = widget.Get<ScrollPanelWidget>("ACTOR_LIST");

		this.headerTemplate = widget.Get<ScrollItemWidget>("HEADER");
		this.template = widget.Get<ScrollItemWidget>("TEMPLATE");

		widget.Get("ACTOR_INFO").IsVisible = () => this.selectedActor != null;

		this.previewWidget = widget.Get<ActorPreviewWidget>("ACTOR_PREVIEW");
		this.previewWidget.IsVisible = () => this.selectedActor != null;

		this.videoAnimationWidget = widget.Get<LoopedVideoPlayerWidget>("ANIMATION_VIDEO");
		this.videoAnimationWidget.IsVisible = () => this.selectedActor != null && this.animationType == AnimationType.Video;

		this.spriteAnimationWidget = widget.Get<SpriteAnimationWidget>("ANIMATION_SPRITE");
		this.spriteAnimationWidget.IsVisible = () => this.selectedActor != null && this.animationType == AnimationType.Sprite;

		this.descriptionPanel = widget.Get<ScrollPanelWidget>("ACTOR_DESCRIPTION_PANEL");

		this.descriptionLabel = this.descriptionPanel.Get<LabelWidget>("ACTOR_DESCRIPTION");
		this.descriptionFont = Game.Renderer.Fonts[this.descriptionLabel.Font];

		this.actorList.RemoveChildren();

		var assetBrowserModData = modData.GetOrCreate<AssetBrowser>();
		this.spriteExtensions = assetBrowserModData.SpriteExtensions.Select(x => x.ToLowerInvariant()).ToArray();
		this.videoExtensions = assetBrowserModData.VideoExtensions.Select(x => x.ToLowerInvariant()).ToArray();

		this.spriteSheetProvider = new SpriteSheetProvider(
			modData.Manifest.RendererConstants.SequenceBgraSheetSize, modData.DefaultFileSystem, modData.SpriteLoaders);

		var actorEncyclopediaPair = this.GetFilteredActorEncyclopediaPairs();
		var categories = actorEncyclopediaPair.Select(a => a.Value.Category).Distinct().OrderBy(string.IsNullOrWhiteSpace).ThenBy(s => s);

		// preload faction and production queue data: necessary for determining actor's "default" faction
		var factions = this.modData.DefaultRules.Actors[SystemActors.World].TraitInfos<FactionInfo>().Select(f => f.InternalName).ToArray();

		this.allProductionQueues = this.modData.DefaultRules.Actors.Values
			.SelectMany(
				a => a.TraitInfos<ProductionQueueInfo>()
					.Select(q => new { Faction = factions.FirstOrDefault(f => q.Type.ToLowerInvariant().EndsWith(f)), Queue = q.Type })
					.Where(x => x.Faction != null)
			)
			.ToDictionary(x => x.Queue, x => x.Faction!);

		foreach (var category in categories)
			this.CreateActorGroup(category, actorEncyclopediaPair.Where(a => a.Value.Category == category).OrderBy(a => a.Value.Order).Select(a => a.Key));

		widget.Get<ButtonWidget>("BACK_BUTTON").OnClick = () =>
		{
			Game.Disconnect();
			Ui.CloseWindow();
			onExit();
		};
	}

	private List<KeyValuePair<ActorInfo, EncyclopediaInfo>> GetFilteredActorEncyclopediaPairs()
	{
		var actors = new List<KeyValuePair<ActorInfo, EncyclopediaInfo>>();

		foreach (var actor in this.modData.DefaultRules.Actors.Values)
		{
			if (actor.TraitInfos<IRenderActorPreviewSpritesInfo>().Count == 0)
				continue;

			var statistics = actor.TraitInfoOrDefault<UpdatesPlayerStatisticsInfo>();

			if (statistics != null && !string.IsNullOrEmpty(statistics.OverrideActor))
				continue;

			var encyclopedia = actor.TraitInfoOrDefault<EncyclopediaInfo>();

			if (encyclopedia == null)
				continue;

			actors.Add(new KeyValuePair<ActorInfo, EncyclopediaInfo>(actor, encyclopedia));
		}

		return actors;
	}

	private void CreateActorGroup(string title, IEnumerable<ActorInfo> actors)
	{
		var header = ScrollItemWidget.Setup(this.headerTemplate, () => false, () => { });
		var titleLabelText = FluentProvider.GetMessage(title);
		header.Get<LabelWidget>("LABEL").GetText = () => titleLabelText;
		this.actorList.AddChild(header);

		foreach (var actor in actors)
		{
			var item = ScrollItemWidget.Setup(
				this.template,
				() => this.selectedActor != null && this.selectedActor.Name == actor.Name,
				() => this.SelectActor(actor)
			);

			var label = item.Get<LabelWithTooltipWidget>("TITLE");
			var name = actor.TraitInfoOrDefault<TooltipInfo>()?.Name;

			if (!string.IsNullOrEmpty(name))
				WidgetUtils.TruncateLabelToTooltip(label, FluentProvider.GetMessage(name));

			if (this.firstItem == null)
			{
				this.firstItem = item;
				this.SelectActor(actor);
			}

			this.actorList.AddChild(item);
		}
	}

	private void SelectActor(ActorInfo actor)
	{
		this.selectedActor = actor;

		var info = actor.TraitInfoOrDefault<EncyclopediaInfo>();
		var animationFile = info?.Animation;
		if (!string.IsNullOrEmpty(animationFile))
		{
			var fileExtension = Path.GetExtension(animationFile.ToLowerInvariant());
			if (this.spriteExtensions.Contains(fileExtension))
			{
				this.animationType = AnimationType.Sprite;

				var sprites = this.spriteSheetProvider.GetSprites(animationFile);
				this.spriteAnimationWidget.SetSpriteSheet(sprites);
			}
			else if (this.videoExtensions.Contains(fileExtension))
			{
				this.animationType = AnimationType.Video;
				this.videoAnimationWidget.SetVideo(animationFile);
			}
			else
			{
				this.animationType = null;
			}
		}
		else
		{
			this.animationType = null;
		}

		// Check if there's MCU for this actor as for some information we don't really want to use the building actor.
		var mcu = this.modData.DefaultRules.Actors.Values.Where(actor => actor.HasTraitInfo<McuInfo>())
			.FirstOrDefault(other => other.TraitInfoOrDefault<ITransformsInfo>()?.IntoActor == actor.Name);

		// Pick player from shell map, which would become owner for the purposes of actor preview.
		// Player is chosen based on which faction is considered "default" for it (e.g. ST 01B belongs to ED faction, while RAPTOR ES to UCS faction).
		// If there are multiple "default" factions, pick world actor's owner, so the actor in the preview would have neutral color.
		var factions = this.GetProducingFactions(mcu ?? actor).ToArray();

		var player = (factions.Length == 1 ? this.world.Players.FirstOrDefault(p => !p.NonCombatant && p.Faction.InternalName == factions[0]) : null)
			?? this.world.WorldActor.Owner;

		var typeDictionary = new TypeDictionary { new OwnerInit(player), new FactionInit(player.Faction.InternalName) };

		foreach (var actorPreviewInit in actor.TraitInfos<IActorPreviewInitInfo>())
			foreach (var inits in actorPreviewInit.ActorPreviewInits(actor, ActorPreviewType.ColorPicker))
				typeDictionary.Add(inits);

		this.previewWidget.SetPreview(actor, typeDictionary);

		var text = string.Empty;

		if (info != null)
		{
			if (info.Title != null)
			{
				var title = FluentProvider.GetMessage(info.Title);

				if (!string.IsNullOrEmpty(title))
					text += $"{title}\n\n";
			}

			// TODO must come from an armor trait!
			if (info.Armor != null)
			{
				var armor = FluentProvider.GetMessage(info.Armor);

				if (!string.IsNullOrEmpty(armor))
					text += FluentProvider.GetMessage(ArmorLabel, "armor", armor) + "\n";
			}

			// TODO must come from the armament trait!
			if (info.Armament != null)
			{
				var armament = FluentProvider.GetMessage(info.Armament);

				if (!string.IsNullOrEmpty(armament))
					text += FluentProvider.GetMessage(ArmamentLabel, "armament", armament) + "\n";
			}

			// TODO must come from the building trait!
			if (info.Resistance != null)
			{
				var resistance = FluentProvider.GetMessage(info.Resistance);

				if (!string.IsNullOrEmpty(resistance))
					text += FluentProvider.GetMessage(ResistanceLabel, "resistance", resistance) + "\n";
			}
		}

		var valued = (mcu ?? actor).TraitInfoOrDefault<ValuedInfo>();

		if (valued != null)
			text += FluentProvider.GetMessage(PriceLabel, "price", valued.Cost) + "\n";

		var power = actor.TraitInfoOrDefault<PowerInfo>();

		if (power != null)
		{
			text += power.Amount switch
			{
				0 => FluentProvider.GetMessage(EnergyNoneLabel) + "\n",
				> 0 => FluentProvider.GetMessage(EnergySuppliesLabel, "amount", power.Amount) + "\n",
				< 0 => FluentProvider.GetMessage(EnergyRequirementsLabel, "amount", power.Amount) + "\n"
			};
		}

		var buildable = (mcu ?? actor).TraitInfoOrDefault<BuildableInfo>();

		if (buildable != null)
		{
			var research = this.modData.DefaultRules.Actors.Values.SelectMany(actor => actor.TraitInfos<ResearchableInfo>())
				.Where(researchable => buildable.Prerequisites.Contains(researchable.Id))
				.Select(researchable => researchable.Name)
				.ToArray();

			if (research.Length > 0)
				text += FluentProvider.GetMessage(ResearchRequirementsLabel, "research", string.Join(", ", research)) + "\n";
		}

		if (text != string.Empty)
			text += "\n\n";

		if (info != null && !string.IsNullOrEmpty(info.Description))
		{
			var description = FluentProvider.GetMessage(info.Description);
			text += WidgetUtils.WrapText($"{description.Replace("\\n", "\n").Trim()}\n", this.descriptionLabel.Bounds.Width, this.descriptionFont);
		}

		var height = this.descriptionFont.Measure(text).Y;
		this.descriptionLabel.Text = text;
		this.descriptionLabel.Bounds.Height = height;
		this.descriptionPanel.Layout.AdjustChildren();

		this.descriptionPanel.ScrollToTop();
	}

	/// <summary>
	///	Determines "default" factions, which can produce this actor (e.g. ST 01B belongs to ED faction, while RAPTOR ES to UCS faction),
	///	depending on what production queues can produce this actor.
	/// </summary>
	private IEnumerable<string> GetProducingFactions(ActorInfo actor)
	{
		var buildable = actor.TraitInfoOrDefault<BuildableInfo>();

		if (buildable == null)
			return [];

		return buildable.Queue.Select(x => this.allProductionQueues.GetValueOrDefault(x)).OfType<string>().Distinct();
	}
}
