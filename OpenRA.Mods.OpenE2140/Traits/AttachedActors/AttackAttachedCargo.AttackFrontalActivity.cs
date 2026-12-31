using OpenRA.Activities;
using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenE2140.Traits.AttachedActors;

public partial class AttackAttachedCargo
{
	private class AttackFrontalActivity : Activity
	{
		private readonly AttackAttachedCargo attackAttachedCargo;
		private readonly IMove? move;
		private readonly IFacing? facing;
		private readonly RevealsShroud[] revealsShroud;
		private readonly bool forceAttack;
		private readonly Color? targetLineColor;
		private readonly MoveCooldownHelper moveCooldownHelper;
		private Target target;
		private Target lastVisibleTarget;
		private WDist lastVisibleMaximumRange;
		private WDist lastVisibleMinimumRange;
		private bool hasTicked;

		public AttackFrontalActivity(Actor self, AttackAttachedCargo attackAttachedCargo, in Target target, bool allowMove, bool forceAttack, Color? targetLineColor = null)
		{
			this.attackAttachedCargo = attackAttachedCargo;
			this.move = allowMove ? self.TraitOrDefault<IMove>() : null;
			this.facing = self.TraitOrDefault<IFacing>();
			this.revealsShroud = self.TraitsImplementing<RevealsShroud>().ToArray();
			this.target = target;
			this.forceAttack = forceAttack;
			this.targetLineColor = targetLineColor;
			this.moveCooldownHelper = new MoveCooldownHelper(self.World, this.move as Mobile) { RetryIfDestinationBlocked = true };
			this.ChildHasPriority = false;

			// The target may become hidden between the initial order request and the first tick (e.g. if queued)
			// Moving to any position (even if quite stale) is still better than immediately giving up
			if ((target.Type == TargetType.Actor && target.Actor.CanBeViewedByPlayer(self.Owner))
				|| target.Type == TargetType.FrozenActor || target.Type == TargetType.Terrain)
			{
				this.lastVisibleTarget = Target.FromPos(target.CenterPosition);
				this.lastVisibleMaximumRange = attackAttachedCargo.GetMaximumRangeVersusTarget(target);
				this.lastVisibleMinimumRange = attackAttachedCargo.GetMinimumRange();
			}
		}

		public override bool Tick(Actor self)
		{
			if (this.IsCanceling)
				return true;

			// Let any active move child finish first.
			if (!this.TickChild(self))
				return false;

			this.target = this.target.Recalculate(self.Owner, out var targetIsHiddenActor);

			// Check that AttackAttachedCargo hasn't cancelled the target by modifying RequestedTarget.
			if (this.hasTicked && this.attackAttachedCargo.RequestedTarget.Type == TargetType.Invalid)
				return true;

			if (this.attackAttachedCargo.IsTraitPaused)
				return false;

			this.attackAttachedCargo.SetRequestedTarget(this.target, this.forceAttack);
			this.hasTicked = true;

			if (!targetIsHiddenActor && this.target.Type == TargetType.Actor)
			{
				this.lastVisibleTarget = Target.FromTargetPositions(this.target);
				this.lastVisibleMaximumRange = this.attackAttachedCargo.GetMaximumRangeVersusTarget(this.target);
				this.lastVisibleMinimumRange = this.attackAttachedCargo.GetMinimumRange();

				var leeway = this.attackAttachedCargo.Info.RangeMargin.Length;
				if (leeway != 0 && this.move != null && this.target.Actor.Info.HasTraitInfo<IMoveInfo>())
				{
					var preferMinRange = Math.Min(this.lastVisibleMinimumRange.Length + leeway, this.lastVisibleMaximumRange.Length);
					var preferMaxRange = Math.Max(this.lastVisibleMaximumRange.Length - leeway, this.lastVisibleMinimumRange.Length);
					this.lastVisibleMaximumRange = new WDist((this.lastVisibleMaximumRange.Length - leeway).Clamp(preferMinRange, preferMaxRange));
				}
			}
			else if (this.target.Type == TargetType.FrozenActor && !this.lastVisibleTarget.IsValidFor(self))
			{
				this.lastVisibleTarget = Target.FromTargetPositions(this.target);
				this.lastVisibleMaximumRange = this.attackAttachedCargo.GetMaximumRangeVersusTarget(this.target);
			}

			var result = this.moveCooldownHelper.Tick(targetIsHiddenActor);
			if (result != null)
				return result.Value;

			var useLastVisibleTarget = targetIsHiddenActor || !this.target.IsValidFor(self);

			// Target is hidden or dead, and we don't have a fallback position to move towards
			if (useLastVisibleTarget && !this.lastVisibleTarget.IsValidFor(self))
				return true;

			var checkTarget = useLastVisibleTarget ? this.lastVisibleTarget : this.target;

			var pax = this.attackAttachedCargo.paxAttackBases;
			if (!pax.Values.Any(ab => ab.ChooseArmamentsForTarget(checkTarget, this.forceAttack).Any()))
				return true;

			var frontalAttacks = pax.Values.OfType<AttackFrontal>().ToList();
			if (frontalAttacks.Count == 0)
				return true;

			var maxRange = this.lastVisibleMaximumRange;
			var minRange = this.lastVisibleMinimumRange;

			// Most actors want to be able to see their target before shooting
			if (this.target.Type == TargetType.FrozenActor && !this.attackAttachedCargo.Info.TargetFrozenActors && !this.forceAttack)
			{
				var rs = this.revealsShroud
					.Where(t => !t.IsTraitDisabled)
					.MaxByOrDefault(s => s.Range);

				// Default to 2 cells if there are no active traits
				var sightRange = rs != null ? rs.Range : WDist.FromCells(2);
				if (sightRange < maxRange)
					maxRange = sightRange;
			}

			var pos = self.CenterPosition;
			var inRange = checkTarget.IsInRange(pos, maxRange)
				&& (minRange.Length == 0 || !checkTarget.IsInRange(pos, minRange));

			if (!inRange)
			{
				if (this.move == null)
					return true;

				this.moveCooldownHelper.NotifyMoveQueued();
				this.QueueChild(this.move.MoveWithinRange(checkTarget, minRange, maxRange, checkTarget.CenterPosition, this.targetLineColor));
				return false;
			}

			// In range: turn toward the target.
			var attack = frontalAttacks.FirstOrDefault(a => !a.TargetInFiringArc(self, checkTarget, a.Info.FacingTolerance));
			if (this.facing != null && attack != null)
			{
				// Don't queue a Turn activity: Executing a child takes an additional tick during which the target may have moved again.
				this.facing.Facing = Util.TickFacing(this.facing.Facing, (attack.GetTargetPosition(pos, checkTarget) - pos).Yaw, this.facing.TurnSpeed);
			}

			// Attacking itself is performed in AttackAttachedCargo.DoAttack() (by calling armaments).
			// Final firing arc check is AttackAttachedCargo.CanAttack().

			return false;
		}

		protected override void OnLastRun(Actor self)
		{
			this.attackAttachedCargo.ClearRequestedTarget();
		}

		public override IEnumerable<TargetLineNode> TargetLineNodes(Actor self)
		{
			if (this.targetLineColor != null)
				yield return new TargetLineNode(this.target, this.targetLineColor.Value);
		}
	}
}
