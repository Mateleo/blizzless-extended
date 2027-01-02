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
using DiIiS_NA.GameServer.Core.Types.Math;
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
                CurrentAction = new MoveAction(Body, FleeSpot(Body));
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
                if (!blocked && targetDistance < StrikeFrom(Body, power, Target, attackRange))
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
                else if (Body.WalkSpeed != 0 && CanChase(Body))
                    CurrentAction = Chase(Target, attackRange, powerToUse);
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
                    if (targetDistance < StrikeFrom(Body, power, Target, attackRange))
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
                        CurrentAction = Chase(Target, attackRange, powerToUse);
                }
            }

            else if (Body.WalkSpeed != 0 && MovementHelpers.GetDistance(Body.Position, Body.CheckPointPosition) > 2f)
                CurrentAction = new MoveAction(Body, Body.CheckPointPosition);
        }

        private const float NeighbourRange = 15f;
        private const float ChaseRange = 60f;

        // An ordinary monster walks after a hero within ChaseRange, or packs would stream in from off the screen. A boss, a
        // wave of the quest and a monster that was hit come from as far as they look.
        public static bool CanChase(Actor owner)
        {
            var far = owner is Boss || owner.Attributes[GameAttributes.Quest_Monster] ||
                owner is Monster { Brain: MonsterBrain { AttackedBy: not null } };
            var range = far ? Math.Max(ChaseRange, GameModsConfig.Instance.Monster.LookupRange) : ChaseRange;
            return owner.GetObjectsInRange<Player>(range).Count != 0;
        }

        // A monster that shoots from afar: its shot flies more than 15 units past its body.
        static bool Shoots(Actor body, PowerScript script, float attackRange) =>
            script is SingleProjectileSkill && body is not Boss && attackRange - body.ActorData.Cylinder.Ax2 > 15f;

        // How near a monster comes before it uses a power. One that shoots comes in to two thirds of its range, at least ten
        // units past both bodies, and shoots from there, as Nigel's brigands do after their first knife; it doesn't keep
        // shooting from the edge of its range.
        static float StrikeFrom(Actor body, PowerScript script, Actor target, float attackRange)
        {
            var reach = attackRange + target.ActorData.Cylinder.Ax2;
            if (!Shoots(body, script, attackRange)) return reach;
            var contact = body.ActorData.Cylinder.Ax2 + target.ActorData.Cylinder.Ax2;
            return Math.Min(reach, Math.Max(contact + 10f, reach * 0.65f));
        }

        // Walks up to the target: a blow from its side, a shot from where no wall is in the way.
        public MoveAction Chase(Actor target, float attackRange, int power) => Chase(target, attackRange, power, null, 0);

        private MoveAction Chase(Actor target, float attackRange, int power, Vector3D aside, int asides)
        {
            var reach = attackRange + target.ActorData.Cylinder.Ax2;
            var script = PowerLoader.CreateImplementationForPowerSNO(power);
            script.User = Body;
            var shoots = Shoots(Body, script, attackRange);
            var contact = Body.ActorData.Cylinder.Ax2 + target.ActorData.Cylinder.Ax2;
            var approach = shoots ? contact : StopDistance(contact, reach);
            var shootFrom = StrikeFrom(Body, script, target, attackRange);
            bool Ready() => shoots
                ? PowerMath.Distance2D(Body.Position, target.Position) < shootFrom && !ShotIsBlocked(Body, script, target, attackRange)
                : PowerMath.Distance2D(Body.Position, target.Position) < approach + 0.3f;
            // Near enough to strike, but where another one already stands: on to its own spot, or a pack that comes from one
            // side would strike from inside each other (#269).
            return new MoveAction(Body, target, shoots ? approach : contact * 0.8f, goalOf: () => aside != null ? target.Position + aside : ContactSpot(Body, target, approach))
            {
                Until = () => Ready() && (shoots || !IsCrowded(Body)) || !CanChase(Body),
                Arrived = () =>
                {
                    if (!Ready() || target.Dead || target.World != Body.World) return;
                    // The others stopped while it came: round the target to where there is room now.
                    if (!shoots && asides < StepsAside && IsCrowded(Body) && StepAside(Body, target, approach) is { } step)
                        CurrentAction = Chase(target, attackRange, power, step, asides + 1);
                    else FastAttack(target, power);
                },
            };
        }

        // How far from the target's middle a blow is struck: side by side, a step inside the reach, never inside the target.
        // Half the reach put a big monster with a short blow, such as a Savage Beast, inside the hero (#522).
        public static float StopDistance(float contact, float reach) => Math.Max(contact, Math.Min(reach - 0.5f, contact + 1f));

        // How near the straight way from one place to another comes to a third.
        static float Passes(Vector3D from, Vector3D to, Vector3D by)
        {
            float dx = to.X - from.X, dy = to.Y - from.Y, length = dx * dx + dy * dy;
            var t = length < 0.001f ? 0f : Math.Clamp(((by.X - from.X) * dx + (by.Y - from.Y) * dy) / length, 0f, 1f);
            return PowerMath.Distance2D(new Vector3D(from.X + dx * t, from.Y + dy * t, 0f), new Vector3D(by.X, by.Y, 0f));
        }

        static bool IsCrowded(Actor body) => body.GetObjectsInRange<Monster>(NeighbourRange).Any(other =>
            other != body && !other.Dead && other.Visible && !other.Walking &&
            PowerMath.Distance2D(other.Position, body.Position) < 0.9f * (body.ActorData.Cylinder.Ax2 + other.ActorData.Cylinder.Ax2));

        static readonly float[] Turns = { 0f, 0.3f, -0.3f, 0.6f, -0.6f, 0.9f, -0.9f, 1.2f, -1.2f, 1.5f, -1.5f };

        // Where the monsters around a target stand or are going, and how far from there this one has room.
        static List<(Vector3D At, float Spacing)> Others(Actor body, float distance) =>
            body.GetObjectsInRange<Monster>(distance + NeighbourRange)
                .Where(other => other != body && !other.Dead && other.Visible)
                .Select(other => (other.Walking ? other.Locomotor.Destination : other.Position,
                    body.ActorData.Cylinder.Ax2 + other.ActorData.Cylinder.Ax2))
                .ToList();

        static float Crowd(List<(Vector3D At, float Spacing)> others, Vector3D spot) =>
            others.Select(o => MathF.Max(0f, o.Spacing - PowerMath.Distance2D(o.At, spot))).Append(0f).Max();

        const int StepsAside = 4;

        // One beside its target with no room there: a step round it, at most as far as leads past it and not through, towards
        // the nearest free place. As seen from the target; null when there is none.
        static Vector3D StepAside(Actor body, Actor target, float reach)
        {
            const float step = 0.8f;
            var ring = Math.Max(reach - 0.5f, body.ActorData.Cylinder.Ax2 + target.ActorData.Cylinder.Ax2);
            var others = Others(body, ring);
            var from = MovementHelpers.GetFacingAngle(target.Position, body.Position);
            Vector3D Offset(float turn) => new(MathF.Cos(from + turn) * ring, MathF.Sin(from + turn) * ring, 0f);
            for (var turn = 0.2f; turn < MathF.PI; turn += 0.2f)
                foreach (var side in new[] { turn, -turn })
                {
                    var free = target.Position + Offset(side);
                    if (!body.World.Nav.Walkable(free) || Crowd(others, free) > 0f) continue;
                    var next = Offset(Math.Clamp(side, -step, step));
                    if (body.World.Nav.Walkable(target.Position + next)) return next;
                }
            return null;
        }

        // Where to stand to strike: on the side it comes from, turned aside from where other monsters stand or are going,
        // so that a pack spreads around its target instead of queuing in one spot (#269). Never where the way leads through it.
        public static Vector3D ContactSpot(Actor body, Actor target, float reach)
        {
            var distance = PowerMath.Distance2D(body.Position, target.Position);
            if (distance > reach + 20f) return target.Position;
            var touching = body.ActorData.Cylinder.Ax2 + target.ActorData.Cylinder.Ax2;
            var ring = Math.Max(reach - 0.5f, touching);
            var others = Others(body, distance);
            var baseAngle = distance > 0.1f ? MovementHelpers.GetFacingAngle(target.Position, body.Position) : 0f;
            Vector3D best = null;
            var bestCrowd = float.MaxValue;
            foreach (var turn in Turns)
            {
                var angle = baseAngle + turn;
                var spot = new Vector3D(target.Position.X + MathF.Cos(angle) * ring, target.Position.Y + MathF.Sin(angle) * ring, target.Position.Z);
                if (!body.World.Nav.Walkable(spot) || turn != 0f && Passes(body.Position, spot, target.Position) < touching - 0.25f) continue;
                var crowd = Crowd(others, spot);
                if (crowd <= 0f) return spot;
                if (crowd < bestCrowd) { bestCrowd = crowd; best = spot; }
            }
            return best ?? target.Position;
        }

        // A feared monster runs a few steps, somewhere it can go.
        public static Vector3D FleeSpot(Actor body)
        {
            for (var tries = 0; tries < 8; tries++)
            {
                var spot = PowerContext.RandomDirection(body.Position, 3f, 8f);
                if (body.World.Nav.LineClear(body.Position, spot, 0f)) return spot;
            }
            return body.Position;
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
