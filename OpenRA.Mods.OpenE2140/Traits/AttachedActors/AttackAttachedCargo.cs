using OpenRA.Activities;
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

public partial class AttackAttachedCargo : AttackFollow, INotifyPassengerEntered, INotifyPassengerExited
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
		if (this.paxAttackBases.Remove(passenger, out var ab) && ab is AttackFollow attackFollow)
		{
			// Clear the passenger's both RequestedTarget and OpportunityTarget so AutoTarget doesn't
			// pick up a stale cargo target after unloading.
			attackFollow.SetRequestedTarget(Target.Invalid, false);
			attackFollow.OnStopOrder(passenger);
		}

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

		var parentActivity = new AttackFollowAttackActivity(this, newTarget, forceAttack);

		return parentActivity.WithChild(base.GetAttackActivity(self, source, newTarget, allowMove, forceAttack, targetLineColor));
	}
}
