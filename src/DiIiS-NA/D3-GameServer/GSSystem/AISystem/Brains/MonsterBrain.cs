using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Extensions;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Actions;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations.MonsterSkills;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.AISystem.Brains
{
    public class MonsterBrain : Brain
    {
        private readonly Logger _logger;

        public Dictionary<int, Cooldown> PresetPowers { get; private set; }

        private TickTimer _powerDelay;

        public struct Cooldown
        {
            public TickTimer CooldownTimer;
            public float CooldownTime;
        }

        private bool _warnedNoPowers;
        private Actor Target { get; set; }
        private readonly int _mpqPowerCount;
        private bool _feared = false;

        public Actor AttackedBy = null;
        public TickTimer TimeoutAttacked = null;

        public Actor PriorityTarget = null;

        public MonsterBrain(Actor body)
            : base(body)
        {
            _logger = LogManager.CreateLogger(GetType().Name);

            PresetPowers = new Dictionary<int, Cooldown>();

            if (body.ActorData.MonsterSNO <= 0)
            {
                _logger.Warn($"$[red]${GetType().Name}$[/]$ - Monster \"{body.SNO}\" has no monster SNO");
                return;
            }

            var monsterData =
                (DiIiS_NA.Core.MPQ.FileFormats.Monster)MPQStorage.Data.Assets[SNOGroup.Monster][
                    body.ActorData.MonsterSNO].Data;
            _mpqPowerCount = monsterData.SkillDeclarations.Count(e => e.SNOPower != -1);
            for (int i = 0; i < monsterData.SkillDeclarations.Length; i++)
            {
                if (monsterData.SkillDeclarations[i].SNOPower == -1) continue;
                if (!PowerLoader.HasImplementationForPowerSNO(monsterData.SkillDeclarations[i].SNOPower)) continue;
                var cooldownTime = monsterData.MonsterSkillDeclarations[i].Timer / 10f;
                PresetPowers.Add(monsterData.SkillDeclarations[i].SNOPower,
                    new Cooldown { CooldownTimer = null, CooldownTime = cooldownTime });
            }

            if (monsterData.SkillDeclarations.All(s => s.SNOPower != 30592))
                PresetPowers.Add(30592,
                    new Cooldown { CooldownTimer = null, CooldownTime = 0f });
        }

        public override void Think(int tickCounter)
        {
            switch (Body.SNO)
            {
                case ActorSno._uber_siegebreakerdemon:
                case ActorSno._a4dun_garden_corruption_monster:
                case ActorSno._a4dun_garden_hellportal_pillar:
                case ActorSno._belialvoiceover:
                    return;
            }

            if (Body.Hidden)
                return;

            if (CurrentAction != null && PriorityTarget != null &&
                PriorityTarget.Attributes[GameAttributes.Is_Helper] == true)
            {
                PriorityTarget = null;
                CurrentAction.Cancel(tickCounter);
                CurrentAction = null;
                return;
            }

            if (tickCounter % 60 != 0) return;

            if (Body is NPC) return;

            if (!Body.Visible || Body.Dead) return;

            if (Body.World.Game.Paused) return;
            if (Body.Attributes[GameAttributes.Disabled]) return;

            if (Body.Attributes[GameAttributes.Frozen] ||
                Body.Attributes[GameAttributes.Stunned] ||
                Body.Attributes[GameAttributes.Blind] ||
                Body.Attributes[GameAttributes.Webbed] ||
                Body.Disable ||
                Body.World.BuffManager.GetFirstBuff<KnockbackBuff>(Body) != null ||
                Body.World.BuffManager.GetFirstBuff<SummonedBuff>(Body) != null)
            {
                if (CurrentAction != null)
                {
                    CurrentAction.Cancel(tickCounter);
                    CurrentAction = null;
                }

                _powerDelay = null;

                return;
            }

            if (Body.Attributes[GameAttributes.Feared])
            {
                if (_feared && CurrentAction != null) return;
                if (CurrentAction != null)
                {
                    CurrentAction.Cancel(tickCounter);
                    CurrentAction = null;
                }

                _feared = true;
                CurrentAction = new MoveToPointWithPathfindAction(
                    Body,
                    PowerContext.RandomDirection(Body.Position, 3f, 8f)
                );
                return;
            }

            _feared = false;

            if (CurrentAction != null) return;
            _powerDelay ??= new SecondsTickTimer(Body.World.Game, 1.0f);
            if (AttackedBy != null || Body.GetObjectsInRange<Player>(GameModsConfig.Instance.Monster.LookupRange).Count != 0)
            {
                if (!_powerDelay.TimedOut) return;

                _powerDelay = new SecondsTickTimer(Body.World.Game, 1.0f);

                RefreshPriorityTarget();

                if (PriorityTarget == null)
                {
                    Actor[] targets;

                    if (Body.Attributes[GameAttributes.Team_Override] == 1)
                        targets = Body.GetObjectsInRange<Monster>(GameModsConfig.Instance.Monster.LookupRange + 10f)
                            .Where(p => !p.Dead && p != Body)
                            .OrderBy((monster) => PowerMath.Distance2D(monster.Position, Body.Position))
                            .ToArray();
                    else
                        targets = Body.GetActorsInRange(GameModsConfig.Instance.Monster.LookupRange)
                            .Where(p => ((p is Player) && !p.Dead && p.Attributes[GameAttributes.Loading] == false &&
                                         p.Attributes[GameAttributes.Is_Helper] == false &&
                                         p.World.BuffManager.GetFirstBuff<ActorGhostedBuff>(p) == null)
                                        || ((p is Minion) && !p.Dead && p.Attributes[GameAttributes.Is_Helper] == false)
                                        || (p is DesctructibleLootContainer { IsMonsterTarget: true })
                                        || ((p is Hireling) && !p.Dead)
                            )
                            .OrderBy((actor) => PowerMath.Distance2D(actor.Position, Body.Position))
                            .ToArray();

                    if (targets.Length == 0) return;

                    Target = targets.First();
                }
                else
                    Target = PriorityTarget;

                int powerToUse = PickPowerToUse();
                if (powerToUse <= 0) return;
                PowerScript power = PowerLoader.CreateImplementationForPowerSNO(powerToUse);
                power.User = Body;
                float attackRange = Math.Min(AttackRange(Body, power, powerToUse), Body.ActorData.Cylinder.Ax2 + 35f);
                float targetDistance = PowerMath.Distance2D(Target.Position, Body.Position);
                bool blocked = ShotIsBlocked(Body, power, Target, attackRange);
                if (!blocked && targetDistance < attackRange + Target.ActorData.Cylinder.Ax2)
                {
                    if (Body.WalkSpeed != 0)
                        Body.TranslateFacing(Target.Position, false);

                    CurrentAction = new PowerAction(Body, powerToUse, Target);

                    PresetPowers[powerToUse] = power switch
                    {
                        SummoningSkill => new Cooldown
                        {
                            CooldownTimer = null, CooldownTime = (Body is Boss ? 15f : 7f)
                        },
                        MonsterAffixSkill monsterAffixSkill => new Cooldown
                        {
                            CooldownTimer = null, CooldownTime = monsterAffixSkill.CooldownTime
                        },
                        _ => PresetPowers[powerToUse]
                    };

                    if (PresetPowers[powerToUse].CooldownTime > 0f)
                        PresetPowers[powerToUse] = new Cooldown
                        {
                            CooldownTimer =
                                new SecondsTickTimer(Body.World.Game, PresetPowers[powerToUse].CooldownTime),
                            CooldownTime = PresetPowers[powerToUse].CooldownTime
                        };

                    if (powerToUse is 96925 or 223284)
                        PresetPowers[powerToUse] = new Cooldown
                            { CooldownTimer = new SecondsTickTimer(Body.World.Game, 10f), CooldownTime = 10f };
                }
                else if (Body.WalkSpeed != 0)
                {
                    if (Body.SNO.IsWoodwraithOrWasp())
                    {
                        _logger.Trace(
                            $"{GetType().Name} $[underline white]${nameof(MoveToPointAction)}$[/]$ to target $[white]${Target.ActorType}$[/]$ [{Target.Position}]");
                        CurrentAction = new MoveToPointAction(
                            Body, Target.Position
                        );
                    }
                    else if (MoveToTargetWithPathfindAction.CanChase(Body))
                    {
                        _logger.Trace(
                            $"{GetType().Name} {nameof(MoveToTargetWithPathfindAction)} to target [{Target.ActorType}] {Target.SNO.ToString()}");
                        CurrentAction = new MoveToTargetWithPathfindAction(
                            Body,
                            Target,
                            attackRange + Target.ActorData.Cylinder.Ax2,
                            powerToUse
                        );
                    }
                }
                else
                {
                    var selectedPower = Body.SNO switch
                    {
                        ActorSno._a1dun_leor_firewall2 => 223284,
                        _ => powerToUse
                    };
                    if (selectedPower != powerToUse)
                    {
                        powerToUse = selectedPower;
                        power = PowerLoader.CreateImplementationForPowerSNO(powerToUse);
                        power.User = Body;
                    }
                    // Stationary monsters cannot close the gap; skip out-of-range casts instead of burning cooldowns.
                    if (blocked || targetDistance >= AttackRange(powerToUse) + Target.ActorData.Cylinder.Ax2)
                        return;

                    CurrentAction = new PowerAction(Body, powerToUse, Target);

                    PresetPowers[powerToUse] = power switch
                    {
                        SummoningSkill => new Cooldown
                        {
                            CooldownTimer = null, CooldownTime = (Body is Boss ? 15f : 7f)
                        },
                        MonsterAffixSkill skill => new Cooldown
                        {
                            CooldownTimer = null, CooldownTime = skill.CooldownTime
                        },
                        _ => PresetPowers[powerToUse]
                    };

                    if (PresetPowers[powerToUse].CooldownTime > 0f)
                        PresetPowers[powerToUse] = new Cooldown
                        {
                            CooldownTimer =
                                new SecondsTickTimer(Body.World.Game, PresetPowers[powerToUse].CooldownTime),
                            CooldownTime = PresetPowers[powerToUse].CooldownTime
                        };

                    if (powerToUse is 96925 or 223284)
                        PresetPowers[powerToUse] = new Cooldown
                            { CooldownTimer = new SecondsTickTimer(Body.World.Game, 10f), CooldownTime = 10f };
                }
            }

            else if (Body.GetObjectsInRange<Living>(GameModsConfig.Instance.Monster.LookupRange).Count != 0)
            {
                if (!_powerDelay.TimedOut) return;
                _powerDelay = new SecondsTickTimer(Body.World.Game, 1.0f);

                RefreshPriorityTarget();

                if (PriorityTarget == null)
                {
                    var targets = Body.GetActorsInRange(GameModsConfig.Instance.Monster.LookupRange)
                        .Where(p => ((p is LorathNahr_NPC) && !p.Dead)
                                    || ((p is CaptainRumford) && !p.Dead)
                                    || (p is DesctructibleLootContainer { IsMonsterTarget: true })
                                    || ((p is Cain) && !p.Dead))
                        .OrderBy((actor) => PowerMath.Distance2D(actor.Position, Body.Position))
                        .ToArray();

                    if (targets.Length == 0)
                    {
                        targets = Body.GetActorsInRange(20f)
                            .Where(p => ((p is Monster) && !p.Dead)
                                        || ((p is CaptainRumford) && !p.Dead)
                            )
                            .OrderBy((actor) => PowerMath.Distance2D(actor.Position, Body.Position))
                            .ToArray();

                        if (targets.Length == 0)
                            return;

                        foreach (var monsterActor in targets.Where(tar => Target == null))
                            if (monsterActor is Monster { Brain: MonsterBrain brain } monster && monsterActor != Body)
                                if (brain.AttackedBy != null && !IsInvalidPriorityTarget(brain.AttackedBy, GameModsConfig.Instance.Monster.LookupRange * 1.5f))
                                    Target = brain.AttackedBy;
                    }
                    else
                    {
                        Target = targets.First();
                    }

                    foreach (var tar in targets)
                        if (tar is DesctructibleLootContainer { IsMonsterTarget: true } &&
                            tar.SNO != ActorSno._trout_wagon_barricade)
                        {
                            Target = tar;
                            break;
                        }
                }
                else
                    Target = PriorityTarget;

                int powerToUse = PickPowerToUse();
                if (powerToUse > 0)
                {
                    PowerScript power = PowerLoader.CreateImplementationForPowerSNO(powerToUse);
                    power.User = Body;
                    if (Target == null)
                    {
                        return;
                    }

                    float attackRange = Math.Min(AttackRange(Body, power, powerToUse), Body.ActorData.Cylinder.Ax2 + 35f);
                    float targetDistance = PowerMath.Distance2D(Target.Position, Body.Position);
                    if (targetDistance < attackRange + Target.ActorData.Cylinder.Ax2)
                    {
                        if (Body.WalkSpeed != 0)
                            Body.TranslateFacing(Target.Position,
                                false);

                        _logger.Trace(
                            $"{GetType().Name} {nameof(PowerAction)} to target [{Target.ActorType}] {Target.SNO.ToString()}");
                        CurrentAction = new PowerAction(Body, powerToUse, Target);

                        PresetPowers[powerToUse] = power switch
                        {
                            SummoningSkill => new Cooldown
                            {
                                CooldownTimer = null, CooldownTime = (Body is Boss ? 15f : 7f)
                            },
                            MonsterAffixSkill monsterSkill => new Cooldown
                            {
                                CooldownTimer = null, CooldownTime = monsterSkill.CooldownTime
                            },
                            _ => PresetPowers[powerToUse]
                        };

                        if (PresetPowers[powerToUse].CooldownTime > 0f)
                            PresetPowers[powerToUse] = new Cooldown
                            {
                                CooldownTimer = new SecondsTickTimer(Body.World.Game,
                                    PresetPowers[powerToUse].CooldownTime),
                                CooldownTime = PresetPowers[powerToUse].CooldownTime
                            };
                    }
                    else if (Body.WalkSpeed != 0)
                    {
                        if (Body.SNO.IsWoodwraithOrWasp())
                        {
                            _logger.Trace(
                                $"{GetType().Name} {nameof(MoveToPointAction)} to target [{Target.Position}]");

                            CurrentAction = new MoveToPointAction(
                                Body, Target.Position
                            );
                        }
                        else
                        {
                            _logger.Trace(
                                $"{GetType().Name} {nameof(MoveToTargetWithPathfindAction)} to target [{Target.ActorType}] {Target.SNO.ToString()}");

                            CurrentAction = new MoveToTargetWithPathfindAction(
                                Body,
                                Target,
                                attackRange + Target.ActorData.Cylinder.Ax2,
                                powerToUse
                            );
                        }
                    }
                }
            }

            else
            {
                if (Body.Position != Body.CheckPointPosition)
                    CurrentAction = new MoveToPointWithPathfindAction(Body, Body.CheckPointPosition);
            }
        }

        public static Core.Types.Math.Vector3D RandomPossibleDirection(Core.Types.Math.Vector3D position,
            float minRadius, float maxRadius, MapSystem.World world)
        {
            float angle = (float)(FastRandom.Instance.NextDouble() * Math.PI * 2);
            float radius = minRadius + (float)FastRandom.Instance.NextDouble() * (maxRadius - minRadius);
            Core.Types.Math.Vector3D point = null;
            int tryC = 0;
            while (tryC < 100)
            {
                point = new Core.Types.Math.Vector3D(position.X + (float)Math.Cos(angle) * radius,
                    position.Y + (float)Math.Sin(angle) * radius,
                    position.Z);
                if (world.CheckLocationForFlag(point, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk))
                    break;
                tryC++;
            }

            return point;
        }

        // Only what flies is stopped by a wall. A boss's arena is his own business.
        internal static bool ShotIsBlocked(Actor body, PowerScript power, Actor target, float attackRange) =>
            power is SingleProjectileSkill && body is not Boss && IsBlocked(body, target, attackRange);

        public void FastAttack(Actor target, int skillSno)
        {
            PowerScript power = PowerLoader.CreateImplementationForPowerSNO(skillSno);
            power.User = Body;
            if (Body.WalkSpeed != 0)
                Body.TranslateFacing(target.Position, false);
            _logger.Trace(
                $"{GetType().Name} {nameof(FastAttack)} {nameof(PowerAction)} to target [{target.ActorType}] {target.SNO.ToString()}");
            CurrentAction = new PowerAction(Body, skillSno, target);

            PresetPowers[skillSno] = power switch
            {
                SummoningSkill => new Cooldown { CooldownTimer = null, CooldownTime = (Body is Boss ? 15f : 7f) },
                MonsterAffixSkill monsterAffixSkill => new Cooldown
                {
                    CooldownTimer = null, CooldownTime = monsterAffixSkill.CooldownTime
                },
                _ => PresetPowers[skillSno]
            };

            if (PresetPowers[skillSno].CooldownTime > 0f)
                PresetPowers[skillSno] = new Cooldown
                {
                    CooldownTimer = new SecondsTickTimer(Body.World.Game, PresetPowers[skillSno].CooldownTime),
                    CooldownTime = PresetPowers[skillSno].CooldownTime
                };
        }

        public bool IsInvalidPriorityTarget(Actor target, float maxRange) =>
            target.Dead
            || target.World != Body.World
            || (target is Player p && (p.Attributes[GameAttributes.Loading] || p.World?.BuffManager?.GetFirstBuff<ActorGhostedBuff>(p) != null))
            || PowerMath.Distance2D(target.Position, Body.Position) > maxRange;

        public void RefreshPriorityTarget()
        {
            var maxRange = GameModsConfig.Instance.Monster.LookupRange * 1.5f;
            if (Target != null && IsInvalidPriorityTarget(Target, maxRange))
                Target = null;
            if (PriorityTarget != null && IsInvalidPriorityTarget(PriorityTarget, maxRange))
                PriorityTarget = null;

            if (AttackedBy != null)
            {
                if (IsInvalidPriorityTarget(AttackedBy, maxRange))
                    AttackedBy = null;
                else
                    PriorityTarget = AttackedBy;
            }
        }

        protected virtual int PickPowerToUse()
        {
            if (!_warnedNoPowers && PresetPowers.Count == 0)
            {
                _logger.Warn(
                    $"Monster $[red]$\"{Body.Name}\"$[/]$ has no usable powers. {_mpqPowerCount} are defined in mpq data.");
                _warnedNoPowers = true;
                return -1;
            }

            if (PresetPowers.Count <= 0) return -1;

            var availablePowers = PresetPowers
                .Where(p => (p.Value.CooldownTimer == null || p.Value.CooldownTimer.TimedOut) &&
                            PowerLoader.HasImplementationForPowerSNO(p.Key) &&
                            (Body is not Boss || PowerLoader.CreateImplementationForPowerSNO(p.Key) is not BossSkill skill || skill.CanCast(Body, Target)))
                .Select(p => p.Key).ToList();
            if (availablePowers.Where(p => p != 30592).TryPickRandom(out var selectedPower))
            {
                return selectedPower;
            }

            if (availablePowers.Contains(30592))
                return 30592;

            return -1;
        }

        public void AddPresetPower(int powerSno)
        {
            if (PresetPowers.ContainsKey(powerSno))
            {
                _logger.Debug($"Monster $[red]$\"{Body.Name}\"$[/]$ already has power {powerSno}.");
                return;
            }

            PresetPowers.Add(powerSno,
                PresetPowers.ContainsKey(30592)
                    ? new Cooldown { CooldownTimer = null, CooldownTime = 5f }
                    : new Cooldown
                        { CooldownTimer = null, CooldownTime = 1f + (float)FastRandom.Instance.NextDouble() });
        }

        public void RemovePresetPower(int powerSno)
        {
            if (PresetPowers.ContainsKey(powerSno))
            {
                PresetPowers.Remove(powerSno);
            }
        }
    }
}
