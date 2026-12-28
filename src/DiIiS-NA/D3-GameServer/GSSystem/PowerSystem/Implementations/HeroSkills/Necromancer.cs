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
            WaitSeconds = 0.75f / User.Attributes[GameAttributes.Attacks_Per_Second_Total];
            EffectsPerSecond = 0.75f / User.Attributes[GameAttributes.Attacks_Per_Second_Total];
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
                        GeneratePrimaryResource(24f);

                    if (Rune_A > 0)
                        foreach (var target in targets.Actors)
                            if (FastRandom.Instance.Chance(50))
                                AddBuff(target, new DebuffStunned(WaitSeconds(1f)));
                    if (Rune_D == 1)
                    {
                        WeaponDamage(targets, 1.50f, DamageType.Cold);
                        EffectActor Explosion1 = SpawnEffect(defaultEff, TargetPosition, 0, WaitSeconds(2f));
                        Explosion1.PlayEffect(Effect.PlayEffectGroup, 471410);
                        foreach (var target in targets.Actors)
                            AddBuff(target, new DebuffChilled(0.4f, WaitSeconds(0.5f)));
                    }
                    else if (Rune_C == 1)
                    {
                        var target = GetEnemiesInRadius(TargetPosition, 5f);
                        if (target.Actors.Count > 0)
                            WeaponDamage(target.Actors[0], 1.50f, DamageType.Physical);
                        if (target.Actors.Count > 1)
                        {
                            for (int i = 0; i < 2; i++)
                                if (target.Actors.Count >= i)
                                {
                                    EffectActor ExplosionAdd = SpawnEffect(defaultEff, target.Actors[i].Position, 0, WaitSeconds(0.4f));
                                    ExplosionAdd.PlayEffect(Effect.PlayEffectGroup, RuneSelect(462185, 470458, 471513, 472538, 472598, 472762));
                                    WeaponDamage(target.Actors[i], 1.50f, DamageType.Physical);
                                }
                        }
                        else
                        {
                            {
                                SpawnEffect(defaultEff, RandomDirection(TargetPosition, 3f, 6f), 0, WaitSeconds(0.4f)).PlayEffect(Effect.PlayEffectGroup, RuneSelect(462185, 470458, 471513, 472538, 472598, 472762));
                            }
                        }
                    }
                    else if (Rune_E == 1)
                    {
                        WeaponDamage(targets, 1.00f, DamageType.Physical);
                        foreach (var target in targets.Actors)
                            ((Player)User).AddPercentageHP(0.5f);
                    }
                    else
                        WeaponDamage(targets, 1.50f, DamageType.Physical);
                }
            }
            else
            {
                Vector3D range = TargetPosition - User.Position;

                bool regen = false;

                foreach (var divider in rangeDividers)
                {
                    var explosion = SpawnEffect(ActorSno._p6_necro_bonespikes, new Vector3D(User.Position.X + range.X / divider, User.Position.Y + range.Y / divider, TargetPosition.Z), 0, WaitSeconds(0.4f));
                    explosion.PlayEffect(Effect.PlayEffectGroup, 471513);
                    var targets = GetEnemiesInRadius(explosion.Position, 5f);
                    if (targets.Actors.Count > 0)
                        regen = true;
                    WeaponDamage(targets, 1.00f, DamageType.Physical);
                }

                if (regen)
                    GeneratePrimaryResource(30f);
            }

        }

        public override IEnumerable<TickTimer> Main()
        {

            yield break;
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
            attack.AddWeaponDamage(1.50f, damageType);
            attack.OnHit = hit =>
            {
                GeneratePrimaryResource(12f);
                if (Rune_B > 0)
                {
                    if (hit.Target.Attributes[GameAttributes.Hitpoints_Cur] < (hit.Target.Attributes[GameAttributes.Hitpoints_Max_Total] / 5))
                        if (FastRandom.Instance.Chance(95))
                            WeaponDamage(hit.Target, 99999f, DamageType.Physical);
                }
                else if (Rune_D > 0)
                {
                    WeaponDamage(hit.Target, 1.50f, DamageType.Physical);
                }
                else if (Rune_E > 0)
                {
                    if (RandomHelper.Next(1, 100) >= 85)
                    {
                        AddBuff(Target, new DebuffChilled(0.75f, WaitSeconds(30f)));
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
                TargetPosition = PowerMath.TranslateDirection2D(User.Position, TargetPosition, User.Position, 7f);
                AttackPayload attack = new AttackPayload(this);
                attack.Targets = GetEnemiesInRadius(TargetPosition, 7f);
                attack.AddWeaponDamage(3.00f, DamageType.Physical);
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
                    ((Player) User).AddPercentageHP(-10);
                }
                var projectile = new Projectile(this, actor, User.Position);
                projectile.Position.Z += 5f;
                float percentExtraDamage = 0;
                DamageType damageType = DamageType.Physical;

                projectile.OnCollision = (hit) =>
                {
                    if (Rune_B > 0)
                    {
                        foreach (var target in GetEnemiesInRadius(hit.Position, 15f).Actors)
                        {
                            WeaponDamage(target, 5.0f, DamageType.Physical);
                        }

                        hit.PlayEffect(Effect.PlayEffectGroup, 465209);
                        projectile.Destroy();
                    }
                    else
                    {
                        if (Rune_C > 0)
                        {
                            percentExtraDamage += 0.15f;
                            damageType = DamageType.Poison;
                        }
                        if (Rune_A > 0)
                        {
                            damageType = DamageType.Cold;
                            AddBuff(hit, new SBuff());
                            AddBuff(User, new FBuff());
                        }

                        hit.PlayEffect(Effect.PlayEffectGroup, 456994);
                        WeaponDamage(hit, Rune_D > 0 ? 6.5f : 5f + percentExtraDamage, damageType);
                    }

                };

                projectile.Launch(TargetPosition, 1.8f);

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
                ((Player)User).AddPercentageHP(-10f);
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
                AddBuff(mage, new BustBuff7());
            else if (Rune_E > 0)
                ((MinionBrain)mage.Brain).AddPresetPower(30499);
            else
                ((MinionBrain)mage.Brain).AddPresetPower(466879);

            mage.Attributes[GameAttributes.Untargetable] = false;
            mage.Attributes.BroadcastChangedIfRevealed();
            yield break;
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
            float Radius = 25f;
            float Dmg = 3.5f;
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
                Dmg = 2.25f;
                boomEffect = 466321;
                DType = DamageType.Physical;
            }
            else if (Rune_B > 0)
            {
                Dmg = 4.75f;
                boomEffect = 466324;
                DType = DamageType.Physical;
            }
            else if (Rune_C > 0)
            {
                ((Player) User).AddPercentageHP(-10);
                Dmg = 4.5f;
                boomEffect = 462662;
                DType = DamageType.Physical;
            }
            else if (Rune_D > 0)
            {
                boomEffect = 472863;
                DType = DamageType.Poison;
                var Proxy = SpawnProxy(User.Position, new TickTimer(User.World.Game, 300));
                Proxy.PlayEffectGroup(471115);
                foreach (var act in GetEnemiesInRadius(TargetPosition, 25f).Actors)
                {
                    AddBuff(act, new DebuffChilled(0.60f, WaitSeconds(1f)));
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
                    ((Player) User).AddPercentageHP(1);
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
            float radius = 20f;
            float damage = 10.5f;
            DamageType damageType = DamageType.Physical;

            var powerData = (DiIiS_NA.Core.MPQ.FileFormats.Power)MPQStorage.Data.Assets[SNOGroup.Power][PowerSNO].Data;

            var point = SpawnEffect(ActorSno._p6_necro_bonespikes, TargetPosition, 0, WaitSeconds(0.2f));
            point.PlayEffect(Effect.PlayEffectGroup, RuneSelect(459954, 473926, 459954, 473907, 459954, 473864));

            var actors = User.Attributes[GameAttributes.Necromancer_Corpse_Free_Casting]
                ? new List<uint> { User.World.SpawnMonster(ActorSno._p6_necro_corpse_flesh, TargetPosition).GlobalID }
                : User.GetActorsInRange(TargetPosition, 11).Where(x => x.SNO == ActorSno._p6_necro_corpse_flesh)
                    .Select(x => x.GlobalID).Take(5).ToList();

            if (Rune_D > 0)
            {
                radius = 25f;
            }
            else if (Rune_C > 0)
            {
                damage = 15.75f;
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
                    var nearestEnemy = bomb.GetActorsInRange(20f).First();
                    if (nearestEnemy != null)
                        bomb.Teleport(nearestEnemy.Position);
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
                    AttackPayload attack = new(this)
                    {
                        Targets = GetEnemiesInRadius(User.Position, radius)
                    };

                    if (Rune_E > 0)
                        damageType = DamageType.Cold;

                    attack.AddWeaponDamage(damage, damageType);
                    attack.OnHit = hitPayload =>
                    {
                        if (Rune_E > 0)
                            AddBuff(hitPayload.Target, new DebuffFrozen(WaitSeconds(2f)));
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
                Flesh = User.GetActorsInRange<ActorSystem.Implementations.NecromancerFlesh>(60f).First();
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
                    WeaponDamage(Target, 5.25f, DType);
                });

            }

            TickTimer Timeout = new SecondsTickTimer(Target.World.Game, 0.4f);
            var Boom = Task<bool>.Factory.StartNew(() => WaitTo(Timeout));
            Boom.ContinueWith(delegate
            {
                Target.PlayEffect(Effect.PlayEffectGroup, 456994);
                WeaponDamage(Target, 17.5f, DType);

                if (Rune_A > 0)
                {
                    var NewProxy = SpawnProxy(Target.Position, new TickTimer(User.World.Game, 300));
                    Actor NewTarget = null;
                    var NearTargets = GetEnemiesInRadius(Target.Position, 24f).Actors;

                    foreach (var en in NearTargets) if (en is Monster) { NewTarget = en; break; }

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
                            WeaponDamage(NewTarget, 17.5f, DType);
                        });
                    }
                }
                else if (Rune_D > 0)
                {
                    AddBuff(Target, new DebuffStunned(WaitSeconds(3f)));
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

        [ImplementsPowerBuff(2)]
        public class BustBuff2 : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(5);
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes[GameAttributes.Bonus_Chance_To_Be_Crit_Hit] += 0.05f;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override void Remove()
            {
                User.Attributes[GameAttributes.Bonus_Chance_To_Be_Crit_Hit] -= 0.05f;
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
            }
        }
        [ImplementsPowerBuff(3, true)]
        public class BustBuff3 : PowerBuff
        {
            public override void Init()
            {
                Timeout = WaitSeconds(5);
                MaxStackCount = 10;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes[GameAttributes.Movement_Scalar_Reduction_Percent] -= 0.10f;
                User.Attributes[GameAttributes.Damage_Weapon_Percent_Total] -= 0.06f;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                if (stacked)
                {
                    base.Stack(buff);
                    User.Attributes[GameAttributes.Movement_Scalar_Reduction_Percent] -= 0.10f;
                    User.Attributes[GameAttributes.Damage_Weapon_Percent_Total] -= 0.06f;
                    User.Attributes.BroadcastChangedIfRevealed();
                }
                return true;
            }
            public override void Remove()
            {
                User.Attributes[GameAttributes.Movement_Scalar_Reduction_Percent] += StackCount * 0.10f;
                User.Attributes[GameAttributes.Damage_Weapon_Percent_Total] += StackCount * 0.06f;
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
            private void _AddAmp()
            {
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
                User.Attributes[GameAttributes.Resource_Cur, (int)((Player) User).Toon.HeroTable.PrimaryResource] += 10f;

                if (Rune_A > 0)
                    ((Player) User).AddPercentageHP(3);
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
                            User.Attributes[GameAttributes.Resource_Cur, (int)((Player) User).Toon.HeroTable.PrimaryResource] += 10f;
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
                Timeout = WaitSeconds(2);
                MaxStackCount = 20;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                User.Attributes[GameAttributes.Hitpoints_Max_Percent_Bonus_Multiplicative] += 0.03f;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                if (stacked)
                {
                    base.Stack(buff);
                    User.Attributes[GameAttributes.Hitpoints_Max_Percent_Bonus_Multiplicative] += 0.03f;
                    User.Attributes.BroadcastChangedIfRevealed();
                }

                return true;
            }
            public override void Remove()
            {
                User.Attributes[GameAttributes.Hitpoints_Max_Percent_Bonus_Multiplicative] -= StackCount * 0.03f;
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
                Timeout = WaitSeconds(5);
                MaxStackCount = 20;
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                ((Player) User).DecreaseUseResourcePercent += 0.02f;

                return true;
            }
            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                if (stacked)
                {
                    base.Stack(buff);
                    User.Attributes.BroadcastChangedIfRevealed();
                    ((Player) User).DecreaseUseResourcePercent += 0.02f;
                }
                return true;
            }
            public override void Remove()
            {
                User.Attributes.BroadcastChangedIfRevealed();
                ((Player) User).DecreaseUseResourcePercent -= StackCount * 0.02f;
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

            if (Rune_B > 0)
                ((Player) User).AddPercentageHP(-3);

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
                        RevivedTemp.Attributes[GameAttributes.Damage_Weapon_Min, 0] *= 1.25f;
                        RevivedTemp.Attributes.BroadcastChangedIfRevealed();
                    }
                    if (Rune_B > 0)
                    {
                        RevivedTemp.Attributes[GameAttributes.Damage_Weapon_Min, 0] *= 1.2f;
                        RevivedTemp.Attributes.BroadcastChangedIfRevealed();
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
            if (Target != null)
            {
                DamageType damageType = DamageType.Physical;
                bool greaterDamage = false;

                bool enforcer = Rune_A > 0,
                     frenzy = Rune_B > 0,
                     darkMending = Rune_C > 0,
                     freezingGrasp = Rune_D > 0,
                     killCommand = Rune_E > 0;

                if (enforcer)
                {
                    UsePrimaryResource(25);
                }
                else
                {
                    UsePrimaryResource(EvalTag(PowerKeys.ResourceCost));
                    if (darkMending)
                    {
                        ((Player)User).AddPercentageHP(25f);
                    }
                    else if (freezingGrasp)
                    {
                        damageType = DamageType.Cold;
                    }
                    else if (killCommand)
                    {
                        damageType = DamageType.Poison;
                        greaterDamage = true;
                    }
                }

                foreach (var skeleton in ((Player)User).NecromancerSkeletons)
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

                    if (frenzy)
                    {
                        if (!skeleton.Attributes.FixedMap.Contains(FixedAttribute.AttackSpeed))
                        {
                            var originalAttackSpeed = skeleton.Attributes[GameAttributes.Attacks_Per_Second];
                            skeleton.Attributes.FixedMap.Add(FixedAttribute.AttackSpeed,
                                attr => attr[GameAttributes.Attacks_Per_Second] = originalAttackSpeed * 1.25f,
                                () => skeleton.Attributes[GameAttributes.Attacks_Per_Second] = originalAttackSpeed);
                            skeleton.Attributes.BroadcastChangedIfRevealed();
                        }
                    }
                    else
                    {
                        if (skeleton.Attributes.FixedMap.Contains(FixedAttribute.AttackSpeed))
                        {
                            skeleton.Attributes.FixedMap.Remove(FixedAttribute.AttackSpeed);
                            skeleton.Attributes.BroadcastChangedIfRevealed();
                        }
                    }
                    AttackPayload attack = new AttackPayload(this)
                    {
                        Target = Target
                    };

                    attack.AddWeaponDamage(greaterDamage ? 2.15f : 1.0f, damageType);
                    attack.OnHit = hit =>
                    {
                        if (freezingGrasp)
                        {
                            if (!HasBuff<DebuffFrozen>(hit.Target))
                            {
                                hit.Target.PlayEffect(Effect.IcyEffect);
                                AddBuff(hit.Target, new DebuffFrozen(WaitSeconds(3.0f)));
                            }
                        }
                    };
                    attack.Apply();

                }
            }
            yield break;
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
            int countofFlesh = 5;
            if (Rune_D > 0)
                countofFlesh = 8;

            float targetDistance = PowerMath.Distance2D(TargetPosition, Golem.Position);
            if (Rune_E > 0)
            {
                (((Player)this.User).ActiveGolem as Minion).Brain.DeActivate();
                ((Player) User).ActiveGolem.PlayActionAnimation(AnimationSno.p6_icegolem_generic_cast);
                var proxy = SpawnProxy(TargetPosition, WaitSeconds(3f));
                proxy.PlayEffectGroup(474839);

                AttackPayload attack = new AttackPayload(this);
                attack.Targets = GetEnemiesInRadius(User.Position, 25f);

                attack.OnHit = hitPayload =>
                {
                    AddBuff(hitPayload.Target, new DebuffFrozen(WaitSeconds(3f)));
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
                attack.Targets = GetEnemiesInRadius(TargetPosition, 15f);

                attack.OnHit = hitPayload =>
                {
                    AddBuff(hitPayload.Target, new DebuffStunned(WaitSeconds(2f)));
                    WeaponDamage(hitPayload.Target, 20.0f, DamageType.Physical);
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
                ((Player) User).AddPercentageHP(25f);

                if (User.World.CheckLocationForFlag(TargetPosition, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk))
                {
                    (Golem as Minion).Brain.DeActivate();
                    var baseeffect = SpawnEffect(ActorSno._p6_bloodgolem_b_despawn, Golem.Position, User, WaitSeconds(1f));
                    baseeffect.PlayEffectGroup(463811);
                    Golem.Teleport(TargetPosition);
                    var proxy = SpawnProxy(TargetPosition, WaitSeconds(1f));
                    proxy.PlayEffectGroup(463891);
                    proxy.UpdateDelay = 0.2f;
                    proxy.OnUpdate = () =>
                    {
                        AttackPayload attack = new AttackPayload(this);
                        attack.Targets = GetEnemiesInRadius(User.Position, 13f);

                        attack.AddWeaponDamage(0.9f, DamageType.Physical);
                        attack.OnHit = hitPayload =>
                        {
                        };
                        attack.Apply();
                    };
                    yield return WaitSeconds(2.6f);

                    (Golem as Minion).Brain.Activate();
                }

            }
            else if (Rune_C > 0)
            {
                var Actors = User.GetActorsInRange(TargetPosition, 11).Where(x => x.SNO == ActorSno._p6_necro_corpse_flesh).Take(5).ToList();

                AddBuff(Golem, new SBuff());

                foreach (var actor in Actors)
                {
                    AddBuff(Golem, new SBuff());
                    actor.Destroy();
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
            var skillData = MPQStorage.Data.Assets[SNOGroup.Power][460358].Data;

            var effectSno = ActorSno._necro_aotd_a_emitter;
            float range = 15f;
            float damage = 120.0f;
            var damageType = DamageType.Physical;
            float time = 1.0f;
            if (Rune_B > 0)
            {
                damageType = DamageType.Cold;
                damage = 5.2f;
                var Angle = ActorSystem.Movement.MovementHelpers.GetFacingAngle(User, TargetPosition);
                var E = SpawnEffect(ActorSno._necro_aotd_b_north_emitter, TargetPosition, Angle);

                E.UpdateDelay = 0.2f;
                E.OnUpdate = () =>
                {
                    AttackPayload attack = new AttackPayload(this);
                    attack.Targets = GetEnemiesInRadius(E.Position, range);

                    attack.AddWeaponDamage(damage, damageType);
                    attack.OnHit = hitPayload =>
                    {

                    };
                    attack.Apply();
                };
            }
            else
            {

                if (Rune_C > 0)
                {
                    effectSno = ActorSno._necro_aotd_c_emitter;
                    range = 20f;
                    damage = 500.0f;
                }
                else if (Rune_E > 0)
                {
                    ((Player) User).AddPercentageHP(-20f);
                    effectSno = ActorSno._necro_aotd_f_emitter;
                    time = 5.0f;
                    damage = 6.2f;
                }
                var Point = SpawnEffect(effectSno, TargetPosition, 0, WaitSeconds(time));
                yield return WaitSeconds(0.7f);

                if (Rune_A > 0) { damage = 140.0f; damageType = DamageType.Poison; }
                foreach (var Tar in Point.GetMonstersInRange(range))
                {
                    if (Rune_C > 0)
                    {
                        int[] Effects = new[] { 47400, 474402, 474435, 474437, 474453, 474455, 474464, 474466 };
                        Tar.PlayEffectGroup(Effects[RandomHelper.Next(0, 7)]);
                        yield return WaitSeconds(0.5f);
                        WeaponDamage(Tar, damage, damageType);

                    }
                    else if (Rune_E > 0)
                    {
                        Point.UpdateDelay = 0.2f;
                        Point.OnUpdate = () =>
                        {
                            AttackPayload attack = new AttackPayload(this)
                            {
                                Targets = GetEnemiesInRadius(Point.Position, range)
                            };

                            attack.AddWeaponDamage(damage, damageType);
                            attack.OnHit = hitPayload =>
                            {
                            };
                            attack.Apply();
                        };
                    }
                    else
                    {
                        if (Rune_D > 0)
                            Knockback(Tar, 5f);
                        WeaponDamage(Tar, damage, damageType);
                    }
                }
            }

            yield break;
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
                    foreach (var enemy in User.GetMonstersInRange(120f))
                        WeaponDamage(enemy, 1.0f, DamageType.Poison);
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
            float PercentageSlow = 0.03f;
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
                Target.WalkSpeed /= (1f + PercentageSlow);
                Target.Attributes[GameAttributes.Movement_Scalar_Reduction_Percent] -= PercentageSlow;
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
                Target.WalkSpeed /= (1f + PercentageSlow);
                Target.Attributes[GameAttributes.Movement_Scalar_Reduction_Percent] += PercentageSlow;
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
                User.AddPercentHP(-10);
            else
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
                        foreach (var monster in Target.GetMonstersInRange(10f))
                            WeaponDamage(monster, 1.0f, DamageType.Physical);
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
                StartCooldown(45f);
            else
                StartCooldown(EvalTag(PowerKeys.CooldownTime));
            if (Rune_D > 0)
                ((Player) User).AddPercentageHP(-20f);

            int Count = 0;

            foreach (var Target in User.GetMonstersInRange(20f))
            {
                if (Count >= 10) break;

                if (Rune_C > 0)
                    AddBuff(Target, new DebuffStunned(WaitSeconds(2f)));
                else if (Rune_E > 0)
                    WeaponDamage(Target, 1.25f, DamageType.Cold);
                else if (Rune_A > 0)
                    WeaponDamage(Target, 1.45f, DamageType.Physical);
                else
                    WeaponDamage(Target, 1.25f, DamageType.Physical);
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
            AddBuff(User, new Rune_E_Buff());
            yield break;
        }

        [ImplementsPowerBuff(0,true)]
        public class BoneArmorNBuff : PowerBuff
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

                User.Attributes[GameAttributes.Damage_Percent_Reduction_From_Melee] += 0.03f;
                User.Attributes[GameAttributes.Damage_Percent_Reduction_From_Ranged] += 0.03f;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }

            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                if (stacked)
                {
                    base.Stack(buff);
                    User.Attributes[GameAttributes.Damage_Percent_Reduction_From_Melee] += 0.03f;
                    User.Attributes[GameAttributes.Damage_Percent_Reduction_From_Ranged] += 0.03f;
                    User.Attributes.BroadcastChangedIfRevealed();
                }
                return true;
            }
            public override void Remove()
            {
                User.Attributes[GameAttributes.Damage_Percent_Reduction_From_Melee] -= StackCount * 0.03f;
                User.Attributes[GameAttributes.Damage_Percent_Reduction_From_Ranged] -= StackCount * 0.03f;
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
        }
        [ImplementsPowerBuff(0)]
        public class Rune_B_Buff : PowerBuff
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

                User.Attributes[GameAttributes.God] = true;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }

            public override void Remove()
            {
                User.Attributes[GameAttributes.God] = false;
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
        }
        [ImplementsPowerBuff(7, true)]
        public class Rune_D_Buff : PowerBuff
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

                User.Attributes[GameAttributes.Hitpoints_Regen_Per_Second_Bonus] += 0.1f;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }

            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                if (stacked)
                {
                    base.Stack(buff);
                    User.Attributes[GameAttributes.Hitpoints_Regen_Per_Second_Bonus] += 0.1f;
                    User.Attributes.BroadcastChangedIfRevealed();
                }
                return true;
            }
            public override void Remove()
            {
                User.Attributes[GameAttributes.Hitpoints_Regen_Per_Second_Bonus] -= StackCount * 0.1f;
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
            }
        }
        [ImplementsPowerBuff(0, true)]
        public class Rune_E_Buff : PowerBuff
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

                User.Attributes[GameAttributes.Movement_Scalar_Reduction_Percent] -= 0.01f;
                User.Attributes.BroadcastChangedIfRevealed();

                return true;
            }

            public override bool Stack(Buff buff)
            {
                bool stacked = StackCount < MaxStackCount;

                if (stacked)
                {
                    base.Stack(buff);
                    User.Attributes[GameAttributes.Movement_Scalar_Reduction_Percent] -= 0.01f;
                    User.Attributes.BroadcastChangedIfRevealed();
                }
                return true;
            }
            public override void Remove()
            {
                User.Attributes[GameAttributes.Movement_Scalar_Reduction_Percent] += StackCount * 0.01f;
                User.Attributes.BroadcastChangedIfRevealed();
                base.Remove();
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

            projectile.OnCollision = (hit) =>
            {

                countdamagebonus++;

                if (Rune_E > 0)
                    WeaponDamage(hit, 40f * (countdamagebonus * (1.0f + (0.15f * countdamagebonus))), DamageType.Cold);
                else if (Rune_B > 0)
                {
                    WeaponDamage(hit, 40f, DamageType.Poison);
                    projectile.PlayEffectGroup(473093);
                    foreach (var mnstr in projectile.GetMonstersInRange(12f))
                        AddBuff(mnstr, new DebuffFeared(WaitSeconds(2f)));
                    projectile.Destroy();
                }
                else if (Rune_D > 0)
                {
                    projectile.PlayEffectGroup(473768);
                    foreach (var mnstr in projectile.GetMonstersInRange(10f))
                        WeaponDamage(hit, 12.5f, DamageType.Cold);
                    projectile.Destroy();
                }
                else if (Rune_A > 0)
                {
                    projectile.Destroy();
                }
                else
                    WeaponDamage(hit, 40f, NowDamage);

            };

            projectile.Launch(TargetPosition, 1f);

            projectile.OnUpdate = () =>
            {
                if (!Founded)
                    if (projectile.GetMonstersInRange(15f).Count > 0)
                    {
                        Founded = true;
                        var Target = projectile.GetMonstersInRange(25f).OrderBy(x => Guid.NewGuid()).Take(1).Single();
                        projectile.Launch(Target.Position, 1f);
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
                        int recharge = StartCooldownCharges(15f);
                        CoolDownStarted = true;

                        Task.Delay(recharge + 100).ContinueWith(delegate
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
        [ImplementsPowerBuff(5)]
        class TeleRevertBuff : PowerBuff
        {
            public Vector3D OrigSpot;
            public Actor OrigTele;

            public TeleRevertBuff(Vector3D OrigSpot, Actor OrigTele)
            {
                this.OrigSpot = OrigSpot;
                this.OrigTele = OrigTele;
            }

            public override void Init()
            {
                Timeout = WaitSeconds(ScriptFormula(1));
            }
            public override bool Apply()
            {
                if (!base.Apply())
                    return false;
                return true;
            }
            public override void Remove()
            {
                Timeout.Stop();
                base.Remove();
                StartCooldown(ScriptFormula(20));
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
