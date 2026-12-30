using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Minions;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Payloads;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Effect;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations
{
    // A buff whose every stack adds the same again, up to its most, and which takes back what it gave.
    public abstract class NecromancerStacks : PowerBuff
    {
        protected abstract void Change(int stacks);

        public override bool Apply()
        {
            if (!base.Apply()) return false;
            Change(1);
            Target.Attributes.BroadcastChangedIfRevealed();
            return true;
        }

        public override bool Stack(Buff buff)
        {
            var room = StackCount < MaxStackCount;
            base.Stack(buff);
            if (room) Change(1);
            Target.Attributes.BroadcastChangedIfRevealed();
            return true;
        }

        public override void Remove()
        {
            Change(-StackCount);
            base.Remove();
        }
    }

    #region BoneSpikes

    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.MainSkills.BoneSpikes)]
    public class BoneSpikes : ChanneledSkill
    {
        private static readonly float[] rangeDividers = new float[] { 8, 7, 6, 5, 4, 3, 2, 1.5f, 1.25f };

        private Vector3D _calcBeamEnd(float length)
        {
            return PowerMath.TranslateDirection2D(User.Position, TargetPosition,
                                                  new Vector3D(User.Position.X, User.Position.Y, TargetPosition.Z),
                                                  length);
        }

        public override void OnChannelOpen()
        {
            WaitForSpawn = true;
            WaitSeconds = ScriptFormula(26) / User.Attributes[GameAttributes.Attacks_Per_Second_Total];
            EffectsPerSecond = WaitSeconds;
        }

        public override void OnChannelClose()
        {
        }

        public override void OnChannelUpdated()
        {
            User.TranslateFacing(TargetPosition);

            AttackPayload attack = new AttackPayload(this);
            var defaultEff = ActorSno._p6_necro_bonespikes;
            if (Rune_B < 1)
            {
                if (Rune_D == 1)
                    defaultEff = ActorSno._p6_necro_bonespikes_d_ice_actorparticle;
                else if (Rune_E == 1)
                    defaultEff = ActorSno._p6_necro_bonespikes_e_blood_actorparticle;

                if (User.World.CheckLocationForFlag(TargetPosition, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowProjectile))
                {
                    EffectActor Explosion = SpawnEffect(defaultEff, TargetPosition, 0, WaitSeconds(0.4f));

                    Explosion.PlayEffect(Effect.PlayEffectGroup, RuneSelect(462185, 470458, 471513, 472538, 472598, 472762));
                    var targets = GetEnemiesInRadius(TargetPosition, 5f);

                    if (targets.Actors.Count > 0)
                        GeneratePrimaryResource(ScriptFormula(2));

                    if (Rune_A > 0)
                        foreach (var target in targets.Actors)
                            AddBuff(target, new DebuffStunned(WaitSeconds(ScriptFormula(7))));
                    if (Rune_D == 1)
                    {
                        WeaponDamage(targets, ScriptFormula(1), DamageType.Cold);
                        EffectActor Explosion1 = SpawnEffect(defaultEff, TargetPosition, 0, WaitSeconds(2f));
                        Explosion1.PlayEffect(Effect.PlayEffectGroup, 471410);
                        foreach (var target in targets.Actors)
                            AddBuff(target, new DebuffChilled(ScriptFormula(18), WaitSeconds(ScriptFormula(16))));
                    }
                    else if (Rune_C == 1)
                    {
                        // The enemy under the cursor and up to two near it, a pillar each.
                        var pillars = GetEnemiesInRadius(TargetPosition, ScriptFormula(15)).Actors
                            .OrderBy(enemy => PowerMath.Distance2D(enemy.Position, TargetPosition)).Take((int)ScriptFormula(13)).ToList();
                        if (targets.Actors.Count == 0) pillars.Clear();
                        foreach (var enemy in pillars)
                        {
                            SpawnEffect(defaultEff, enemy.Position, 0, WaitSeconds(0.4f)).PlayEffect(Effect.PlayEffectGroup, 472538);
                            WeaponDamage(enemy, ScriptFormula(30), DamageType.Poison);
                        }
                    }
                    else if (Rune_E == 1)
                    {
                        WeaponDamage(targets, ScriptFormula(1), DamageType.Physical);
                        foreach (var target in targets.Actors)
                            AddBuff(target, new Bleeding());
                    }
                    else
                        WeaponDamage(targets, ScriptFormula(1), DamageType.Physical);
                }
            }
            else
            {
                Vector3D range = TargetPosition - User.Position;

                bool regen = false;
                var struck = new HashSet<Actor>();
                float length = PowerMath.Distance2D(User.Position, TargetPosition);

                foreach (var divider in rangeDividers)
                {
                    var explosion = SpawnEffect(ActorSno._p6_necro_bonespikes, new Vector3D(User.Position.X + range.X / divider, User.Position.Y + range.Y / divider, TargetPosition.Z), 0, WaitSeconds(0.4f));
                    explosion.PlayEffect(Effect.PlayEffectGroup, 471513);
                    var targets = GetEnemiesInRadius(explosion.Position, 5f);
                    if (targets.Actors.Count > 0)
                        regen = true;
                    // The spikes of one line overlap, and each enemy is hurt by it once: more the further away it stands.
                    foreach (var enemy in targets.Actors.Where(struck.Add))
                        WeaponDamage(enemy, ScriptFormula(23) * (1f + ScriptFormula(24) *
                            Math.Min(PowerMath.Distance2D(User.Position, enemy.Position) / Math.Max(length, 1f), 1f)), DamageType.Physical);
                }

                if (regen)
                    GeneratePrimaryResource(ScriptFormula(28));
            }

        }

        public override IEnumerable<TickTimer> Main()
        {

            yield break;
        }

        [ImplementsPowerBuff(1)]
        class Bleeding : PowerBuff
        {
            private TickTimer _next;

            public override void Init()
            {
                Timeout = WaitSeconds(ScriptFormula(9) + 0.1f);
                _next = WaitSeconds(ScriptFormula(11));
            }

            public override bool Update()
            {
                if (_next.TimedOut)
                {
                    _next = WaitSeconds(ScriptFormula(11));
                    var share = ScriptFormula(11) / ScriptFormula(9);
                    WeaponDamage(Target, ScriptFormula(10) * share, DamageType.Physical);
                    ((Player) User).AddPercentageHP(ScriptFormula(12) * share * 100f);
                }
                return base.Update();
            }
        }
    }

    #endregion
    #region GrimScythe
    #region Content
    #endregion
    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.MainSkills.GrimScythe)]
    public class GrimScythe : Skill
    {
        public override IEnumerable<TickTimer> Main()
        {
            var powerData = (DiIiS_NA.Core.MPQ.FileFormats.Power)MPQStorage.Data.Assets[SNOGroup.Power][PowerSNO].Data;

            TargetPosition = PowerMath.TranslateDirection2D(User.Position, TargetPosition, User.Position, 7f);
            DamageType damageType = DamageType.Physical;
            if (Rune_E > 0) damageType = DamageType.Poison;
            else if (Rune_C > 0) damageType = DamageType.Cold;

            AttackPayload attack = new(this)
            {
                Targets = GetEnemiesInRadius(TargetPosition, 7f)
            };
            attack.AddWeaponDamage(ScriptFormula(2), damageType);
            attack.OnHit = hit =>
            {
                GeneratePrimaryResource(ScriptFormula(3));
                if (Rune_B > 0)
                {
                    if (hit.Target.Attributes[GameAttributes.Hitpoints_Cur] < (hit.Target.Attributes[GameAttributes.Hitpoints_Max_Total] * ScriptFormula(7)))
                        if (Rand.NextDouble() < ScriptFormula(8))
                            WeaponDamage(hit.Target, 99999f, DamageType.Physical);
                }
                else if (Rune_D > 0)
                {
                    WeaponDamage(hit.Target, ScriptFormula(14), DamageType.Physical);
                }
                else if (Rune_E > 0)
                {
                    if (RandomHelper.Next(1, 100) >= 85)
                    {
                        AddBuff(hit.Target, new DebuffChilled(0.75f, WaitSeconds(ScriptFormula(22))));
                    }
                }
                else if (Rune_C > 0)
                {

                    AddBuff(User, new FBuff());
                }
                else if (Rune_A > 0)
                {
                    ((Player) User).AddPercentageHP(1);
                }
            };
            attack.Apply();

            yield break;
        }

        public override float GetContactDelay()
        {
            return 0.5f;
        }
        [ImplementsPowerBuff(0, true)]
        public class ZBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(3);
                MaxStackCount = 10;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes[GameAttributes.Attacks_Per_Second_Percent] += 0.03f;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                if (stacked)
                {
                    base.Stack(buff);
                    User.Attributes[GameAttributes.Attacks_Per_Second_Percent] += 0.03f;
                    User.Attributes.BroadcastChangedIfRevealed();
                }
                return true;
            }
            public override void Remove()
            {
                User.Attributes[GameAttributes.Attacks_Per_Second_Percent] -= StackCount * 0.03f;
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
        [ImplementsPowerBuff(1, true)]
        public class FBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(ScriptFormula(11));
                MaxStackCount = (int)ScriptFormula(10);
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes[GameAttributes.Attacks_Per_Second_Percent] += ScriptFormula(9);
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                if (stacked)
                {
                    base.Stack(buff);
                    User.Attributes[GameAttributes.Attacks_Per_Second_Percent] += ScriptFormula(9);
                    User.Attributes.BroadcastChangedIfRevealed();
                }
                return true;
            }
            public override void Remove()
            {
                User.Attributes[GameAttributes.Attacks_Per_Second_Percent] -= StackCount * ScriptFormula(9);
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
        [ImplementsPowerBuff(2, true)]
        public class SBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(3);
                MaxStackCount = 10;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes[GameAttributes.Attacks_Per_Second_Percent] += 0.03f;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                if (stacked)
                {
                    base.Stack(buff);
                    User.Attributes[GameAttributes.Attacks_Per_Second_Percent] += 0.03f;
                    User.Attributes.BroadcastChangedIfRevealed();
                }
                return true;
            }
            public override void Remove()
            {
                User.Attributes[GameAttributes.Attacks_Per_Second_Percent] -= StackCount * 0.03f;
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
        [ImplementsPowerBuff(3, true)]
        public class TBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(3);
                MaxStackCount = 10;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes[GameAttributes.Attacks_Per_Second_Percent] += 0.03f;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                if (stacked)
                {
                    base.Stack(buff);
                    User.Attributes[GameAttributes.Attacks_Per_Second_Percent] += 0.03f;
                    User.Attributes.BroadcastChangedIfRevealed();
                }
                return true;
            }
            public override void Remove()
            {
                User.Attributes[GameAttributes.Attacks_Per_Second_Percent] -= StackCount * 0.03f;
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }

    }

    #endregion
    #region SiphonBlood
    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.MainSkills.SiphonBlood)]
    public class SiphonBlood : ChanneledSkill
    {
        const float MaxBeamLength = 40f;
        private Actor _beamEnd;
        private Actor Effect;
        private Vector3D _calcBeamEnd(float length)
        {
            return PowerMath.TranslateDirection2D(User.Position, TargetPosition,
                                                  new Vector3D(User.Position.X, User.Position.Y, TargetPosition.Z),
                                                  length);
        }

        public override void OnChannelOpen()
        {
            EffectsPerSecond = 0.5f;

            {
                _beamEnd = SpawnEffect(ActorSno._p6_necro_siphonblood_a_target_attractchunks, User.Position, 0, WaitInfinite());

            }
        }

        private bool _channelClosed;
        public override void OnChannelClose()
        {
            if (_channelClosed)
                return;
            _beamEnd?.Destroy();
            Effect?.Destroy();
            _channelClosed = true;
        }

        public override void OnChannelUpdated()
        {
            User.TranslateFacing(TargetPosition);
        }

        public override IEnumerable<TickTimer> Main()
        {
            var PowerData = (DiIiS_NA.Core.MPQ.FileFormats.Power)MPQStorage.Data.Assets[SNOGroup.Power][PowerSNO].Data;
            AttackPayload attack = new AttackPayload(this);
            {
                attack.Targets ??= new TargetList();
                attack.Targets.Actors ??= new List<Actor>();
                if (Target != null)
                    attack.Targets.Actors.Add(Target);
                DamageType DType = DamageType.Physical;
                if (Rune_A > 0) DType = DamageType.Cold;
                else if (Rune_D > 0) DType = DamageType.Poison;
                attack.AddWeaponDamage(3f, DType);
                attack.OnHit = hit =>
                {
                    Effect = SpawnProxy(hit.Target.Position);
                    Effect.AddComplexEffect(RuneSelect(467461, 467557, 467500, 467643, 469460, 469275), _beamEnd);
                    AddBuff(hit.Target, new DebuffChilled(0.3f, WaitSeconds(0.5f)));
                    ((Player) User).AddPercentageHP(2);
                    if (Rune_C < 1)
                        GeneratePrimaryResource(15f);

                };

                if (Rune_E > 0)
                {
                    ((Player) User).VacuumPickupHealthOrb(40f);
                }
                else if (Rune_A > 0)
                {
                    AddBuff(Target, new DebuffChilled(0.75f, WaitSeconds(1f)));
                }
                else if (Rune_D > 0)
                {
                    AddBuff(User, new BustBuff());
                }
                else if (Rune_B > 0)
                {
                    if (User.Attributes[GameAttributes.Hitpoints_Cur] == User.Attributes[GameAttributes.Hitpoints_Max_Total])
                        GeneratePrimaryResource(5f);
                }
                else if (Rune_C > 0)
                {
                    ((Player) User).AddPercentageHP(4);
                }
            }
            attack.Apply();
            yield break;
        }
        [ImplementsPowerBuff(6, true)]
        public class BustBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(3);
                MaxStackCount = 10;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes[GameAttributes.Damage_Weapon_Percent_Total] += 0.1f;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                if (stacked)
                {
                    base.Stack(buff);
                    User.Attributes[GameAttributes.Damage_Weapon_Percent_Total] += 0.1f;
                    User.Attributes.BroadcastChangedIfRevealed();
                }
                return true;
            }
            public override void Remove()
            {
                User.Attributes[GameAttributes.Damage_Weapon_Percent_Total] -= StackCount * 0.1f;
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }

    }

    #endregion
    #region BoneSpear
    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.SecondrySkills.BoneSpear)]
    public class BoneSpear : Skill
    {
        #region Content
        #endregion
        public override IEnumerable<TickTimer> Main()
        {
            var PowerData = (DiIiS_NA.Core.MPQ.FileFormats.Power)MPQStorage.Data.Assets[SNOGroup.Power][PowerSNO].Data;

            UsePrimaryResource(EvalTag(PowerKeys.ResourceCost));
            if (Rune_E > 0)
            {
                AttackPayload attack = new AttackPayload(this);
                attack.Targets = GetEnemiesInArcDirection(User.Position, TargetPosition, ScriptFormula(18), ScriptFormula(14));
                attack.AddWeaponDamage(ScriptFormula(15), DamageType.Physical);
                attack.OnHit = hit =>
                {};
                attack.Apply();
            }
            else
            {
                var actor = ActorSno._p6_necro_bonespear01_ghostly;
                if (Rune_C > 0)
                    actor = ActorSno._p6_necro_bonespear01_decay;
                if (Rune_A > 0)
                    actor = ActorSno._p6_necro_bonespear01;
                if (Rune_D > 0)
                {
                    actor = ActorSno._p6_necro_bonespear01_blood;
                    ((Player) User).AddPercentageHP(-ScriptFormula(9) * 100f);
                }
                var projectile = new Projectile(this, actor, User.Position);
                projectile.Position.Z += 5f;
                int pierced = 0;
                DamageType damageType = DamageType.Physical;

                projectile.OnCollision = (hit) =>
                {
                    if (Rune_B > 0)
                    {
                        foreach (var target in GetEnemiesInRadius(hit.Position, ScriptFormula(7)).Actors)
                        {
                            WeaponDamage(target, ScriptFormula(0), DamageType.Physical);
                        }

                        hit.PlayEffect(Effect.PlayEffectGroup, 465209);
                        projectile.Destroy();
                    }
                    else
                    {
                        if (Rune_C > 0)
                        {
                            damageType = DamageType.Poison;
                        }
                        if (Rune_A > 0)
                        {
                            damageType = DamageType.Cold;
                            AddBuff(hit, new SBuff());
                            AddBuff(User, new FBuff());
                        }

                        hit.PlayEffect(Effect.PlayEffectGroup, 456994);
                        var damage = ScriptFormula(Rune_D > 0 ? 10 : 0);
                        if (Rune_C > 0) damage *= 1f + ScriptFormula(8) * pierced++;
                        WeaponDamage(hit, damage, damageType);
                    }

                };

                projectile.Launch(TargetPosition, ScriptFormula(17));

                projectile.OnUpdate = () =>
                {
                };

                yield return WaitSeconds(5f);
            }
            yield break;
        }

        [ImplementsPowerBuff(0)]
        public class FirstBuff : PowerBuff
        {
            const float _damageRate = 1f;

            public override void Init()
            {
                Timeout = WaitSeconds(3f);
            }

            public override void OnPayload(Payload payload)
            {
                if (payload.Target == Target && payload is HitPayload)
                {

                }
            }
        }

        [ImplementsPowerBuff(1, true)]
        public class FBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(3);
                MaxStackCount = 10;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes[GameAttributes.Attacks_Per_Second_Percent] += 0.03f;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                if (stacked)
                {
                    base.Stack(buff);
                    User.Attributes[GameAttributes.Attacks_Per_Second_Percent] += 0.03f;
                    User.Attributes.BroadcastChangedIfRevealed();
                }
                return true;
            }
            public override void Remove()
            {
                User.Attributes[GameAttributes.Attacks_Per_Second_Percent] -= StackCount * 0.03f;
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
        [ImplementsPowerBuff(2, true)]
        public class SBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(3);
                MaxStackCount = 10;
            }
            public override bool Apply()
            {

                if (!base.Apply())
                    return false;
                Target.Attributes[GameAttributes.Attacks_Per_Second_Percent] -= 0.2f;
                Target.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                if (stacked)
                {
                    base.Stack(buff);
                }
                return true;
            }
            public override void Remove()
            {
                Target.Attributes[GameAttributes.Attacks_Per_Second_Percent] += 0.2f;
                Target.Attributes.BroadcastChangedIfRevealed();

                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
    }
    #endregion
    #region SummonSkeletalMage
    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.SecondrySkills.SkeletalMage)]
    public class SummonSkeletalMage : Skill
    {
        public float Count = 0;
        #region Content
        #endregion
        public override IEnumerable<TickTimer> Main()
        {

            if (Rune_B > 0)
            {
                Count = User.Attributes[GameAttributes.Resource_Cur, (int)((Player) User).Toon.HeroTable.PrimaryResource];
                UsePrimaryResource(Count);
            }
            else if (Rune_C > 0)
            {
                ((Player)User).AddPercentageHP(-ScriptFormula(13) * 100f);
                UsePrimaryResource(EvalTag(PowerKeys.ResourceCost));
            }
            else
                UsePrimaryResource(EvalTag(PowerKeys.ResourceCost));

            var dataOfSkill = MPQStorage.Data.Assets[SNOGroup.Power][PowerSNO].Data;

            var mage = new SkeletalMage(
                World,
                this,
                0,
                RuneSelect(
                    ActorSno._p6_necro_skeletonmage_a,
                    ActorSno._p6_necro_skeletonmage_b,
                    ActorSno._p6_necro_skeletonmage_c,
                    ActorSno._p6_necro_skeletonmage_d,
                    ActorSno._p6_necro_skeletonmage_e,
                    ActorSno._p6_necro_skeletonmage_f_archer
                )
            );
            mage.Brain.DeActivate();

            mage.Scale = 1.2f;
            mage.Position = RandomDirection(TargetPosition, 3f, 8f);
            mage.Attributes[GameAttributes.Untargetable] = true;
            mage.EnterWorld(mage.Position);
            yield return WaitSeconds(0.05f);

            mage.Brain.Activate();
            mage.PlayEffectGroup(RuneSelect(472276, 472596, 472614, 472718, 472781, 472803));
            ((MinionBrain)mage.Brain).PresetPowers.Clear();
            if (Rune_D > 0)
                AddBuff(mage, new Decay());
            else if (Rune_E > 0)
                ((MinionBrain)mage.Brain).AddPresetPower(30499);
            else
                ((MinionBrain)mage.Brain).AddPresetPower(466879);

            mage.Attributes[GameAttributes.Untargetable] = false;
            mage.Attributes.BroadcastChangedIfRevealed();
            yield break;
        }
        // Contamination: the mage does not attack, it rots what stands around it.
        [ImplementsPowerBuff(7)]
        class Decay : PowerBuff
        {
            private TickTimer _next;

            public override void Init() => _next = WaitSeconds(1f);

            public override bool Update()
            {
                if (_next.TimedOut)
                {
                    _next = WaitSeconds(1f);
                    WeaponDamage(GetEnemiesInRadius(Target.Position, ScriptFormula(16)), ScriptFormula(15), DamageType.Poison);
                }
                return base.Update();
            }
        }

        // Skeleton Archer: each hit quickens the hero.
        [ImplementsPowerBuff(6, true)]
        public class ArcherHaste : NecromancerStacks
        {
            public override void Init()
            {
                Timeout = WaitSeconds(ScriptFormula(20));
                MaxStackCount = (int)ScriptFormula(19);
            }

            protected override void Change(int stacks) => Target.Attributes[GameAttributes.Attacks_Per_Second_Percent] += stacks * ScriptFormula(18);
        }

        [ImplementsPowerBuff(1)]
        public class BustBuff1 : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(3);
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override void Remove()
            {
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
        [ImplementsPowerBuff(2)]
        public class BustBuff2 : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(3);
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override void Remove()
            {
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
        [ImplementsPowerBuff(3, true)]
        class SkeletalMageBuff : PowerBuff
        {
            public SkeletalMageBuff()
            {
            }

            public override void OnPayload(Payload payload)
            {

            }
        }
        [ImplementsPowerBuff(4)]
        public class BustBuff4 : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(3);
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override void Remove()
            {
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }

        [ImplementsPowerBuff(5)]
        public class BustBuff5 : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(3);
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override void Remove()
            {
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }

        [ImplementsPowerBuff(6)]
        public class BustBuff6 : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(3);
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override void Remove()
            {
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }

        [ImplementsPowerBuff(7)]
        public class BustBuff7 : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(3);
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override void Remove()
            {
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }

        [ImplementsPowerBuff(8)]
        public class BustBuff8 : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(3);
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override void Remove()
            {
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }

    }
    #endregion
    #region DeathNova
    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.SecondrySkills.DeathNova)]
    public class DeathNova : Skill
    {
        #region Content
        #endregion
        public override IEnumerable<TickTimer> Main()
        {

            UsePrimaryResource(EvalTag(PowerKeys.ResourceCost));
            float Radius = ScriptFormula(1);
            float Dmg = ScriptFormula(0);
            DamageType DType = DamageType.Poison;
            User.PlayEffectGroup(RuneSelect(474458, 474459, 474460, 474461, 474462, 474463));
            int boomEffect = 474290;
            if (Rune_E > 0)
                switch (((Player) User).SpecialComboIndex)
                {
                    case 0:
                        ((Player) User).SpecialComboIndex++;
                        boomEffect = 474410;
                        break;
                    case 1:
                        Radius = 30f;
                        ((Player) User).SpecialComboIndex++;
                        boomEffect = 474432;
                        break;
                    case 2:
                        Radius = 35f;
                        ((Player) User).SpecialComboIndex = 0;
                        boomEffect = 474421;
                        break;
                }
            else ((Player) User).SpecialComboIndex = 0;
            if (Rune_A > 0)
            {
                Dmg = ScriptFormula(4);
                boomEffect = 466321;
                DType = DamageType.Physical;
            }
            else if (Rune_B > 0)
            {
                Dmg = ScriptFormula(5);
                Radius = ScriptFormula(6);
                boomEffect = 466324;
                DType = DamageType.Physical;
            }
            else if (Rune_C > 0)
            {
                ((Player) User).AddPercentageHP(-EvalTag(PowerKeys.HealthCost) * 100f);
                Dmg = ScriptFormula(7);
                boomEffect = 462662;
                DType = DamageType.Physical;
            }
            else if (Rune_D > 0)
            {
                boomEffect = 472863;
                DType = DamageType.Poison;
                var Proxy = SpawnProxy(User.Position, new TickTimer(User.World.Game, 300));
                Proxy.PlayEffectGroup(471115);
                foreach (var act in GetEnemiesInRadius(User.Position, ScriptFormula(12)).Actors)
                {
                    AddBuff(act, new DebuffChilled(ScriptFormula(10), WaitSeconds(ScriptFormula(11))));
                }
            }
            User.PlayEffectGroup(boomEffect);
            AttackPayload attack = new AttackPayload(this)
            {
                Targets = GetEnemiesInRadius(User.Position, Radius)
            };
            attack.AddWeaponDamage(Dmg, DType);
            attack.OnHit = hit =>
            {
                if (Rune_A > 0)
                    ((Player) User).AddPercentageHP(ScriptFormula(3) * 100f);
            };

            attack.Apply();
            yield break;
        }
    }
    #endregion
    #region CorpseExlosion

    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.ExtraSkills.CorpseExlosion)]
    public class CorpseExplosion : Skill
    {
        public override IEnumerable<TickTimer> Main()
        {
            float radius = ScriptFormula(0);
            float damage = ScriptFormula(1);
            DamageType damageType = DamageType.Physical;

            var powerData = (DiIiS_NA.Core.MPQ.FileFormats.Power)MPQStorage.Data.Assets[SNOGroup.Power][PowerSNO].Data;

            var point = SpawnEffect(ActorSno._p6_necro_bonespikes, TargetPosition, 0, WaitSeconds(0.2f));
            point.PlayEffect(Effect.PlayEffectGroup, RuneSelect(459954, 473926, 459954, 473907, 459954, 473864));

            var actors = User.Attributes[GameAttributes.Necromancer_Corpse_Free_Casting]
                ? new List<uint> { User.World.SpawnMonster(ActorSno._p6_necro_corpse_flesh, TargetPosition).GlobalID }
                // Close Quarters takes the corpses around the hero.
                : User.GetActorsInRange(Rune_C > 0 ? User.Position : TargetPosition, ScriptFormula(Rune_C > 0 ? 2 : 18))
                    .Where(x => x.SNO == ActorSno._p6_necro_corpse_flesh).Select(x => x.GlobalID).Take((int)ScriptFormula(3)).ToList();

            if (Rune_D > 0)
            {
                radius = ScriptFormula(9);
            }
            else if (Rune_C > 0)
            {
                damage = ScriptFormula(11);
                damageType = DamageType.Poison;
            }
            else if (Rune_A > 0)
            {
                damageType = DamageType.Poison;
            }

            foreach (var actor in actors)
            {
                if (Rune_B > 0)
                {
                    var bomb = World.GetActorByGlobalId(actor);
                    var nearestEnemy = GetEnemiesInRadius(bomb.Position, ScriptFormula(15)).Actors
                        .MinBy(enemy => PowerMath.Distance2D(enemy.Position, bomb.Position));
                    if (nearestEnemy != null)
                        bomb.Teleport(nearestEnemy.Position);
                    ((Player) User).AddPercentageHP(-ScriptFormula(10) * 100f);
                }

                var explosionEffect = SpawnEffect(
                    ActorSno._p6_necro_corpseexplosion_projectile_spawn,
                    World.GetActorByGlobalId(actor).Position,
                    ActorSystem.Movement.MovementHelpers.GetFacingAngle(User, World.GetActorByGlobalId(actor)),
                    WaitSeconds(0.2f)
                );
                explosionEffect.PlayEffect(Effect.PlayEffectGroup,
                    RuneSelect(457183, 471539, 471258, 471249, 471247, 471236));
                explosionEffect.UpdateDelay = 0.1f;

                explosionEffect.OnUpdate = () =>
                {
                    explosionEffect.OnUpdate = null;
                    AttackPayload attack = new(this)
                    {
                        // Shrapnel flies away from the hero.
                        Targets = Rune_A > 0
                            ? GetEnemiesInArcDirection(explosionEffect.Position, PowerMath.TranslateDirection2D(User.Position, explosionEffect.Position,
                                explosionEffect.Position, 10f), ScriptFormula(6), ScriptFormula(5))
                            : GetEnemiesInRadius(explosionEffect.Position, radius)
                    };

                    if (Rune_E > 0)
                        damageType = DamageType.Cold;

                    attack.AddWeaponDamage(damage, damageType);
                    attack.OnHit = hitPayload =>
                    {
                        if (Rune_E > 0)
                            AddBuff(hitPayload.Target, new DebuffFrozen(WaitSeconds(ScriptFormula(7))));
                    };
                    attack.Apply();
                };
                World.GetActorByGlobalId(actor).Destroy();
            }

            yield break;
        }
    }

    #endregion
    #region CorpseLance

    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.ExtraSkills.CorpseLance)]
    public class CorpseLance : ChanneledSkill
    {

        private bool WaitTo(TickTimer timer)
        {
            while (timer.TimedOut != true)
            {

            }
            return true;
        }

        private Vector3D _calcBeamEnd(float length)
        {
            return PowerMath.TranslateDirection2D(User.Position, TargetPosition,
                                                  new Vector3D(User.Position.X, User.Position.Y, TargetPosition.Z),
                                                  length);
        }

        public override void OnChannelOpen()
        {
            WaitForSpawn = true;
            WaitSeconds = 0.75f;
            EffectsPerSecond = 0.75f;
        }

        public override void OnChannelClose()
        {

        }

        public override void OnChannelUpdated()
        {
            User.TranslateFacing(TargetPosition);
            Actor Flesh = null;
            if (User.Attributes[GameAttributes.Necromancer_Corpse_Free_Casting] == true)
            {
                Flesh = User;
            }
            else
                Flesh = User.GetActorsInRange<ActorSystem.Implementations.NecromancerFlesh>(ScriptFormula(1)).FirstOrDefault();
            if (Flesh == null || Target == null) return;
            var PowerData = (DiIiS_NA.Core.MPQ.FileFormats.Power)MPQStorage.Data.Assets[SNOGroup.Power][PowerSNO].Data;
            DamageType DType = DamageType.Physical;
            var Explosion = SpawnEffect(ActorSno._p6_necro_corpseexplosion_projectile, Flesh.Position, 0, WaitSeconds(0.2f));
            Explosion.PlayEffect(Effect.PlayEffectGroup, 457183);
            var Proxy = SpawnProxy(Flesh.Position, new TickTimer(User.World.Game, 300));
            if (User.Attributes[GameAttributes.Necromancer_Corpse_Free_Casting] == false)
                Flesh.Destroy();
            if (Rune_E > 0 || Rune_A > 0)
                DType = DamageType.Poison;
            if (Rune_B > 0)
                DType = DamageType.Cold;

            foreach (var plr in User.World.Players.Values)
            {
                plr.InGameClient.SendMessage(new EffectGroupACDToACDMessage()
                {
                    EffectSNOId = RuneSelect(468032, 468032, 468240, 467966, 468032, 474474),
                    ActorID = Proxy.DynamicID(plr),
                    TargetID = Target.DynamicID(plr)
                });
                plr.InGameClient.SendMessage(new EffectGroupACDToACDMessage()
                {
                    EffectSNOId = 474690,
                    ActorID = Target.DynamicID(plr),
                    TargetID = Proxy.DynamicID(plr)
                });
            }

            if (Rune_C > 0)
            {
                ((Player) User).AddPercentageHP(-ScriptFormula(8) * 100f);
                var newProxy = SpawnProxy(User.Position, new TickTimer(User.World.Game, 300));

                foreach (var plr in User.World.Players.Values)
                {
                    plr.InGameClient.SendMessage(new EffectGroupACDToACDMessage()
                    {
                        EffectSNOId = RuneSelect(468032, 468032, 468240, 467966, 468032, 474474),
                        ActorID = newProxy.DynamicID(plr),
                        TargetID = Target.DynamicID(plr)
                    });
                    plr.InGameClient.SendMessage(new EffectGroupACDToACDMessage()
                    {
                        EffectSNOId = 474690,
                        ActorID = Target.DynamicID(plr),
                        TargetID = newProxy.DynamicID(plr)
                    });
                }

                TickTimer timeout = new SecondsTickTimer(Target.World.Game, 0.4f);
                var boom = Task<bool>.Factory.StartNew(() => WaitTo(timeout));
                boom.ContinueWith(delegate
                {
                    Target.PlayEffect(Effect.PlayEffectGroup, 456994);
                    WeaponDamage(Target, ScriptFormula(17), DType);
                });

            }

            TickTimer Timeout = new SecondsTickTimer(Target.World.Game, 0.4f);
            var Boom = Task<bool>.Factory.StartNew(() => WaitTo(Timeout));
            Boom.ContinueWith(delegate
            {
                Target.PlayEffect(Effect.PlayEffectGroup, 456994);
                WeaponDamage(Target, ScriptFormula(0), DType);

                if (Rune_A > 0 && Rand.NextDouble() < ScriptFormula(9))
                {
                    var NewProxy = SpawnProxy(Target.Position, new TickTimer(User.World.Game, 300));
                    Actor NewTarget = null;
                    var NearTargets = GetEnemiesInRadius(Target.Position, ScriptFormula(10)).Actors;

                    foreach (var en in NearTargets) if (en is Monster && en != Target) { NewTarget = en; break; }

                    if (NewTarget != null)
                    {
                        foreach (var plr in User.World.Players.Values)
                        {
                            plr.InGameClient.SendMessage(new EffectGroupACDToACDMessage()
                            {
                                EffectSNOId = RuneSelect(468032, 468032, 468240, 467966, 468032, 474474),
                                ActorID = NewProxy.DynamicID(plr),
                                TargetID = NewTarget.DynamicID(plr)
                            });
                            plr.InGameClient.SendMessage(new EffectGroupACDToACDMessage()
                            {
                                EffectSNOId = 474690,
                                ActorID = NewTarget.DynamicID(plr),
                                TargetID = NewProxy.DynamicID(plr)
                            });
                        }

                        TickTimer Timeout1 = new SecondsTickTimer(Target.World.Game, 0.3f);
                        var Boom = Task<bool>.Factory.StartNew(() => WaitTo(Timeout1));
                        Boom.ContinueWith(delegate
                        {
                            NewTarget.PlayEffect(Effect.PlayEffectGroup, 456994);
                            WeaponDamage(NewTarget, ScriptFormula(0), DType);
                        });
                    }
                }
                else if (Rune_D > 0)
                {
                    AddBuff(Target, new DebuffStunned(WaitSeconds(ScriptFormula(12))));
                }
                else if (Rune_B > 0)
                {
                    AddBuff(Target, new BustBuff2());
                }
                else if (Rune_E > 0)
                {
                    AddBuff(Target, new BustBuff3());
                }
            });
        }

        public override IEnumerable<TickTimer> Main()
        {

            yield break;
        }

        // Brittle Touch: each lance makes the enemy easier to crit.
        [ImplementsPowerBuff(2, true)]
        public class BustBuff2 : NecromancerStacks
        {
            public override void Init()
            {
                Timeout = WaitSeconds(ScriptFormula(6));
                MaxStackCount = (int)ScriptFormula(7);
            }

            protected override void Change(int stacks) => Target.Attributes[GameAttributes.Bonus_Chance_To_Be_Crit_Hit] += stacks * ScriptFormula(5);
        }

        // Shredding Splinters: each lance slows the enemy and weakens its blows.
        [ImplementsPowerBuff(3, true)]
        public class BustBuff3 : NecromancerStacks
        {
            public override void Init()
            {
                Timeout = WaitSeconds(ScriptFormula(13));
                MaxStackCount = (int)ScriptFormula(16);
            }

            protected override void Change(int stacks)
            {
                Target.Attributes[GameAttributes.Movement_Scalar_Reduction_Percent] += stacks * ScriptFormula(15);
                Target.Attributes[GameAttributes.Damage_Done_Reduction_Percent] += stacks * ScriptFormula(14);
            }
        }
    }
    #endregion
    #region Devour
    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.ExtraSkills.Devour)]
    public class Devour : Skill
    {
        #region Content
        #endregion
        public override IEnumerable<TickTimer> Main()
        {
            var DataOfSkill = MPQStorage.Data.Assets[SNOGroup.Power][PowerSNO].Data;
            var Flesh = User.GetActorsInRange<ActorSystem.Implementations.NecromancerFlesh>(60f);
            foreach (var act in Flesh)
            {
                var Proxy = SpawnProxy(User.Position, new TickTimer(User.World.Game, 300));

                foreach (var plr in User.World.Players.Values)
                {
                    plr.InGameClient.SendMessage(new EffectGroupACDToACDMessage()
                    {
                        EffectSNOId = RuneSelect(467193, 462750, 467228, 470480, 470547, 470573),
                        TargetID = Proxy.DynamicID(plr),
                        ActorID = act.DynamicID(plr)
                    });
                }
                act.PlayEffectGroup(RuneSelect(467200, 462756, 467230, 470482, 470549, 470574));
                act.Destroy();
                GeneratePrimaryResource(ScriptFormula(2));

                if (Rune_A > 0)
                    ((Player) User).AddPercentageHP(ScriptFormula(1) * 100f);
                else if (Rune_E > 0)
                    AddBuff(User, new SBuff());
                else if (Rune_C > 0)
                    AddBuff(User, new TBuff());
                else if (Rune_B > 0)
                    foreach (var minion in User.GetActorsInRange<Minion>(60f))
                    {
                        if (((Player) User).FindFollowerIndex(minion.SNO) == 0)
                            break;
                        else
                        {
                            minion.Destroy();
                            GeneratePrimaryResource(ScriptFormula(2));
                        }
                    }
                User.Attributes.BroadcastChangedIfRevealed();

            }

            yield break;
        }

        [ImplementsPowerBuff(0, true)]
        public class FBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(2);
                MaxStackCount = 20;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes[GameAttributes.Hitpoints_Max_Percent_Bonus_Multiplicative] += 0.3f;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                if (stacked)
                {
                    base.Stack(buff);
                    User.Attributes[GameAttributes.Hitpoints_Max_Percent_Bonus_Multiplicative] += 0.3f;
                    User.Attributes.BroadcastChangedIfRevealed();
                }
                return true;
            }
            public override void Remove()
            {
                User.Attributes[GameAttributes.Hitpoints_Max_Percent_Bonus_Multiplicative] -= StackCount * 0.3f;
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
        [ImplementsPowerBuff(1, true)]
        public class SBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(ScriptFormula(6));
                MaxStackCount = (int)ScriptFormula(10);
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes[GameAttributes.Hitpoints_Max_Percent_Bonus_Multiplicative] += ScriptFormula(5);
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                if (stacked)
                {
                    base.Stack(buff);
                    User.Attributes[GameAttributes.Hitpoints_Max_Percent_Bonus_Multiplicative] += ScriptFormula(5);
                    User.Attributes.BroadcastChangedIfRevealed();
                }

                return true;
            }
            public override void Remove()
            {
                User.Attributes[GameAttributes.Hitpoints_Max_Percent_Bonus_Multiplicative] -= StackCount * ScriptFormula(5);
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
        [ImplementsPowerBuff(2, true)]
        public class TBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(ScriptFormula(8));
                MaxStackCount = (int)ScriptFormula(9);
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                ((Player) User).DecreaseUseResourcePercent += ScriptFormula(7);

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                if (stacked)
                {
                    base.Stack(buff);
                    User.Attributes.BroadcastChangedIfRevealed();
                    ((Player) User).DecreaseUseResourcePercent += ScriptFormula(7);
                }
                return true;
            }
            public override void Remove()
            {
                User.Attributes.BroadcastChangedIfRevealed();
                ((Player) User).DecreaseUseResourcePercent -= StackCount * ScriptFormula(7);
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
    }
    #endregion
    #region Revive
    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.ExtraSkills.Revive)]
    public class Revive : Skill
    {
        #region Content

        #endregion
        public override IEnumerable<TickTimer> Main()
        {
            var skillData = MPQStorage.Data.Assets[SNOGroup.Power][PowerSNO].Data;
            var Proxy = SpawnProxy(TargetPosition, new TickTimer(User.World.Game, 300));
            var Flesh = Proxy.GetActorsInRange<ActorSystem.Implementations.NecromancerFlesh>(20f);
            bool Resurrected = false;

            Proxy.PlayEffectGroup(RuneSelect(465009, 465021, 465016, 465027, 465011, 465026));
            foreach (var act in Flesh)
            {
                if (((Player) User).Revived.Count < 10)
                {
                    var Temp = User.World.SpawnMonster((ActorSno)act.Attributes[GameAttributes.Necromancer_Corpse_Source_Monster_SNO], act.Position);
                    var RevivedTemp = new Minion(User.World, Temp.SNO, User, Temp.Tags, false, true);
                    Temp.Destroy();

                    RevivedTemp.EnterWorld(act.Position);
                    if (Rune_A < 1)
                        act.Destroy();
                    if (Rune_D > 0)
                    {
                        RevivedTemp.LifeTime = TickTimer.WaitSeconds(User.World.Game, 10f);
                        RevivedTemp.DamageCoefficient *= 1f + ScriptFormula(10);
                    }
                    if (Rune_B > 0)
                    {
                        ((Player) User).AddPercentageHP(-ScriptFormula(6) * 100f);
                        RevivedTemp.DamageCoefficient *= 1f + ScriptFormula(7);
                    }
                    RevivedTemp.SetBrain(new AISystem.Brains.MinionBrain(RevivedTemp));
                    RevivedTemp.Brain.Activate();
                    RevivedTemp.PlayEffectGroup(RuneSelect(464739, 464900, 464872, 464954, 464859, 464746));
                    ((Player) User).Revived.Add(RevivedTemp);
                    GameSystem.SetDungeonRun.OnRevive(User);
                    Resurrected = true;
                    RevivedTemp.Attributes[GameAttributes.Team_Override] = 1;
                    RevivedTemp.Attributes.BroadcastChangedIfRevealed();
                }
                else
                    break;
            }
            if (Resurrected)
                if (Rune_E > 0)
                {
                    var enemies = Proxy.GetActorsInRange<Monster>(20f);
                    foreach (var enemy in enemies)
                        AddBuff(enemy, new DebuffFeared(WaitSeconds(3f)));
                }

            yield break;
        }

    }
    #endregion
    #region CommandSkeleton
    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.ExtraSkills.CommandSkeleton)]
    public class CommandSkeleton : Skill
    {
        #region Content
        #endregion

        public override IEnumerable<TickTimer> Main()
        {
            User.PlayEffect(Effect.PlayEffectGroup, 466026);
            if (Target == null) yield break;

            UsePrimaryResource(EvalTag(PowerKeys.ResourceCost));
            var hero = (Player)User;
            // Freezing Grasp
            if (Rune_C > 0)
            {
                Target.PlayEffect(Effect.IcyEffect);
                AddBuff(Target, new DebuffFrozen(WaitSeconds(ScriptFormula(21))));
            }
            if (Rune_D < 1) AddBuff(Target, new Commanded());

            foreach (var skeleton in hero.NecromancerSkeletons.ToList())
            {
                ActorMover mover = new ActorMover(skeleton);
                mover.MoveArc(Target.Position, 6, -0.1f, new ACDTranslateArcMessage
                {
                    FlyingAnimationTagID = AnimationSetKeys.Attack.ID,
                    LandingAnimationTagID = -1,
                    Gravity = 0.6f,
                    PowerSNO = PowerSNO
                });
                skeleton.Position = Target.Position;
                skeleton.SetVisible(true);
                skeleton.Hidden = false;
                skeleton.PlayEffectGroup(474172);

                // Kill Command
                if (Rune_D > 0)
                {
                    WeaponDamage(GetEnemiesInRadius(Target.Position, ScriptFormula(23)), ScriptFormula(22), DamageType.Poison);
                    hero.LoseSkeleton(skeleton);
                    continue;
                }

                ((Minion)skeleton).PriorityTarget = Target;
                skeleton.Attributes.FixedMap.Remove(FixedAttribute.AttackSpeed);
                // Frenzy
                if (Rune_E > 0)
                {
                    var speed = skeleton.Attributes[GameAttributes.Attacks_Per_Second];
                    var faster = speed * (1f + ScriptFormula(24));
                    skeleton.Attributes.FixedMap.Add(FixedAttribute.AttackSpeed,
                        attr => attr[GameAttributes.Attacks_Per_Second] = faster,
                        () => skeleton.Attributes[GameAttributes.Attacks_Per_Second] = speed);
                }
                skeleton.Attributes.BroadcastChangedIfRevealed();
            }
        }

        // The skeletons hurt whom they were sent at more, until it is dead or they are sent elsewhere.
        [ImplementsPowerBuff(1)]
        public class Commanded : PowerBuff
        {
            public override bool Update() => base.Update() ||
                ((Player)User).NecromancerSkeletons.OfType<Minion>().All(skeleton => skeleton.PriorityTarget != Target);

            public override void OnPayload(Payload payload)
            {
                if (payload is not HitPayload hit || hit.Target != Target || hit.Context.User is not NecromancerSkeleton_A skeleton || skeleton.Master != User) return;
                hit.TotalDamage *= 1f + ScriptFormula(10);
                // Dark Mending
                if (Rune_B > 0) ((Player)User).AddPercentageHP(ScriptFormula(19) * 100f);
            }
        }
    }
    #endregion
    #region RaiseGolem

    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.ExtraSkills.CommandGolem)]
    public class RaiseGolem : Skill
    {
        private bool WaitTo(TickTimer timer)
        {
            while (timer.TimedOut != true)
            {

            }
            return true;
        }
        private bool WaitToPosition(Actor user, Vector3D TPosition)
        {
            while (user.Position != TPosition)
            {

            }
            return true;
        }
        public override IEnumerable<TickTimer> Main()
        {

            var Golem = ((Player) User).ActiveGolem;
            if (Golem == null) yield break;
            StartDefaultCooldown();
            int countofFlesh = (int)ScriptFormula(Rune_D > 0 ? 32 : 25);

            float targetDistance = PowerMath.Distance2D(TargetPosition, Golem.Position);
            if (Rune_E > 0)
            {
                (((Player)this.User).ActiveGolem as Minion).Brain.DeActivate();
                ((Player) User).ActiveGolem.PlayActionAnimation(AnimationSno.p6_icegolem_generic_cast);
                var proxy = SpawnProxy(TargetPosition, WaitSeconds(3f));
                proxy.PlayEffectGroup(474839);

                AttackPayload attack = new AttackPayload(this);
                attack.Targets = GetEnemiesInRadius(TargetPosition, ScriptFormula(36));

                attack.OnHit = hitPayload =>
                {
                    AddBuff(hitPayload.Target, new DebuffFrozen(WaitSeconds(ScriptFormula(33))));
                    AddBuff(hitPayload.Target, new Brittle());
                };
                attack.Apply();
                yield return WaitSeconds(1f);
                (((Player) User).ActiveGolem as Minion).Brain.Activate();
            }
            else if (Rune_A > 0)
            {
                (Golem as Minion).Brain.DeActivate();
                #region Vortex effect
                Golem.WalkSpeed *= 2;

                Golem.PlayEffectGroup(475352);
                Golem.Move(TargetPosition, ActorSystem.Movement.MovementHelpers.GetFacingAngle(Golem, TargetPosition));
                yield return WaitSeconds(targetDistance * 0.024f);

                ((Player) User).ActiveGolem.PlayActionAnimation(AnimationSno.p6_bonegolem_active_01);
                var proxy = SpawnProxy(TargetPosition, WaitSeconds(2f));
                proxy.PlayEffectGroup(466735);
                foreach (var plr in Golem.World.Players.Values)
                    Golem.Unreveal(plr);
                Golem.SetVisible(false);
                var proxy1 = SpawnProxy(TargetPosition, WaitSeconds(3f));
                proxy1.PlayEffectGroup(466557);
                Golem.WalkSpeed /= 2;
                AttackPayload attack = new AttackPayload(this);
                attack.Targets = GetEnemiesInRadius(TargetPosition, ScriptFormula(22));

                attack.OnHit = hitPayload =>
                {
                    AddBuff(hitPayload.Target, new DebuffStunned(WaitSeconds(ScriptFormula(21))));
                    WeaponDamage(hitPayload.Target, ScriptFormula(37), DamageType.Physical);
                };
                attack.Apply();
                yield return WaitSeconds(2f);

                var proxy2 = SpawnProxy(Golem.Position, WaitSeconds(2f));
                proxy2.PlayEffectGroup(466618);
                yield return WaitSeconds(2.5f);
                foreach (var plr in Golem.World.Players.Values)
                    Golem.Reveal(plr);
                Golem.SetVisible(true);
                (Golem as Minion).Brain.Activate();
                #endregion

            }
            else if (Rune_B > 0)
            {
                ((Player) User).AddPercentageHP(ScriptFormula(4) * 100f);

                if (User.World.CheckLocationForFlag(TargetPosition, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk))
                {
                    (Golem as Minion).Brain.DeActivate();
                    var baseeffect = SpawnEffect(ActorSno._p6_bloodgolem_b_despawn, Golem.Position, User, WaitSeconds(1f));
                    baseeffect.PlayEffectGroup(463811);
                    Golem.Teleport(TargetPosition);
                    var proxy = SpawnProxy(TargetPosition, WaitSeconds(1f));
                    proxy.PlayEffectGroup(463891);
                    // The veins dig in, and are torn out again.
                    WeaponDamage(GetEnemiesInRadius(TargetPosition, ScriptFormula(12)), ScriptFormula(1), DamageType.Physical);
                    yield return WaitSeconds(ScriptFormula(5));
                    WeaponDamage(GetEnemiesInRadius(TargetPosition, ScriptFormula(12)), ScriptFormula(8), DamageType.Physical);
                    yield return WaitSeconds(1.1f);

                    (Golem as Minion).Brain.Activate();
                }

            }
            else if (Rune_C > 0)
            {
                foreach (var corpse in User.GetActorsInRange(TargetPosition, ScriptFormula(31))
                             .Where(x => x.SNO == ActorSno._p6_necro_corpse_flesh).Take((int)ScriptFormula(27)).ToList())
                {
                    AddBuff(Golem, new Gorged());
                    corpse.Destroy();
                }
            }
            else
            {
                if (Golem != null)
                {
                    (Golem as Minion).Brain.DeActivate();
                    Golem.WalkSpeed *= 2;

                    Golem.Move(TargetPosition, ActorSystem.Movement.MovementHelpers.GetFacingAngle(Golem, TargetPosition));

                    var Boom = Task<bool>.Factory.StartNew(() => WaitTo(WaitSeconds(targetDistance * 0.024f)));
                    Boom.ContinueWith(delegate
                    {
                        for (int i = 0; i < countofFlesh; i++)
                            User.World.SpawnMonster(ActorSno._p6_necro_corpse_flesh, RandomDirection(TargetPosition, 3f, 9f));

                        (Golem as Minion).Kill(this);
                        Golem.Destroy();
                        ((Player) User).ActiveGolem = null;

                    });
                }
            }
            yield break;
        }
        // Decay Golem: each corpse it eats makes it hit harder.
        [ImplementsPowerBuff(2, true)]
        public class Gorged : NecromancerStacks
        {
            public override void Init()
            {
                Timeout = WaitSeconds(ScriptFormula(30));
                MaxStackCount = (int)ScriptFormula(27);
            }

            protected override void Change(int stacks) => ((Minion)Target).DamageCoefficient += stacks * ScriptFormula(28) * ScriptFormula(11);
        }

        // Ice Golem: the frozen are easier to crit.
        [ImplementsPowerBuff(5)]
        public class Brittle : NecromancerStacks
        {
            public override void Init()
            {
                Timeout = WaitSeconds(ScriptFormula(35));
                MaxStackCount = 1;
            }

            protected override void Change(int stacks) => Target.Attributes[GameAttributes.Bonus_Chance_To_Be_Crit_Hit] += stacks * ScriptFormula(34);
        }

        class PlayerHasGolemBuff : PowerBuff
        {
            public List<Actor> golem;

            public PlayerHasGolemBuff(List<Actor> dogs)
            {
                golem = dogs;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes[GameAttributes.Skill_Toggled_State, SkillsSystem.Skills.Necromancer.ExtraSkills.CommandGolem] = true;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }

            public override void OnPayload(Payload payload)
            {
                if (payload is DeathPayload)
                {

                }
            }

            public override void Remove()
            {
                base.Remove();
            }
        }

        [ImplementsPowerBuff(0, true)]
        public class ZBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(2);
                MaxStackCount = 20;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                if (stacked)
                {
                    base.Stack(buff);
                    User.Attributes.BroadcastChangedIfRevealed();
                }
                return true;
            }
            public override void Remove()
            {
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
        [ImplementsPowerBuff(1, true)]
        public class FBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(2);
                MaxStackCount = 20;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                base.Stack(buff);
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override void Remove()
            {
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
        [ImplementsPowerBuff(2, true)]
        public class SBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(2);
                MaxStackCount = 10;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes[GameAttributes.Damage_Weapon_Percent_Total] += 0.3f;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                if (stacked)
                {
                    base.Stack(buff);
                    User.Attributes.BroadcastChangedIfRevealed();
                    User.Attributes[GameAttributes.Damage_Weapon_Percent_Total] += 0.3f;
                    User.Attributes.BroadcastChangedIfRevealed();
                }
                return true;
            }
            public override void Remove()
            {
                User.Attributes.BroadcastChangedIfRevealed();
                User.Attributes[GameAttributes.Damage_Weapon_Percent_Total] -= StackCount * 0.3f;
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
        [ImplementsPowerBuff(3, true)]
        public class TBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(2);
                MaxStackCount = 20;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                base.Stack(buff);
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override void Remove()
            {
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
        [ImplementsPowerBuff(4, true)]
        public class FrBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(2);
                MaxStackCount = 20;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                base.Stack(buff);
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override void Remove()
            {
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
        [ImplementsPowerBuff(5, true)]
        public class SxBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(2);
                MaxStackCount = 20;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                base.Stack(buff);
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override void Remove()
            {
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
        [ImplementsPowerBuff(6, true)]
        public class SvBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(2);
                MaxStackCount = 20;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                base.Stack(buff);
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override void Remove()
            {
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
    }
    #endregion
    #region ArmyofDead
    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.ExtraSkills.ArmyofDead)]
    public class DeadArmy : Skill
    {
        #region Content
        #endregion
        public override IEnumerable<TickTimer> Main()
        {
            StartCooldown(EvalTag(PowerKeys.CooldownTime));

            // The data gives the damage of the whole army; its blows share it.
            IEnumerable<TickTimer> Pummel(Func<Vector3D> where, float radius, float total, int hits, float seconds, DamageType type)
            {
                for (var i = 0; i < hits; i++)
                {
                    WeaponDamage(GetEnemiesInRadius(where(), radius), total / hits, type);
                    yield return WaitSeconds(seconds / hits);
                }
            }

            IEnumerable<TickTimer> blows;
            if (Rune_B > 0)
            {
                SpawnEffect(ActorSno._necro_aotd_b_north_emitter, TargetPosition, ActorSystem.Movement.MovementHelpers.GetFacingAngle(User, TargetPosition), WaitSeconds(ScriptFormula(8)));
                blows = Pummel(() => TargetPosition, ScriptFormula(4), ScriptFormula(5), (int)ScriptFormula(9), ScriptFormula(8), DamageType.Cold);
            }
            else if (Rune_C > 0)
            {
                SpawnEffect(ActorSno._necro_aotd_c_emitter, TargetPosition, 0, WaitSeconds(ScriptFormula(14)));
                yield return WaitSeconds(ScriptFormula(27));
                int[] effects = { 47400, 474402, 474435, 474437, 474453, 474455, 474464, 474466 };
                for (var i = 0; i < (int)ScriptFormula(13); i++)
                {
                    if (GetEnemiesInRadius(User.Position, ScriptFormula(16)).Actors.TryPickRandom(out var victim))
                    {
                        victim.PlayEffectGroup(effects[RandomHelper.Next(0, effects.Length)]);
                        WeaponDamage(victim, ScriptFormula(15) / ScriptFormula(13), DamageType.Physical);
                    }
                    yield return WaitSeconds(ScriptFormula(14) / ScriptFormula(13));
                }
                yield break;
            }
            else if (Rune_E > 0)
            {
                ((Player) User).AddPercentageHP(-ScriptFormula(28) * 100f);
                SpawnEffect(ActorSno._necro_aotd_f_emitter, User.Position, 0, WaitSeconds(ScriptFormula(25) + ScriptFormula(22)));
                yield return WaitSeconds(ScriptFormula(25));
                blows = Pummel(() => User.Position, ScriptFormula(26), ScriptFormula(24), (int)ScriptFormula(23), ScriptFormula(22), DamageType.Physical);
            }
            else
            {
                SpawnEffect(ActorSno._necro_aotd_a_emitter, TargetPosition, 0, WaitSeconds(Rune_A > 0 ? ScriptFormula(11) : 1f));
                yield return WaitSeconds(0.7f);
                if (Rune_D > 0)
                    foreach (var enemy in GetEnemiesInRadius(TargetPosition, ScriptFormula(4)).Actors) Knockback(enemy, 5f);
                blows = Rune_A > 0
                    ? Pummel(() => TargetPosition, ScriptFormula(12), ScriptFormula(30), (int)ScriptFormula(29), ScriptFormula(11), DamageType.Poison)
                    : Pummel(() => TargetPosition, ScriptFormula(4), ScriptFormula(1), (int)ScriptFormula(2), ScriptFormula(2) * ScriptFormula(3), DamageType.Physical);
            }
            foreach (var timer in blows) yield return timer;
        }
    }
    #endregion
    #region Land Of Dead
    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.ExtraSkills.LandOfDead)]
    public class LandOfDead : Skill
    {
        #region Content
        #endregion
        public override IEnumerable<TickTimer> Main()
        {
            StartCooldown(EvalTag(PowerKeys.CooldownTime));
            var DataOfSkill = MPQStorage.Data.Assets[SNOGroup.Power][465839].Data;

            AddBuff(User, new ZBuff());
            if (Rune_A > 0)
                AddBuff(User, new ABuff());
            else if (Rune_B > 0) foreach (var enemy in User.GetMonstersInRange(120f))
                AddBuff(enemy, new FBuff());
            else if (Rune_D > 0)
                AddBuff(User, new DBuff());
            else if(Rune_C > 0)
                AddBuff(User, new PBuff());
            yield break;
        }
        [ImplementsPowerBuff(0, true)]
        public class ZBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(10);
                MaxStackCount = 1;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes[GameAttributes.Necromancer_Corpse_Free_Casting] = true;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                base.Stack(buff);
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override void Remove()
            {
                User.Attributes[GameAttributes.Necromancer_Corpse_Free_Casting] = false;
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
        [ImplementsPowerBuff(1, true)]
        public class FBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(10);
                MaxStackCount = 1;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Update()
            {
                if (base.Update())
                    return true;

                if (RandomHelper.Next(1, 100) > 65)
                    AddBuff(Target, new DebuffFrozen(WaitSeconds(2f)));

                WaitSeconds(1f);
                return false;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                base.Stack(buff);
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override void Remove()
            {
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
        [ImplementsPowerBuff(2, true)]
        public class ABuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(10);
                MaxStackCount = 1;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes[GameAttributes.Free_Cast_All] = true;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                base.Stack(buff);
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override void Remove()
            {
                User.Attributes[GameAttributes.Free_Cast_All] = false;
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
        [ImplementsPowerBuff(3, true)]
        public class DBuff : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(10);
                MaxStackCount = 1;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes[GameAttributes.Hitpoints_On_Kill_Reduction_Percent] -= 0.2f;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                base.Stack(buff);
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override void Remove()
            {
                User.Attributes[GameAttributes.Hitpoints_On_Kill_Reduction_Percent] += 0.2f;
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
        [ImplementsPowerBuff(4)]
        public class PBuff : PowerBuff
        {
            SecondsTickTimer Ticker;
            public override void Init()
            {
                Timeout = WaitSeconds(10);
                Ticker = new SecondsTickTimer(User.World.Game, 1.0f);
                MaxStackCount = 1;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;

                return true;
            }
            public override bool Update()
            {
                if (base.Update())
                    return true;

                if (Ticker.TimedOut)
                {
                    foreach (var enemy in GetEnemiesInRadius(User.Position, ScriptFormula(9), (int)ScriptFormula(10)).Actors)
                        WeaponDamage(enemy, ScriptFormula(11), DamageType.Poison);
                    Ticker = new SecondsTickTimer(User.World.Game, 1.0f);
                }

                return false;
            }
            public override void Remove()
            {
                base.Remove();
            }
        }
    }
    #endregion
    #region Decrepify
    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.ExtraSkills.Decrepify)]
    public class Decrepify : Skill
    {
        #region Content
        #endregion
        public override IEnumerable<TickTimer> Main()
        {
            var DataOfSkill = MPQStorage.Data.Assets[SNOGroup.Power][451491].Data;

            UsePrimaryResource(EvalTag(PowerKeys.ResourceCost));
            User.PlayEffect(Effect.PlayEffectGroup, 466026);
            var Explosion = SpawnEffect(ActorSno._p6_necro_decrepify_a_cast_swipe, TargetPosition, 0, WaitSeconds(0.2f));
            Explosion.PlayEffect(Effect.PlayEffectGroup, RuneSelect(470087, 466027, 466107, 470087, 470087, 470147));

            var Targets = GetEnemiesInRadius(TargetPosition, 20f);
            if (Rune_B > 0)
                AddBuff(User, new DecrippySpeedBuff(Targets.Actors.Count));

            foreach (var Target in Targets.Actors)
            {
                if (Rune_E > 0)
                {
                    AddBuff(Target, new DecrippyStunBuff());
                    AddBuff(Target, new DecrippyBuff());
                }
                else if (Rune_A > 0)
                    AddBuff(Target, new DecrippyMaxBuff());
                else if (Rune_D > 0)
                    AddBuff(Target, new DecrippyDmgBuff());
                else
                    AddBuff(Target, new DecrippyBuff());

            }

            yield break;
        }

        [ImplementsPowerBuff(0)]
        public class DecrippyBuff : PowerBuff
        {
            const float _damageRate = 1f;
            float PercentageSlow = 0.75f;
            float PercentageDamage = 0.3f;
            public override void Init()
            {
                Timeout = WaitSeconds(30f);
            }

            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                Target.WalkSpeed *= (1f - PercentageSlow);
                Target.Attributes[GameAttributes.Movement_Scalar_Reduction_Percent] += PercentageSlow;
                Target.Attributes[GameAttributes.Damage_Weapon_Percent_Total] -= PercentageDamage;
                Target.Attributes.BroadcastChangedIfRevealed();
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
                Target.WalkSpeed /= (1f - PercentageSlow);
                Target.Attributes[GameAttributes.Movement_Scalar_Reduction_Percent] -= PercentageSlow;
                Target.Attributes[GameAttributes.Damage_Weapon_Percent_Total] += PercentageDamage;
                Target.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
        }
        [ImplementsPowerBuff(1)]
        public class DecrippyStunBuff : PowerBuff
        {
            const float _damageRate = 1f;
            public override void Init()
            {
                Timeout = WaitSeconds(30f);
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
        [ImplementsPowerBuff(1)]
        public class DecrippyMaxBuff : PowerBuff
        {
            const float _damageRate = 1f;
            float PercentageSlow = 0.75f;
            float PercentageMax = 0.99f;
            float PercentageDamage = 0.3f;
            int Count = 0;
            SecondsTickTimer Ticker;
            public override void Init()
            {
                Timeout = WaitSeconds(30f);
                Ticker = new SecondsTickTimer(User.World.Game, 1.0f);
            }

            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                Target.WalkSpeed *= (1f - PercentageMax);
                Target.Attributes[GameAttributes.Movement_Scalar_Reduction_Percent] += PercentageMax;
                Target.Attributes[GameAttributes.Damage_Weapon_Percent_Total] -= PercentageDamage;
                Target.Attributes.BroadcastChangedIfRevealed();
                return true;
            }

            public override bool Update()
            {
                if (base.Update())
                    return true;
                if (Count < 5)
                    if (Ticker.TimedOut)
                    {
                        Target.WalkSpeed /= (1f - (PercentageMax - (0.05f * Count)));
                        Count++;
                        Target.WalkSpeed *= (1f - (PercentageMax - (0.05f * Count)));
                        Target.Attributes[GameAttributes.Movement_Scalar_Reduction_Percent] -= 0.05f;
                        Target.Attributes.BroadcastChangedIfRevealed();
                        Ticker = new SecondsTickTimer(User.World.Game, 1.0f);
                    }
                return false;
            }

            public override void Remove()
            {
                Target.WalkSpeed /= (1f - PercentageSlow);
                Target.Attributes[GameAttributes.Movement_Scalar_Reduction_Percent] -= PercentageSlow;
                Target.Attributes[GameAttributes.Damage_Weapon_Percent_Total] += PercentageDamage;
                Target.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
        }
        [ImplementsPowerBuff(0)]
        public class DecrippyDmgBuff : PowerBuff
        {
            const float _damageRate = 1f;
            float PercentageDamage = 0.4f;
            public override void Init()
            {
                Timeout = WaitSeconds(30f);
            }

            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                Target.Attributes[GameAttributes.Damage_Weapon_Percent_Total] -= PercentageDamage;
                Target.Attributes.BroadcastChangedIfRevealed();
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
                Target.Attributes[GameAttributes.Damage_Weapon_Percent_Total] += PercentageDamage;
                Target.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
        }
        [ImplementsPowerBuff(2)]
        public class DecrippySpeedBuff : PowerBuff
        {
            const float _damageRate = 1f;
            float Gain => ScriptFormula(7) * Count;
            int Count = 0;

            public DecrippySpeedBuff(int C)
            {
                if (C > 10)
                    Count = 10;
                else
                    Count = C;
            }
            public override void Init()
            {
                Timeout = WaitSeconds(5f);

            }

            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                Target.Attributes[GameAttributes.Movement_Scalar_Reduction_Percent] -= Gain;
                Target.Attributes.BroadcastChangedIfRevealed();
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
                Target.Attributes[GameAttributes.Movement_Scalar_Reduction_Percent] += Gain;
                Target.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
        }

    }
    #endregion
    #region Leech
    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.ExtraSkills.Leech)]
    public class Leech : Skill
    {
        public override IEnumerable<TickTimer> Main()
        {
            UsePrimaryResource(EvalTag(PowerKeys.ResourceCost));

            if (Rune_D > 0)
            {
                foreach (var alr in World.GetActorsBySNO(ActorSno._p6_necro_leech_e_proxyactor))
                    if (alr.Attributes[GameAttributes.Summoner_ID] == ((Player) User).PlayerIndex)
                        alr.Destroy();

                var proxy = SpawnEffect(ActorSno._p6_necro_leech_e_proxyactor, TargetPosition,
                ActorSystem.Movement.MovementHelpers.GetFacingAngle(User, TargetPosition),
                WaitSeconds(30f));
                proxy.Attributes[GameAttributes.Summoner_ID] = ((Player) User).PlayerIndex;
                AddBuff(User, new Rune_DBuff(proxy));
            }
            else
            {
                var Explosion = SpawnEffect(
                    RuneSelect(
                        ActorSno._p6_necro_leech_base_groundarea,
                        ActorSno._p6_necro_leech_b_groundarea,
                        ActorSno._p6_necro_leech_c_groundarea,
                        ActorSno._p6_necro_leech_d_groundarea,
                        ActorSno._p6_necro_leech_e_groundarea,
                        ActorSno._p6_necro_leech_f_groundarea
                    ),
                    TargetPosition,
                    ActorSystem.Movement.MovementHelpers.GetFacingAngle(User, TargetPosition),
                    WaitSeconds(0.2f)
                );

                Explosion.PlayEffect(Effect.PlayEffectGroup, RuneSelect(473263, 475194, 473264, 475171, 473361, 473432));

                foreach (var enemy in Explosion.GetMonstersInRange(20f))
                {
                    if (Rune_B > 0)
                        AddBuff(enemy, new Rune_B_Buff());
                    else if (Rune_A > 0)
                    {
                        AddBuff(enemy, new Base_Buff());
                        AddBuff(User, new Rune_A_Buff());
                    }
                    else if (Rune_E > 0)
                        AddBuff(enemy, new Rune_E_Buff());
                    else if (Rune_C > 0)
                        AddBuff(enemy, new Rune_C_Buff());
                    else
                        AddBuff(enemy, new Base_Buff());
                }

            }

            yield break;
        }

        [ImplementsPowerBuff(0)]
        public class Base_Buff : PowerBuff
        {
            const float _damageRate = 1f;

            public override void Init()
            {
                Timeout = WaitSeconds(30f);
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
                    payload.Context.User.AddPercentHP(2);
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
        [ImplementsPowerBuff(4)]
        public class Rune_B_Buff : PowerBuff
        {
            const float _damageRate = 1f;

            public override void Init()
            {
                Timeout = WaitSeconds(30f);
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
                    payload.Context.User.AddPercentHP(2);
                    if (Target.Attributes[GameAttributes.Hitpoints_Cur] <= Target.Attributes[GameAttributes.Hitpoints_Max_Total] / 100)
                    {
                        Remove();

                        var newms = payload.Target.GetMonstersInRange(40f);

                        if (newms.Count > 0)
                            AddBuff(newms.OrderBy(x => Guid.NewGuid()).Take(1).Single(), new Rune_B_Buff());
                    }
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
        [ImplementsPowerBuff(1, true)]
        public class Rune_A_Buff : PowerBuff
        {
            const float _damageRate = 1f;

            public override void Init()
            {
                Timeout = WaitSeconds(30f);
                MaxStackCount = 20;
            }

            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes[GameAttributes.Hitpoints_Regen_Per_Second_Bonus] += 751f;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }

            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                if (stacked)
                {
                    base.Stack(buff);
                    User.Attributes[GameAttributes.Hitpoints_Regen_Per_Second_Bonus] += 751f;
                    User.Attributes.BroadcastChangedIfRevealed();
                }
                return true;
            }

            public override void Remove()
            {
                User.Attributes[GameAttributes.Hitpoints_Regen_Per_Second_Bonus] -= StackCount * 751f;
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
        }
        [ImplementsPowerBuff(0)]
        public class Rune_E_Buff : PowerBuff
        {
            const float _damageRate = 1f;

            public override void Init()
            {
                Timeout = WaitSeconds(30f);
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
                    payload.Context.User.AddPercentHP(2);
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
        public class Rune_DBuff : PowerBuff
        {
            const float _damageRate = 1f;
            SecondsTickTimer Ticker;
            Actor Obj = null;

            public Rune_DBuff(Actor O)
            {
                Obj = O;
            }

            public override void Init()
            {
                Timeout = WaitSeconds(30f);
                Ticker = new SecondsTickTimer(User.World.Game, 1.0f);

            }

            public override bool Apply()
            {
                if (!base.Apply())
                    return false;

                return true;
            }

            public override bool Update()
            {
                if (base.Update())
                    return true;

                if (Ticker.TimedOut)
                {
                    ((Player) User).AddPercentageHP(Obj.GetMonstersInRange(20f).Count);
                    Ticker = new SecondsTickTimer(User.World.Game, 1.0f);
                }

                return false;
            }

            public override void Remove()
            {
                base.Remove();
            }
        }
        [ImplementsPowerBuff(0)]
        public class Rune_C_Buff : PowerBuff
        {
            const float _damageRate = 1f;

            public override void Init()
            {
                Timeout = WaitSeconds(30f);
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
                    payload.Context.User.AddPercentHP(2);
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
    #endregion
    #region Frailty
    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.ExtraSkills.Frailty)]
    public class Fragile : Skill
    {
        #region Content
        #endregion
        public override IEnumerable<TickTimer> Main()
        {
            if (Rune_A > 0)
                ((Player) User).AddPercentageHP(-ScriptFormula(4) * 100f);
            UsePrimaryResource(EvalTag(PowerKeys.ResourceCost));

            var proxy = SpawnProxy(TargetPosition, WaitSeconds(0.2f));
            proxy.PlayEffect(Effect.PlayEffectGroup, RuneSelect(471244, 461651, 470786, 470824, 470838, 470892));

            var Targets = GetEnemiesInRadius(TargetPosition, 20f);
            foreach (var Target in Targets.Actors)
            {
                if (Rune_B > 0)
                    AddBuff(Target, new Rune_B_Buff());
                else if (Rune_A > 0)
                    AddBuff(Target, new Rune_A_Buff());
                else if (Rune_C > 0)
                    AddBuff(Target, new Rune_C_Buff());
                else if (Rune_D > 0)
                    AddBuff(Target, new Rune_D_Buff());
                else
                    AddBuff(Target, new FrailtyBuff());
            }
            yield break;
        }
        [ImplementsPowerBuff(0)]
        public class FrailtyBuff : PowerBuff
        {
            const float _damageRate = 1f;

            public override void Init()
            {
                Timeout = WaitSeconds(30f);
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
                    if (Target.Attributes[GameAttributes.Hitpoints_Cur] <= Target.Attributes[GameAttributes.Hitpoints_Max_Total] / 100 * 15)
                    {
                        Target.Attributes[GameAttributes.Hitpoints_Cur] = 0;
                        Target.Attributes.BroadcastChangedIfRevealed();
                        Remove();
                    }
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
        [ImplementsPowerBuff(4)]
        public class Rune_B_Buff : PowerBuff
        {
            const float _damageRate = 1f;

            public override void Init()
            {
                Timeout = WaitSeconds(30f);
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
                    if (Target.Attributes[GameAttributes.Hitpoints_Cur] <= Target.Attributes[GameAttributes.Hitpoints_Max_Total] / 100 * 15)
                    {
                        Target.Attributes[GameAttributes.Hitpoints_Cur] = 0;
                        Target.Attributes.BroadcastChangedIfRevealed();
                        Remove();
                        GeneratePrimaryResource(2);
                    }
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
        [ImplementsPowerBuff(0)]
        public class Rune_A_Buff : PowerBuff
        {
            const float _damageRate = 1f;

            public override void Init()
            {
                Timeout = WaitSeconds(30f);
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
                    if (Target.Attributes[GameAttributes.Hitpoints_Cur] <= Target.Attributes[GameAttributes.Hitpoints_Max_Total] / 100 * 18)
                    {
                        Target.Attributes[GameAttributes.Hitpoints_Cur] = 0;
                        Target.Attributes.BroadcastChangedIfRevealed();
                        Remove();
                    }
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
        [ImplementsPowerBuff(0)]
        public class Rune_C_Buff : PowerBuff
        {
            const float _damageRate = 1f;

            public override void Init()
            {
                Timeout = WaitSeconds(30f);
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
                    if (Target.Attributes[GameAttributes.Hitpoints_Cur] <= Target.Attributes[GameAttributes.Hitpoints_Max_Total] / 100 * 15)
                    {
                        Target.Attributes[GameAttributes.Hitpoints_Cur] = 0;
                        Target.Attributes.BroadcastChangedIfRevealed();
                        Target.PlayEffectGroup(471144);
                        foreach (var monster in Target.GetMonstersInRange(ScriptFormula(12)))
                            WeaponDamage(monster, ScriptFormula(6), DamageType.Physical);
                        Remove();
                    }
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
        [ImplementsPowerBuff(0)]
        public class Rune_D_Buff : PowerBuff
        {
            const float _damageRate = 1f;

            public override void Init()
            {
                Timeout = WaitSeconds(30f);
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
                    if (Target.Attributes[GameAttributes.Hitpoints_Cur] <= Target.Attributes[GameAttributes.Hitpoints_Max_Total] / 100 * 15)
                    {
                        Target.Attributes[GameAttributes.Hitpoints_Cur] = 0;
                        Target.Attributes.BroadcastChangedIfRevealed();
                        Remove();
                    }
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

        [ImplementsPowerBuff(1)]
        public class AA_Buff : PowerBuff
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
                    if (Target.Attributes[GameAttributes.Hitpoints_Cur] <= Target.Attributes[GameAttributes.Hitpoints_Max_Total] / 10)
                    {
                        Target.Attributes[GameAttributes.Hitpoints_Cur] = 0;
                        Target.Attributes.BroadcastChangedIfRevealed();
                        Remove();
                    }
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
        public class AB_Buff : PowerBuff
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
                    if (Target.Attributes[GameAttributes.Hitpoints_Cur] <= Target.Attributes[GameAttributes.Hitpoints_Max_Total] / 10)
                    {
                        Target.Attributes[GameAttributes.Hitpoints_Cur] = 0;
                        Target.Attributes.BroadcastChangedIfRevealed();
                        Remove();
                    }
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
        public class AC_Buff : PowerBuff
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
                    if (Target.Attributes[GameAttributes.Hitpoints_Cur] <= Target.Attributes[GameAttributes.Hitpoints_Max_Total] / 10)
                    {
                        Target.Attributes[GameAttributes.Hitpoints_Cur] = 0;
                        Target.Attributes.BroadcastChangedIfRevealed();
                        Remove();
                    }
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
        [ImplementsPowerBuff(4)]
        public class AD_Buff : PowerBuff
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
                    if (Target.Attributes[GameAttributes.Hitpoints_Cur] <= Target.Attributes[GameAttributes.Hitpoints_Max_Total] / 10)
                    {
                        Target.Attributes[GameAttributes.Hitpoints_Cur] = 0;
                        Target.Attributes.BroadcastChangedIfRevealed();
                        Remove();
                    }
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
        [ImplementsPowerBuff(5)]
        public class AE_Buff : PowerBuff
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
                    if (Target.Attributes[GameAttributes.Hitpoints_Cur] <= Target.Attributes[GameAttributes.Hitpoints_Max_Total] / 10)
                    {
                        Target.Attributes[GameAttributes.Hitpoints_Cur] = 0;
                        Target.Attributes.BroadcastChangedIfRevealed();
                        Remove();
                    }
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
        [ImplementsPowerBuff(6)]
        public class AF_Buff : PowerBuff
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
                    if (Target.Attributes[GameAttributes.Hitpoints_Cur] <= Target.Attributes[GameAttributes.Hitpoints_Max_Total] / 10)
                    {
                        Target.Attributes[GameAttributes.Hitpoints_Cur] = 0;
                        Target.Attributes.BroadcastChangedIfRevealed();
                        Remove();
                    }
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
    #endregion
    #region BoneArmor
    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.ExtraSkills.BoneArmor)]
    public class ArmorBone : Skill
    {
        #region Content
        #endregion
        public override IEnumerable<TickTimer> Main()
        {
            if (Rune_B > 0)
                StartCooldown(ScriptFormula(7));
            else
                StartCooldown(EvalTag(PowerKeys.CooldownTime));
            if (Rune_D > 0)
                ((Player) User).AddPercentageHP(-ScriptFormula(12) * 100f);

            int Count = 0;

            foreach (var Target in GetEnemiesInRadius(User.Position, ScriptFormula(1), (int)ScriptFormula(4)).Actors)
            {
                if (Rune_C > 0)
                    AddBuff(Target, new DebuffStunned(WaitSeconds(ScriptFormula(10))));
                WeaponDamage(Target, ScriptFormula(Rune_A > 0 ? 5 : 3), Rune_C > 0 ? DamageType.Poison : Rune_E > 0 ? DamageType.Cold : DamageType.Physical);
                Count++;
            }
            if (Rune_B > 0)
                AddBuff(User, new Rune_B_Buff());
            else
                for (int i = 0; i < Count; i++)
                {
                    AddBuff(User, new BoneArmorNBuff());
                    if (Rune_D > 0)
                        AddBuff(User, new Rune_D_Buff());
                    else if (Rune_E > 0)
                        AddBuff(User, new Rune_E_Buff());
                }
            yield break;
        }

        [ImplementsPowerBuff(0, true)]
        public class BoneArmorNBuff : NecromancerStacks
        {
            public override void Init()
            {
                Timeout = WaitSeconds(ScriptFormula(0));
                MaxStackCount = (int)ScriptFormula(4);
            }

            protected override void Change(int stacks)
            {
                User.Attributes[GameAttributes.Damage_Percent_Reduction_From_Melee] += stacks * ScriptFormula(2);
                User.Attributes[GameAttributes.Damage_Percent_Reduction_From_Ranged] += stacks * ScriptFormula(2);
            }
        }
        // Limited Immunity: no harm and no control for its few seconds.
        [ImplementsPowerBuff(0)]
        public class Rune_B_Buff : PowerBuff
        {
            private static readonly GameAttributeB[] Immunities =
            {
                GameAttributes.Gethit_Immune, GameAttributes.Immunity, GameAttributes.Stun_Immune, GameAttributes.Freeze_Immune,
                GameAttributes.Fear_Immune, GameAttributes.Root_Immune
            };

            private GameAttributeB[] _given;

            public override void Init() => Timeout = WaitSeconds(ScriptFormula(6));

            public override bool Apply()
            {
                if (!base.Apply()) return false;
                // The Altar of Rites gives some of them for good.
                _given = Immunities.Where(immunity => !User.Attributes[immunity]).ToArray();
                Set(true);
                return true;
            }

            public override void Remove()
            {
                Set(false);
                base.Remove();
            }

            private void Set(bool immune)
            {
                foreach (var immunity in _given) User.Attributes[immunity] = immune;
                User.Attributes.BroadcastChangedIfRevealed();
            }
        }
        [ImplementsPowerBuff(7, true)]
        public class Rune_D_Buff : NecromancerStacks
        {
            private float _regen;

            public override void Init()
            {
                _regen = User.Attributes[GameAttributes.Hitpoints_Regen_Per_Second_Total];
                Timeout = WaitSeconds(ScriptFormula(0));
                MaxStackCount = (int)ScriptFormula(4);
            }

            protected override void Change(int stacks)
            {
                User.Attributes[GameAttributes.Hitpoints_Regen_Per_Second_Bonus] += stacks * ScriptFormula(13) * _regen;
            }
        }
        [ImplementsPowerBuff(1, true)]
        public class Rune_E_Buff : NecromancerStacks
        {
            public override void Init()
            {
                Timeout = WaitSeconds(ScriptFormula(0));
                MaxStackCount = (int)ScriptFormula(4);
            }

            protected override void Change(int stacks)
            {
                User.Attributes[GameAttributes.Movement_Scalar_Reduction_Percent] -= stacks * ScriptFormula(14);
            }
        }
        [ImplementsPowerBuff(5)]
        public class BoneArmor5Buff : PowerBuff
        {
            const float _damageRate = 1f;

            public override void Init()
            {
                Timeout = WaitSeconds(10f);
            }

            public override bool Apply()
            {
                if (!base.Apply())
                    return false;

                User.Attributes[GameAttributes.Damage_Percent_Reduction_From_Melee] += ScriptFormula(10);
                User.Attributes.BroadcastChangedIfRevealed();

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
        [ImplementsPowerBuff(6)]
        public class BoneArmor6Buff : PowerBuff
        {
            const float _damageRate = 1f;

            public override void Init()
            {
                Timeout = WaitSeconds(10f);
            }

            public override bool Apply()
            {
                if (!base.Apply())
                    return false;

                User.Attributes[GameAttributes.Damage_Percent_Reduction_From_Melee] += ScriptFormula(10);
                User.Attributes.BroadcastChangedIfRevealed();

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
    #endregion
    #region BoneSpirit
    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.ExtraSkills.BoneSpirit)]
    public class BoneSpirit : Skill
    {
        #region Content
        #endregion
        public override IEnumerable<TickTimer> Main()
        {
            User.Attributes[GameAttributes.Skill_Charges, PowerSNO] -= 1;
            User.Attributes.BroadcastChangedIfRevealed();
            var projectile = new Projectile(
                this,
                RuneSelect(
                    ActorSno._p6_necro_bonespirit_a_projectile,
                    ActorSno._p6_necro_bonespirit_b_projectile,
                    ActorSno._p6_necro_bonespirit_c_projectile,
                    ActorSno._p6_necro_bonespirit_d_projectile,
                    ActorSno._p6_necro_bonespirit_e_projectile,
                    ActorSno._p6_necro_bonespirit_f_projectile
                ),
                User.Position
            );
            projectile.Position.Z += 5f;
            DamageType NowDamage = DamageType.Physical;
            int countdamagebonus = 0;
            bool Founded = false;

            Actor prey = null;
            projectile.OnCollision = (hit) =>
            {
                // Astral Projection flies through the others, and gains by each.
                if (Rune_E > 0 && prey is { Dead: false } && hit != prey)
                {
                    countdamagebonus++;
                    return;
                }
                if (Rune_A > 0)
                {
                    projectile.Destroy();
                    return;
                }
                if (Rune_E > 0 || Rune_D > 0) NowDamage = DamageType.Cold;
                else if (Rune_B > 0) NowDamage = DamageType.Poison;
                WeaponDamage(hit, ScriptFormula(2) * (Rune_E > 0 ? 1f + ScriptFormula(16) * countdamagebonus : 1f), NowDamage);
                if (Rune_B > 0)
                {
                    projectile.PlayEffectGroup(473093);
                    foreach (var enemy in GetEnemiesInRadius(projectile.Position, ScriptFormula(12)).Actors)
                        AddBuff(enemy, new DebuffFeared(WaitSeconds(ScriptFormula(11))));
                }
                else if (Rune_D > 0)
                {
                    projectile.PlayEffectGroup(473768);
                    WeaponDamage(GetEnemiesInRadius(projectile.Position, ScriptFormula(14)), ScriptFormula(15), DamageType.Cold);
                }
                projectile.Destroy();
            };

            projectile.Launch(TargetPosition, 1f);

            projectile.OnUpdate = () =>
            {
                if (!Founded)
                    if (projectile.GetMonstersInRange(15f).Count > 0)
                    {
                        Founded = true;
                        prey = projectile.GetMonstersInRange(25f).OrderBy(x => Guid.NewGuid()).First();
                        projectile.Launch(prey.Position, 1f);
                    }
            };
            yield break;
        }

        [ImplementsPowerBuff(2)]
        public class SpiritCountBuff : PowerBuff
        {
            public bool CoolDownStarted = false;
            public uint Max = 3;

            public override bool Update()
            {
                if (base.Update())
                    return true;

                if (((Player) User).SkillSet.HasSkillWithRune(464896, 2))
                    Max = 4;
                else
                {
                    Max = 3;
                    if (User.Attributes[GameAttributes.Skill_Charges, PowerSNO] == 4)
                        User.Attributes[GameAttributes.Skill_Charges, PowerSNO] = 3;
                }

                if (User.Attributes[GameAttributes.Skill_Charges, PowerSNO] < Max)
                {
                    if (!CoolDownStarted)
                    {
                        StartCooldownCharges(15f); CoolDownStarted = true;

                        Task.Delay(15100).ContinueWith(delegate
                        {
                            CoolDownStarted = false;
                            User.Attributes[GameAttributes.Skill_Charges, PowerSNO] = (int)Math.Min(User.Attributes[GameAttributes.Skill_Charges, PowerSNO] + 1, Max);
                            User.Attributes.BroadcastChangedIfRevealed();
                        });
                    }
                }

                return false;
            }
        }
    }
    #endregion

    #region BloodRush
    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.ExtraSkills.BloodRush)]
    public class BloodRush : Skill
    {

        public override IEnumerable<TickTimer> Main()
        {
            ActorMover mover = new ActorMover(User);

            if (!User.World.CheckLocationForFlag(TargetPosition, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk))
            {
            }
            else
            {
                if (Rune_C > 0)
                    User.Attributes[GameAttributes.Skill_Charges, PowerSNO] = Math.Max(User.Attributes[GameAttributes.Skill_Charges, PowerSNO] - 1, 0);
                else
                    StartCooldown(ScriptFormula(8));
                var hero = (Player) User;
                // The formula's own figure holds only with the Trag'Oul set on.
                hero.AddPercentageHP(-(Rune_B > 0 ? ScriptFormula(10) : Rune_C > 0 ? 0.1f : 0.05f) * 100f);
                if (Rune_A > 0)
                    hero.AddPercentageHP(ScriptFormula(4) * 100f * GetEnemiesInBeamDirection(User.Position, TargetPosition,
                        PowerMath.Distance2D(User.Position, TargetPosition), ScriptFormula(5)).Actors.Count);
                else if (Rune_D > 0)
                    AddBuff(User, new Potency());
                else if (Rune_E > 0)
                    User.World.SpawnMonster(ActorSno._p6_necro_corpse_flesh, User.Position);

                var StartTP = SpawnProxy(User.Position, new TickTimer(User.World.Game, 500));
                var PointTP = SpawnProxy(TargetPosition, new TickTimer(User.World.Game, 500));

                foreach (var plr in User.World.Players.Values)
                {
                    plr.InGameClient.SendMessage(new ACDTranslateSyncMessage()
                    {
                        ActorId = User.DynamicID(plr),
                        Position = User.Position,
                        Snap = true,
                        Field3 = 0xE56D
                    });
                    plr.InGameClient.SendMessage(new MessageSystem.Message.Definitions.Actor.ActorLookOverrideChangedMessage()
                    {
                        Field0 = (int)User.DynamicID(plr),
                        Field1 = -1,
                        Field2 = unchecked((int)0xD8A4C675)
                    });

                    ((Player) User).InGameClient.SendMessage(new ACDTranslateSnappedMessage()
                    {
                        ActorId = (int)User.DynamicID((Player) User),
                        Position = PointTP.Position,
                        Angle = ActorSystem.Movement.MovementHelpers.GetFacingAngle(User, PointTP),
                        Field3 = true,
                        Field4 = 0x90,
                        CameraSmoothingTime = 0x30,
                        Field6 = 0x100
                    });
                    User.Position = PointTP.Position;

                    plr.InGameClient.SendMessage(new ACDTranslateSyncMessage()
                    {
                        ActorId = User.DynamicID(plr),
                        Position = User.Position,
                        Snap = true,
                        Field3 = 0xE56D
                    });

                    plr.InGameClient.SendMessage(new ComplexEffectAddMessage()
                    {
                        EffectId = 0x771B0000,
                        Type = 0,
                        EffectSNO = 0x00073E50,
                        SourceActorId = (int)PointTP.DynamicID(plr),
                        TargetActorId = (int)User.DynamicID(plr),
                        Param1 = 0,
                        Param2 = 0

                    });
                    plr.InGameClient.SendMessage(new PlayEffectMessage()
                    {
                        ActorId = PointTP.DynamicID(plr),
                        Effect = Effect.PlayEffectGroup,
                        OptionalParameter = 456109
                    });
                    plr.InGameClient.SendMessage(new ComplexEffectAddMessage()
                    {
                        EffectId = 0x771B0000,
                        Type = 0,
                        EffectSNO = 0x00073E50,
                        SourceActorId = (int)PointTP.DynamicID(plr),
                        TargetActorId = (int)User.DynamicID(plr),
                        Param1 = 0,
                        Param2 = 0

                    });
                    plr.InGameClient.SendMessage(new EffectGroupACDToACDMessage()
                    {
                        EffectSNOId = 0x00073E50,
                        ActorID = StartTP.DynamicID(plr),
                        TargetID = PointTP.DynamicID(plr)
                    });
                }

            }

            User.PlayEffect(Effect.PlayEffectGroup, 472922);
            yield break;
        }
        [ImplementsPowerBuff(1)]
        class Potency : NecromancerStacks
        {
            public override void Init()
            {
                Timeout = WaitSeconds(ScriptFormula(11));
                MaxStackCount = 1;
            }

            protected override void Change(int stacks) => User.Attributes[GameAttributes.Armor_Bonus_Percent] += stacks * ScriptFormula(13);
        }

        // Metabolism's two charges.
        [ImplementsPowerBuff(2)]
        public class RushCharges : PowerBuff
        {
            private TickTimer _next;

            public override bool Update()
            {
                if (base.Update()) return true;
                var charges = User.Attributes[GameAttributes.Skill_Charges, PowerSNO];
                if (Rune_C < 1 || charges >= (int)ScriptFormula(6)) return false;
                if (_next == null)
                {
                    _next = WaitSeconds(ScriptFormula(8));
                    StartCooldownCharges(ScriptFormula(8));
                }
                else if (_next.TimedOut)
                {
                    _next = null;
                    User.Attributes[GameAttributes.Skill_Charges, PowerSNO] = charges + 1;
                    User.Attributes.BroadcastChangedIfRevealed();
                }
                return false;
            }
        }
    }
    #endregion

    #region Simulacrum
    [ImplementsPowerSNO(SkillsSystem.Skills.Necromancer.ExtraSkills.Simulacrum)]
    public class Simulacrum : Skill
    {
        public override IEnumerable<TickTimer> Main()
        {

            yield break;
        }
    }
    #endregion
}
