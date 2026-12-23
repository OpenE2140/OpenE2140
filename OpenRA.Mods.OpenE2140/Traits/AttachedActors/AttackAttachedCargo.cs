using OpenRA.Activities;
using OpenRA.Mods.Common;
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
		base.Created(self);
	}

	protected override Func<IEnumerable<Armament>> InitializeGetArmaments(Actor self)
	{
		return () => this.armaments;
	}

	void INotifyPassengerEntered.OnPassengerEntered(Actor self, Actor passenger)
	{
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

		if (this.autoTarget != null && this.oldUnitStance != null && this.oldUnitStance != this.autoTarget.Stance)
		{
			foreach (var (actor, at) in this.paxAutoTargets)
			{
				at.SetStance(actor, this.autoTarget.Stance);
			}

			this.oldUnitStance = this.autoTarget.Stance;
		}
	}

	public override Activity GetAttackActivity(
		Actor self, AttackSource source, in Target newTarget, bool allowMove, bool forceAttack, Color? targetLineColor = null)
	{
		var parentActivity = new AttackFollowAttackActivity(self, this.paxAttackBases, newTarget, forceAttack);

		return parentActivity.WithChild(base.GetAttackActivity(self, source, newTarget, allowMove, forceAttack, targetLineColor));
	}

	private class AttackFollowAttackActivity : Activity
	{
		private readonly Dictionary<Actor, AttackBase> paxAttackBases;
		private readonly Dictionary<Actor, AttackFollow> followAttacks;
		private readonly Dictionary<Actor, AttackFrontal> frontalAttacks;
		private readonly IFacing? facing;
		private readonly bool forceAttack;
		private readonly Target target;


		public AttackFollowAttackActivity(Actor self, Dictionary<Actor, AttackBase> paxAttackBases, in Target target, bool forceAttack)
		{
			this.paxAttackBases = paxAttackBases;
			this.target = target;
			this.forceAttack = forceAttack;
			this.facing = self.TraitOrDefault<IFacing>();
			this.followAttacks = paxAttackBases.Where(p => p.Value is AttackFollow).ToDictionary(p => p.Key, p => (AttackFollow)p.Value);
			this.frontalAttacks = paxAttackBases.Where(p => p.Value is AttackFrontal).ToDictionary(p => p.Key, p => (AttackFrontal)p.Value);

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

			// Since attached AttackFrontal actors cannot move nor turn, they don't need custom attack activity.
			// The reason is that the only action such actors can do, is just fire (thus simply calling Armaments in AttackAttachedCargo.DoAttack is sufficient).
		}

		public override bool Tick(Actor self)
		{
			if (!this.IsCanceling && !this.paxAttackBases.Values.Any(attack => attack.ChooseArmamentsForTarget(this.target, this.forceAttack).Any()))
				this.Cancel(self, true);

			if (this.TickChild(self))
				return true;

			if (this.IsCanceling)
				return true;

			foreach (var (actor, attack) in this.frontalAttacks)
			{
				if (attack.IsTraitDisabled || attack.IsTraitPaused)
					continue;

				// Continue with next AttackFrontal once none of the weapons are effective against it
				var armaments = attack.ChooseArmamentsForTarget(this.target, this.forceAttack).ToList();
				if (armaments.Count == 0)
					continue;

				// Update ranges. Exclude paused armaments except when ALL weapons are paused
				// (e.g. out of ammo), in which case use the paused, valid weapon with highest range.
				WDist minRange;
				WDist maxRange;

				var activeArmaments = armaments.Where(x => !x.IsTraitPaused).ToList();
				if (activeArmaments.Count != 0)
				{
					minRange = activeArmaments.Max(a => a.Weapon.MinRange);
					maxRange = activeArmaments.Min(a => a.MaxRange());
				}
				else
				{
					minRange = WDist.Zero;
					maxRange = armaments.Max(a => a.MaxRange());
				}

				var pos = self.CenterPosition;
				if (!this.target.IsInRange(pos, maxRange)
					|| (minRange.Length != 0 && this.target.IsInRange(pos, minRange)))
				{
					// Target is out of range, that needs to be handled by attack activity of base AttackFollow trait.
					continue;
				}

				if (this.facing != null && !attack.TargetInFiringArc(self, this.target, attack.Info.FacingTolerance))
				{
					// Don't queue a Turn activity: Executing a child takes an additional tick during which the target may have moved again.
					this.facing.Facing = Util.TickFacing(this.facing.Facing, (attack.GetTargetPosition(pos, this.target) - pos).Yaw, this.facing.TurnSpeed);

					// Attacking itself is performed in AttackAttachedCargo.DoAttack() (by calling armaments).
					// Final firing arc check is AttackAttachedCargo.CanAttack().
				}
			}

			return false;
		}

		public override void Cancel(Actor self, bool keepQueue = false)
		{
			base.Cancel(self, keepQueue);

			foreach (var (actor, _) in this.paxAttackBases)
			{
				actor.CurrentActivity?.ActivitiesImplementing<Activity>().FirstOrDefault()?.Cancel(actor);
			}
		}

		protected override void OnLastRun(Actor self)
		{
			foreach (var (actor, ab) in this.paxAttackBases)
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
}
