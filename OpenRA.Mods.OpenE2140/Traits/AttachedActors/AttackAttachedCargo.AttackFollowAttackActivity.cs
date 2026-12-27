using OpenRA.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.OpenE2140.Helpers.Reflection;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenE2140.Traits.AttachedActors;

public partial class AttackAttachedCargo
{
	private class AttackFollowAttackActivity : Activity, IActivityNotifyStanceChanged
	{
		private readonly AttackAttachedCargo parentAttack;
		private readonly bool forceAttack;
		private readonly Dictionary<Actor, AttackFollow> followAttacks;

		private Target target;

		public AttackFollowAttackActivity(AttackAttachedCargo parentAttack, in Target target, bool forceAttack)
		{
			this.parentAttack = parentAttack;
			this.target = target;
			this.forceAttack = forceAttack;
			this.followAttacks = parentAttack.paxAttackBases.Where(p => p.Value is AttackFollow).Select(p => (p.Key, (AttackFollow)p.Value)).ToDictionary();

			this.ChildHasPriority = false;
		}

		protected override void OnFirstRun(Actor self)
		{
			if (!this.target.IsValidFor(self))
			{
				this.Cancel(self);
				return;
			}

			this.SetPassengerRequestedTarget(this.target);
		}

		public override void Cancel(Actor self, bool keepQueue = false)
		{
			base.Cancel(self, keepQueue);

			foreach (var (actor, _) in this.followAttacks)
			{
				actor.CurrentActivity?.ActivitiesImplementing<Activity>().FirstOrDefault()?.Cancel(actor);
			}
		}

		public override bool Tick(Actor self)
		{
			var tick = this.TickChild(self);
			if (!tick)
			{
				var newTarget = this.parentAttack.RequestedTarget;
				if (newTarget != this.target)
				{
					this.SetPassengerRequestedTarget(newTarget);
					this.target = newTarget;
				}
			}

			return tick;
		}

		protected override void OnLastRun(Actor self)
		{
			var newTarget = this.parentAttack.RequestedTarget;
			if (this.target.Type != TargetType.Invalid && newTarget.Type == TargetType.Invalid)
			{
				foreach (var attack in this.followAttacks.Values)
					attack.ClearRequestedTarget();

				this.target = Target.Invalid;
			}
		}

		public override IEnumerable<TargetLineNode> TargetLineNodes(Actor self)
		{
			return this.ChildActivity?.TargetLineNodes(self) ?? [];
		}

		private void SetPassengerRequestedTarget(in Target target)
		{
			foreach (var attack in this.followAttacks.Values)
			{
				if (attack.RequestedTarget != target)
				{
					attack.SetRequestedTarget(target, this.forceAttack);
				}
			}
		}

		void IActivityNotifyStanceChanged.StanceChanged(Actor self, AutoTarget autoTarget, UnitStance oldStance, UnitStance newStance)
		{
			var activity = self.CurrentActivity?.ActivitiesImplementing<IActivityNotifyStanceChanged>().FirstOrDefault();
			if (activity == null)
				return;

			foreach (var (actor, attack) in this.followAttacks)
			{
				var at = actor.TraitOrDefault<AutoTarget>();
				if (at != null)
				{
					var lastVisibleTarget = ReflectionHelper.GetFieldHelper<Target>(activity, "lastVisibleTarget").Value;
					var lastVisibleOwner = ReflectionHelper.GetFieldHelper<Player>(activity, "lastVisibleOwner").Value;
					var lastVisibleTargetTypes = ReflectionHelper.GetFieldHelper<BitSet<TargetableType>>(activity, "lastVisibleTargetTypes").Value;
					if (!lastVisibleTarget.IsValidFor(self) || !autoTarget.HasValidTargetPriority(self, lastVisibleOwner, lastVisibleTargetTypes))
						attack.ClearRequestedTarget();
				}
			}
		}
	}
}
