using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using System;
using System.Collections.Generic;
using System.Linq;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations
{

    // What a gizmo does to everyone around it as it goes off. Radius, damage and delay are the power's own formulas; those
    // that give monsters a damage of their own count it in monster health.
    public abstract class Trap : PowerScript
    {
        protected TickTimer UntilStrike => WaitTicks(User is ProximityTriggeredGizmo gizmo ? gizmo.StrikeTicks : 0);

        protected void Strike(float radius, DamageType type, (float Min, float Delta)? heroes, (float Min, float Delta)? monsters,
            Func<Actor, bool> reaches = null, Action<Actor> onHit = null)
        {
            if (User.World == null) return;
            // Armor and resistances are weighed against the attacker's level: at level 0 they would stop everything.
            User.Attributes[GameAttributes.Level] = World.Game.MonsterLevel;

            var caught = World.QuadTree.Query<Actor>(new DiIiS_NA.GameServer.Core.Types.Misc.Circle(User.Position.X, User.Position.Y, radius + 25f))
                .Where(a => a is Player or Minion or Hireling or Monster && a.Visible && !a.Dead &&
                            !a.Attributes[GameAttributes.Untargetable] && !World.PowerManager.IsDeletingActor(a) &&
                            PowerMath.Distance2D(User.Position, a.Position) - a.HitRadius <= radius && (reaches == null || reaches(a)))
                .ToLookup(a => a is Monster);
            Hit(caught[false], heroes);
            Hit(caught[true], monsters);

            void Hit(IEnumerable<Actor> targets, (float Min, float Delta)? damage)
            {
                if (damage is not var (min, delta)) return;
                var attack = new AttackPayload(this) { Targets = new TargetList { Actors = targets.ToList() } };
                attack.AddDamage(min, delta, type);
                if (onHit != null) attack.OnHit = hit => onHit(hit.Target);
                attack.Apply();
            }
        }

        protected (float, float) Formulas(int min, int delta) => (ScriptFormula(min), ScriptFormula(delta));

        protected void SpawnAround(int count, float minRange, float maxRange, params ActorSno[] kinds)
        {
            for (var i = 0; i < count; i++)
            {
                var spot = Enumerable.Range(0, 10).Select(_ => RandomDirection(User.Position, minRange, maxRange))
                    .FirstOrDefault(p => World.CheckLocationForFlag(p, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk));
                World.SpawnMonster(kinds[Rand.Next(kinds.Length)], spot ?? User.Position);
            }
        }
    }

    [ImplementsPowerSNO(102874)]
    public class PlantAttack : Trap
    {
        public override IEnumerable<TickTimer> Run()
        {
            yield return WaitSeconds(ScriptFormula(5));
            Strike(ScriptFormula(0), DamageType.Poison, Formulas(1, 2), Formulas(3, 4));
        }
    }

    [ImplementsPowerSNO(91261)]
    public class PunjiTrap : Trap
    {
        public override IEnumerable<TickTimer> Run()
        {
            yield return UntilStrike;
            Strike(ScriptFormula(2), DamageType.Physical, Formulas(0, 1), Formulas(4, 5), InSweep);
        }

        // The spikes swing through half of the circle (formula 3: 180 degrees), the one on the right of the model's facing.
        private bool InSweep(Actor target)
        {
            var facing = 2f * MathF.Atan2(User.RotationAxis?.Z ?? 0f, User.RotationW);
            float dx = target.Position.X - User.Position.X, dy = target.Position.Y - User.Position.Y;
            return dy * MathF.Cos(facing) - dx * MathF.Sin(facing) <= target.HitRadius;
        }
    }

    [ImplementsPowerSNO(95387)]
    public class PunjiTrapMirror : PunjiTrap;

    [ImplementsPowerSNO(175069)]
    public class DroppingLogTrap : Trap
    {
        public override IEnumerable<TickTimer> Run()
        {
            yield return UntilStrike;
            Strike(ScriptFormula(0), DamageType.Physical, Formulas(2, 3), Formulas(4, 5));
        }
    }

    [ImplementsPowerSNO(122327)]
    public class DemonMine : Trap
    {
        public override IEnumerable<TickTimer> Run()
        {
            yield return UntilStrike;
            Strike(ScriptFormula(0), DamageType.Physical, Formulas(1, 2), Formulas(5, 6),
                onHit: target => Knockback(target, ScriptFormula(3), ScriptFormula(4)));
        }
    }

    [ImplementsPowerSNO(189864)]
    public class CaveLarvaBurst : Trap
    {
        public override IEnumerable<TickTimer> Run()
        {
            yield return WaitSeconds(ScriptFormula(1));
            for (var second = 0; second < ScriptFormula(4); second++)
            {
                Strike(ScriptFormula(0), DamageType.Poison, Formulas(2, 3), Formulas(2, 3));
                yield return WaitSeconds(1f);
            }
        }
    }

    [ImplementsPowerSNO(234539)]
    public class BogPlantTrap : Trap
    {
        public override IEnumerable<TickTimer> Run()
        {
            yield return WaitSeconds(ScriptFormula(1));
            Strike(ScriptFormula(0), DamageType.Physical, Formulas(2, 3), Formulas(4, 5));
        }
    }

    [ImplementsPowerSNO(Sno)]
    public class OrdnanceMine : Trap
    {
        public const int Sno = 321168;

        public override IEnumerable<TickTimer> Run()
        {
            User.PlayEffectGroup(EvalTag(PowerKeys.Buff0EffectGroup));
            yield return WaitSeconds(ScriptFormula(3));
            if (User.World == null) yield break;
            (User as ProximityTriggeredGizmo)?.Collapse();
            yield return UntilStrike;
            Strike(ScriptFormula(0), DamageType.Physical, Formulas(1, 2), Formulas(1, 2));
        }
    }

    [ImplementsPowerSNO(330593)]
    public class FallingAsteroid : Trap
    {
        public override IEnumerable<TickTimer> Run()
        {
            yield return UntilStrike;
            Strike(ScriptFormula(2), DamageType.Physical, Formulas(0, 1), Formulas(0, 1));
        }
    }

    [ImplementsPowerSNO(442208)]
    public class SmallFallingAsteroid : FallingAsteroid;

    [ImplementsPowerSNO(330129)]
    public class MoltenAsteroid : Trap
    {
        public override IEnumerable<TickTimer> Run()
        {
            yield return UntilStrike;
            if (User.World == null) yield break;
            Strike(ScriptFormula(3), DamageType.Physical, Formulas(0, 1), Formulas(0, 1));

            var duration = ScriptFormula(5);
            var tick = ScriptFormula(6);
            SpawnEffect(ActorSno._x1_pand_ext_fallingrock_moltenpool, User.Position, 0, WaitSeconds(duration));
            for (var burnt = tick; burnt <= duration; burnt += tick)
            {
                yield return WaitSeconds(tick);
                var damage = (ScriptFormula(2) * tick, 0f);
                Strike(ScriptFormula(7), DamageType.Fire, damage, damage);
            }
        }
    }

    [ImplementsPowerSNO(292865)]
    public class AsteroidWithRocklings : Trap
    {
        public override IEnumerable<TickTimer> Run()
        {
            yield return UntilStrike;
            if (User.World == null) yield break;
            Strike(ScriptFormula(2), DamageType.Physical, Formulas(0, 1), Formulas(0, 1));
            // What Pandemonium's two rockling spawners (326505, 326517) bring out.
            SpawnAround((int)ScriptFormula(4) + Rand.Next((int)ScriptFormula(5) + 1), 0f, ScriptFormula(3),
                ActorSno._x1_portalguardianminion_melee_a, ActorSno._x1_portalguardianminion_ranged_a);
        }
    }

    // The data names the powers after the monsters; the cellars they stand in hold no others of the kind.
    public abstract class AmbushPile : Trap
    {
        protected abstract ActorSno Kind { get; }

        public override IEnumerable<TickTimer> Run()
        {
            SpawnAround((int)ScriptFormula(0) + Rand.Next((int)ScriptFormula(1) + 1), ScriptFormula(2), ScriptFormula(3), Kind);
            yield break;
        }
    }

    [ImplementsPowerSNO(433150)]
    public class SkeletonZombiePile : AmbushPile
    {
        protected override ActorSno Kind => ActorSno._p4_forest_zombie_male_skeleton_a;
    }

    [ImplementsPowerSNO(435467)]
    public class ScavengerPile : AmbushPile
    {
        protected override ActorSno Kind => ActorSno._scavenger_a;
    }

    [ImplementsPowerSNO(153000)]
    public class BelialBomb : PowerScript
    {
        public override IEnumerable<TickTimer> Run()
        {
            var Targets = User.GetActorsInRange(20f);
            TickTimer waitForImpact = WaitSeconds(1.3f - 0.1f);
            SpawnEffect(ActorSno._belial_groundbomb_pending, User.Position, 0, WaitSeconds(5f));
            yield return waitForImpact;
            SpawnEffect(ActorSno._belial_groundmeteor, User.Position, 0, WaitSeconds(3f));
            yield return waitForImpact;
            var Fire = SpawnEffect(ActorSno._belial_groundbomb_impact, User.Position, 0, WaitSeconds(3f));
            Fire.UpdateDelay = 1f;
            Fire.OnUpdate = () =>
            {
                AttackPayload Attack = new AttackPayload(this);
                // The power's formulas: a radius of 12 and three times the damage in all, here over the three seconds it burns.
                Attack.Targets = GetEnemiesInRadius(User.Position, 12f);
                Attack.AddWeaponDamage(1f, DamageType.Poison);
                Attack.OnHit = hitPayload =>
                {
                    if (hitPayload.Target is ActorSystem.Monster)
                    {
                        if (!hitPayload.Target.Dead)
                        {
                            var deathload = new DeathPayload(hitPayload.Context, hitPayload.DominantDamageType, hitPayload.Target, hitPayload.Target.HasLoot);
                            deathload.AutomaticHitEffects = hitPayload.AutomaticHitEffects;

                            if (deathload.Successful)
                            {
                                hitPayload.Target.Dead = true;
                                try
                                {
                                    if (hitPayload.OnDeath != null && hitPayload.AutomaticHitEffects)
                                        hitPayload.OnDeath(deathload);
                                }
                                catch { }
                                deathload.Apply();
                            }
                        }
                    }
                };
                Attack.Apply();
            };
            yield break;
        }
    }

    // Both count their damage in monster health alone: heroes break them on monsters.
    [ImplementsPowerSNO(186216)]
    public class WallCollapse : Trap
    {
        public override IEnumerable<TickTimer> Run()
        {
            yield return WaitSeconds(ScriptFormula(1));
            Strike(ScriptFormula(0), DamageType.Physical, null, Formulas(2, 3),
                onHit: target => AddBuff(target, new DebuffStunned(WaitSeconds(ScriptFormula(5)))));
        }
    }

    [ImplementsPowerSNO(30209)]
    public class CathedralTrap : Trap
    {
        public override IEnumerable<TickTimer> Run()
        {
            yield return WaitSeconds(EvalTag(PowerKeys.DestructableObjectDamageDelay));
            Strike(EvalTag(PowerKeys.PayloadParam0), DamageType.Physical, null,
                (EvalTag(PowerKeys.PhysicalDamageMin), EvalTag(PowerKeys.PhysicalDamageDelta)),
                onHit: target => AddBuff(target, new DebuffStunned(WaitSeconds(EvalTag(PowerKeys.StunDurationMin)))));
        }
    }

    [ImplementsPowerSNO(223284)]
    public class a4dun_spire_firewall : PowerScript
    {
        public override IEnumerable<TickTimer> Run()
        {
            yield return WaitSeconds(8f);
            bool inCombat = false;
            if (World.GetActorBySNO(ActorSno._butcher) != null)
                inCombat = true;

            if (inCombat == false)
            {
                (User as ActorSystem.Monster).Brain.DeActivate();
                yield break;
            }
            AddBuff(User, new Burn());
            var PowerData = (DiIiS_NA.Core.MPQ.FileFormats.Power)MPQStorage.Data.Assets[SNOGroup.Power][PowerSNO].Data;

        }
        [ImplementsPowerBuff(0)]
        public class Burn : PowerBuff
        {
            const float _damageRate = 1f;
            List<ActorSystem.Actor> Targets = null;
            EffectActor proxy = null;

            public override void Init()
            {
                Timeout = WaitSeconds(5f);

                proxy = SpawnProxy(User.Position, WaitSeconds(8.5f));
                proxy.PlayEffectGroup(224754);
            }

            public override bool Apply()
            {
                if (!base.Apply())
                    return false;

                return true;
            }

            public override void OnPayload(Payload payload)
            {
                if (payload.Target == Target && payload is HitPayload)
                {

                }
            }

            public override bool Update()
            {
                if (base.Update())
                    return true;

                Targets = proxy.GetActorsInRange(18f);
                foreach (var target in Targets)
                    if (target is PlayerSystem.Player || target is ActorSystem.Monster)
                    {
                        User.Attributes[GameAttributes.Damage_Min] = target.Attributes[GameAttributes.Hitpoints_Max] / 20f;
                        WeaponDamage(target, 1.5f, DamageType.Fire);
                    }
                return false;
            }

            public override void Remove()
            {
                base.Remove();
                if (proxy != null)
                    proxy.Destroy();
            }
        }

        [ImplementsPowerBuff(1)]
        public class FirstStageBuff : PowerBuff
        {
            const float _damageRate = 1f;

            public override void Init()
            {
                Timeout = WaitSeconds(5f);

            }

            public override bool Apply()
            {
                if (!base.Apply())
                    return false;

                return true;
            }

            public override void OnPayload(Payload payload)
            {
                if (payload.Target == Target && payload is HitPayload)
                {

                }
            }

            public override bool Update()
            {
                if (base.Update())
                    return true;

                return false;
            }

            public override void Remove()
            {
                base.Remove();

            }
        }
        [ImplementsPowerBuff(2)]
        public class SecondStageBuff : PowerBuff
        {
            const float _damageRate = 1f;

            public override void Init()
            {
                Timeout = WaitSeconds(5f);

            }

            public override bool Apply()
            {
                if (!base.Apply())
                    return false;

                return true;
            }

            public override void OnPayload(Payload payload)
            {
                if (payload.Target == Target && payload is HitPayload)
                {

                }
            }

            public override bool Update()
            {
                if (base.Update())
                    return true;

                return false;
            }

            public override void Remove()
            {
                base.Remove();

            }
        }
        [ImplementsPowerBuff(3)]
        public class ThirdStageBuff : PowerBuff
        {
            const float _damageRate = 1f;

            public override void Init()
            {
                Timeout = WaitSeconds(5f);

            }

            public override bool Apply()
            {
                if (!base.Apply())
                    return false;

                return true;
            }

            public override void OnPayload(Payload payload)
            {
                if (payload.Target == Target && payload is HitPayload)
                {

                }
            }

            public override bool Update()
            {
                if (base.Update())
                    return true;

                return false;
            }

            public override void Remove()
            {
                base.Remove();

            }
        }
    }

    [ImplementsPowerSNO(96925)]
    public class Butcher_FloorPanelFire : PowerScript
    {
        public override IEnumerable<TickTimer> Run()
        {
            if (!World.GetActorsBySNO(ActorSno._butcher).Any(b => !b.Dead))
                yield break;

            AddBuff(User, new Burn());
        }

        [ImplementsPowerBuff(0)]
        public class Burn : PowerBuff
        {
            // EffectGroups 201011..201471 delay the roaring flame particles by 120 ticks (2.0 s) after the honeycomb telegraph.
            private const float TelegraphSeconds = 2f;
            private const float DamageInterval = 0.5f;
            private const float PanelDamageRadius = 20f;
            private const float DamagePerTick = 0.75f;

            private EffectActor _proxy;
            private TickTimer _telegraphDone;
            private TickTimer _nextDamageTick;
            private Vector3D _damageCenter;

            public override void Init()
            {
                // SF2 Duration = RandomFloat(6, 8)
                var totalSeconds = 6f + (float)Rand.NextDouble() * 2f;
                Timeout = WaitSeconds(totalSeconds);
                _telegraphDone = WaitSeconds(TelegraphSeconds);

                var cyl = User.ActorData.Cylinder.Position;
                _damageCenter = new Vector3D(User.Position.X + cyl.X, User.Position.Y + cyl.Y, User.Position.Z);

                var (activeActor, activateEffect) = User.SNO switch
                {
                    ActorSno._butcherlair_floorpanel_upperleft_base => (ActorSno._butcherlair_floorpanel_upperleft_active, 201257),
                    ActorSno._butcherlair_floorpanel_uppermid_base => (ActorSno._butcherlair_floorpanel_uppermid_active, 201444),
                    ActorSno._butcherlair_floorpanel_upperright_base => (ActorSno._butcherlair_floorpanel_upperright_active, 201459),
                    ActorSno._butcherlair_floorpanel_midmiddle_base => (ActorSno._butcherlair_floorpanel_midmiddle_active, 201432),
                    ActorSno._butcherlair_floorpanel_lowerleft_base => (ActorSno._butcherlair_floorpanel_lowerleft_active, 201247),
                    ActorSno._butcherlair_floorpanel_lowermid_base => (ActorSno._butcherlair_floorpanel_lowermid_active, 201011),
                    ActorSno._butcherlair_floorpanel_lowerright_base => (ActorSno._butcherlair_floorpanel_lowerright_active, 201471),
                    _ => (ActorSno._generic_proxy_normal, 0),
                };

                _proxy = SpawnEffect(activeActor, User.Position, 0f, WaitSeconds(totalSeconds + 0.5f));
                if (activateEffect > 0)
                    _proxy.PlayEffectGroup(activateEffect);
            }

            public override bool Update()
            {
                if (base.Update())
                    return true;

                if (World == null || !World.GetActorsBySNO(ActorSno._butcher).Any(b => !b.Dead))
                    return true;

                if (!_telegraphDone.TimedOut)
                    return false;

                if (_nextDamageTick != null && !_nextDamageTick.TimedOut)
                    return false;

                _nextDamageTick = WaitSeconds(DamageInterval);
                foreach (var player in World.Players.Values)
                {
                    if (player.World == World && !player.Dead &&
                        PowerMath.Distance2D(player.Position, _damageCenter) <= PanelDamageRadius + player.HitRadius)
                        WeaponDamage(player, DamagePerTick, DamageType.Fire);
                }
                return false;
            }

            public override void Remove()
            {
                if (_proxy != null && _proxy.World != null)
                    _proxy.Destroy();
                _proxy = null;
                base.Remove();
            }
        }

        [ImplementsPowerBuff(1)]
        public class FirstStageBuff : PowerBuff
        {
            const float _damageRate = 1f;

            public override void Init()
            {
                Timeout = WaitSeconds(5f);

            }

            public override bool Apply()
            {
                if (!base.Apply())
                    return false;

                return true;
            }

            public override void OnPayload(Payload payload)
            {
                if (payload.Target == Target && payload is HitPayload)
                {

                }
            }

            public override bool Update()
            {
                if (base.Update())
                    return true;

                return false;
            }

            public override void Remove()
            {
                base.Remove();

            }
        }
        [ImplementsPowerBuff(2)]
        public class SecondStageBuff : PowerBuff
        {
            const float _damageRate = 1f;

            public override void Init()
            {
                Timeout = WaitSeconds(5f);

            }

            public override bool Apply()
            {
                if (!base.Apply())
                    return false;

                return true;
            }

            public override void OnPayload(Payload payload)
            {
                if (payload.Target == Target && payload is HitPayload)
                {

                }
            }

            public override bool Update()
            {
                if (base.Update())
                    return true;

                return false;
            }

            public override void Remove()
            {
                base.Remove();

            }
        }
        [ImplementsPowerBuff(3)]
        public class ThirdStageBuff : PowerBuff
        {
            const float _damageRate = 1f;

            public override void Init()
            {
                Timeout = WaitSeconds(5f);

            }

            public override bool Apply()
            {
                if (!base.Apply())
                    return false;

                return true;
            }

            public override void OnPayload(Payload payload)
            {
                if (payload.Target == Target && payload is HitPayload)
                {

                }
            }

            public override bool Update()
            {
                if (base.Update())
                    return true;

                return false;
            }

            public override void Remove()
            {
                base.Remove();

            }
        }
    }

    [ImplementsPowerSNO(108017)]
    public class a1dun_leor_BigFireGrate_Fire : PowerScript
    {
        public override IEnumerable<TickTimer> Run()
        {
            AddBuff(User, new Burn());
            yield return WaitSeconds(18f);
        }
        [ImplementsPowerBuff(0)]
        public class Burn : PowerBuff
        {
            const float _damageRate = 1f;
            List<ActorSystem.Actor> Targets = null;
            EffectActor proxy = null;

            public override void Init()
            {
                Timeout = WaitSeconds(8f);
                proxy = SpawnProxy(User.Position, WaitSeconds(8f));

                proxy.PlayEffectGroup(108018);
            }

            public override bool Apply()
            {
                if (!base.Apply())
                    return false;

                return true;
            }

            public override void OnPayload(Payload payload)
            {
                if (payload.Target == Target && payload is HitPayload)
                {

                }
            }

            public override bool Update()
            {
                if (base.Update())
                    return true;

                Targets = proxy.GetActorsInRange(18f);
                foreach (var target in Targets)
                    if (target is PlayerSystem.Player)
                        WeaponDamage(target, 1.5f, DamageType.Fire);

                return false;
            }

            public override void Remove()
            {
                base.Remove();

            }
        }
    }
}
