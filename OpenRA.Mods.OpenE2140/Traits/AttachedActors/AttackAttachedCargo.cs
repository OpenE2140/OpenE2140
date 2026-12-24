using OpenRA.Activities;
using OpenRA.Mods.Common;
using OpenRA.Mods.Common.Activities;
using OpenRA.Mods.Common.Traits;
using OpenRA.Mods.OpenE2140.Extensions;
using OpenRA.Primitives;
using OpenRA.Traits;

namespace OpenRA.Mods.OpenE2140.Traits.AttachedActors;

public class AttackAttachedCargoInfo : AttackFollowInfo
{
	public override object Create(ActorInitializer init)
	{
		return new AttackAttachedCargo(init.Self, this);
	}
}


public class AttackAttachedCargo : AttackFollow, INotifyPassengerEntered, INotifyPassengerExited, INotifyStanceChanged
{
	private readonly List<Armament> armaments = [];
	private readonly Dictionary<Actor, AttackBase> paxAttackBases = [];
	private readonly Dictionary<Actor, AutoTarget> paxAutoTargets = [];
	private UnitStance? oldUnitStance;
	private AutoTarget? autoTarget;
	private AttachedCargo? attachedCargo;

	private INotifyAttack[] notifyAttacks = [];

	public AttackAttachedCargo(Actor self, AttackFollowInfo info)
		: base(self, info)
	{
	}

	protected override void Created(Actor self)
	{
		this.notifyAttacks = self.TraitsImplementing<INotifyAttack>().ToArray();
		this.autoTarget = self.TraitOrDefault<AutoTarget>();
		this.oldUnitStance = this.autoTarget?.Stance;
		this.attachedCargo = self.TraitOrDefault<AttachedCargo>();
		base.Created(self);
	}

	protected override Func<IEnumerable<Armament>> InitializeGetArmaments(Actor self)
	{
		return () => this.armaments;
	}

	void INotifyPassengerEntered.OnPassengerEntered(Actor self, Actor passenger)
	{
		if (this.attachedCargo != null && !this.attachedCargo.IsAttachedPassenger(passenger))
			return;

		// TODO: multiple AttackBases? Engine (mainly AutoTarget) does not properly support them (yet), so there's no point.
		var ab = passenger.TraitsImplementing<AttackBase>().FirstOrDefault();
		if (ab != null)
			this.paxAttackBases[passenger] = ab;

		var at = passenger.TraitsImplementing<AutoTarget>().FirstOrDefault();
		if (at != null)
			this.paxAutoTargets[passenger] = at;

		foreach (var a in passenger.TraitsImplementing<Armament>())
		{
			if (this.Info.Armaments.Contains(a.Info.Name))
			{
				a.AddNotifyAttacks(self, this.notifyAttacks);
				this.armaments.Add(a);
			}
		}
	}

	void INotifyPassengerExited.OnPassengerExited(Actor self, Actor passenger)
	{
		// TODO: multiple AttackBases? Engine (mainly AutoTarget) does not properly support them (yet), so there's no point.
		this.paxAttackBases.Remove(passenger);

		this.paxAutoTargets.Remove(passenger);

		foreach (var a in this.armaments.ToList())
		{
			if (a.Actor == passenger)
			{
				a.RemoveNotifyAttacks(this.notifyAttacks);
				this.armaments.Remove(a);
			}
		}
	}

	protected override bool CanAttack(Actor self, in Target target)
	{
		if (target.Type == TargetType.Invalid)
			return false;

		// Currently, it's enough that just one AttackBase can attack.
		foreach (var (actor, ab) in this.paxAttackBases)
		{
			if (!target.IsValidFor(actor))
				continue;

			if (!ab.HasAnyValidWeapons(target))
				continue;

			if (ab is AttackFrontal af)
			{
				if (af.TargetInFiringArc(actor, target, af.Info.FacingTolerance))
					return true;
			}
			else if (ab is AttackFollow)
			{
				if (ab.IsTraitDisabled || ab.IsTraitPaused)
					return false;

				if (!target.IsValidFor(self))
					return false;

				if (!ab.HasAnyValidWeapons(target, reloadingIsInvalid: true))
					return false;

				return true;
			}
		}

		return false;
	}

	public override void DoAttack(Actor self, in Target target)
	{
		if (!this.CanAttack(self, target))
			return;

		foreach (var (actor, ab) in this.paxAttackBases)
		{
			if (ab is AttackFrontal)
			{
				foreach (var a in ab.Armaments)
					a.CheckFire(self, this.facing, target);
			}
		}
	}

	public override void OnStopOrder(Actor self)
	{
		base.OnStopOrder(self);

		foreach (var (actor, ab) in this.paxAttackBases)
		{
			if (ab is AttackFollow attackFollow)
			{
				attackFollow.OnStopOrder(actor);
			}
		}
	}

	protected override void Tick(Actor self)
	{
		base.Tick(self);

		if (this.IsTraitDisabled || this.IsTraitPaused)
			return;

		// Base AttackFollow class already implements INotifyStanceChanged, but does not provide any extension point.
		// Thus it's necessary to track changes of unit stance here in Tick().
		if (this.autoTarget != null && this.oldUnitStance != null && this.oldUnitStance != this.autoTarget.Stance)
		{
			var newStance = this.autoTarget.Stance;
			foreach (var (actor, at) in this.paxAutoTargets)
			{
				at.SetStance(actor, newStance);
			}

			this.oldUnitStance = newStance;
		}
	}

	public override Activity GetAttackActivity(
		Actor self, AttackSource source, in Target newTarget, bool allowMove, bool forceAttack, Color? targetLineColor = null)
	{
		var hasFollow = this.paxAttackBases.Values.Any(ab => ab is AttackFollow);
		var hasFrontal = this.paxAttackBases.Values.Any(ab => ab is AttackFrontal);
		if (!hasFollow && hasFrontal)
			return new AttackFrontalActivity(self, this, newTarget, allowMove, forceAttack, targetLineColor);

		var parentActivity = new AttackFollowAttackActivity(this.paxAttackBases, newTarget, forceAttack);

		return parentActivity.WithChild(base.GetAttackActivity(self, source, newTarget, allowMove, forceAttack, targetLineColor));
	}

	private class AttackFollowAttackActivity : Activity
	{
		private readonly Dictionary<Actor, AttackFollow> followAttacks;
		private readonly bool forceAttack;
		private readonly Target target;


		public AttackFollowAttackActivity(Dictionary<Actor, AttackBase> paxAttackBases, in Target target, bool forceAttack)
		{
			this.target = target;
			this.forceAttack = forceAttack;
			this.followAttacks = paxAttackBases.Where(p => p.Value is AttackFollow).Select(p => (p.Key, (AttackFollow)p.Value)).ToDictionary();

			this.ChildHasPriority = false;
		}

		protected override void OnFirstRun(Actor self)
		{
			if (!this.target.IsValidFor(self))
			{
				this.Cancel(self);
				return;
			}

			foreach (var attack in this.followAttacks.Values)
			{
				if (attack.RequestedTarget != this.target)
				{
					attack.SetRequestedTarget(this.target, this.forceAttack);
				}
			}
		}

		public override void Cancel(Actor self, bool keepQueue = false)
		{
			base.Cancel(self, keepQueue);

			foreach (var (actor, _) in this.followAttacks)
			{
				actor.CurrentActivity?.ActivitiesImplementing<Activity>().FirstOrDefault()?.Cancel(actor);
			}
		}

		protected override void OnLastRun(Actor self)
		{
			foreach (var (actor, ab) in this.followAttacks)
			{
				if (ab is AttackFollow attackFollow)
				{
					attackFollow.ClearRequestedTarget();
				}
				else
				{
					actor.CurrentActivity?.ActivitiesImplementing<Activity>().FirstOrDefault()?.Cancel(actor);
				}
			}
		}

		public override IEnumerable<TargetLineNode> TargetLineNodes(Actor self)
		{
			return this.ChildActivity?.TargetLineNodes(self) ?? [];
		}
	}

	private class AttackFrontalActivity : Activity
	{
		private readonly AttackAttachedCargo attackAttachedCargo;
		private readonly IMove? move;
		private readonly IFacing? facing;
		private readonly bool forceAttack;
		private readonly Color? targetLineColor;
		private Target target;

		public AttackFrontalActivity(Actor self, AttackAttachedCargo attackAttachedCargo, in Target target, bool allowMove, bool forceAttack, Color? targetLineColor = null)
		{
			this.attackAttachedCargo = attackAttachedCargo;
			this.move = allowMove ? self.TraitOrDefault<IMove>() : null;
			this.facing = self.TraitOrDefault<IFacing>();
			this.target = target;
			this.forceAttack = forceAttack;
			this.targetLineColor = targetLineColor;
			this.ChildHasPriority = false;
		}

		protected override void OnFirstRun(Actor self)
		{
			if (!this.target.IsValidFor(self))
			{
				this.Cancel(self);
				return;
			}

			this.attackAttachedCargo.SetRequestedTarget(this.target, this.forceAttack);
		}

		public override bool Tick(Actor self)
		{
			if (this.IsCanceling)
				return true;

			// Let any active move child finish first.
			if (!this.TickChild(self))
				return false;

			this.target = this.target.Recalculate(self.Owner, out _);
			if (!this.target.IsValidFor(self))
				return true;

			var pax = this.attackAttachedCargo.paxAttackBases;
			if (!pax.Values.Any(ab => ab.ChooseArmamentsForTarget(this.target, this.forceAttack).Any()))
				return true;

			var frontalAttacks = pax.Values.OfType<AttackFrontal>().ToList();
			if (frontalAttacks.Count == 0)
				return true;

			var maxRange = frontalAttacks.Max(a => a.GetMaximumRangeVersusTarget(this.target));
			var minRange = frontalAttacks.Max(a => a.GetMinimumRange());

			var leeway = this.attackAttachedCargo.Info.RangeMargin.Length;
			if (leeway != 0 && this.target.Type == TargetType.Actor && this.target.Actor.Info.HasTraitInfo<IMoveInfo>())
			{
				var preferMinRange = Math.Min(minRange.Length + leeway, maxRange.Length);
				var preferMaxRange = Math.Max(maxRange.Length - leeway, minRange.Length);
				maxRange = new WDist((maxRange.Length - leeway).Clamp(preferMinRange, preferMaxRange));
			}

			var pos = self.CenterPosition;
			var inRange = this.target.IsInRange(pos, maxRange)
				&& (minRange.Length == 0 || !this.target.IsInRange(pos, minRange));

			if (!inRange)
			{
				if (this.move == null)
					return true;

				this.QueueChild(this.move.MoveWithinRange(this.target, minRange, maxRange, this.target.CenterPosition, this.targetLineColor));
				return false;
			}

			// In range: turn toward the target.
			var attack = frontalAttacks.FirstOrDefault(a => !a.TargetInFiringArc(self, this.target, a.Info.FacingTolerance));
			if (this.facing != null && attack != null)
			{
				// Don't queue a Turn activity: Executing a child takes an additional tick during which the target may have moved again.
				this.facing.Facing = Util.TickFacing(this.facing.Facing, (attack.GetTargetPosition(pos, this.target) - pos).Yaw, this.facing.TurnSpeed);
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
