using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
    // Manages looping ritual ropes (flag 0x08) from channeling cultists onto an imprisoned NPC.
    // The 2.8.0 client only ends a looping rope when an endpoint actor is removed (FUN_1404da850),
    // while monster corpses linger during their death fade, so each beam uses a dedicated _generic_proxy
    // destroyed on its channeler's OnKilled and synced to late-joining/returning players via Actor.Revealed.
    internal sealed class RitualBeamGroup
    {
        // Client hardpoint table (FUN_140733c20): 1 = HP_chest (tracks kneeling/floating torso, whereas 5 = HP_ManaGather floats overhead).
        internal const int HardpointChest = 1;

        readonly ConcurrentDictionary<uint, EffectActor> _proxies = new();
        readonly List<Monster> _channelers = new();
        Actor _prisoner;
        Action<Player> _onRevealed;
        bool _freed;

        internal bool Freed => _freed;

        internal void Start(
            World world,
            Actor prisoner,
            IEnumerable<Monster> channelers,
            int ropeSNO,
            float originHeight,
            AnimationSno channelerIdle,
            AnimationSno prisonerIdle,
            Func<bool> isActive,
            Action onAllEnded,
            int targetHardpoint = HardpointChest)
        {
            End(resetPrisonerIdle: true);
            if (world == null || prisoner == null) return;

            _prisoner = prisoner;
            _freed = false;

            var ctx = new PowerContext { World = world, User = prisoner };
            foreach (var cultist in channelers)
            {
                if (cultist == null || cultist.Dead || cultist.World != world) continue;
                _channelers.Add(cultist);
                cultist.Brain?.DeActivate();
                cultist.SetFacingRotation(MovementHelpers.GetFacingAngle(cultist, prisoner));
                cultist.SetIdleAnimation(channelerIdle);

                var origin = new Vector3D(cultist.Position.X, cultist.Position.Y, cultist.Position.Z + originHeight);
                var proxy = new EffectActor(ctx, ActorSno._generic_proxy, origin);
                proxy.Spawn(cultist.RotationW);
                _proxies[cultist.GlobalID] = proxy;

                var cultistId = cultist.GlobalID;
                cultist.OnKilled += () => EndBeam(cultistId, onAllEnded);
            }

            if (!_proxies.IsEmpty && prisonerIdle != AnimationSno._NONE)
                prisoner.SetIdleAnimation(prisonerIdle);

            _onRevealed = player => ShowBeams(player, prisoner, ropeSNO, targetHardpoint, isActive);
            prisoner.Revealed += _onRevealed;
            foreach (var player in world.Players.Values)
                if (prisoner.IsRevealedToPlayer(player))
                    ShowBeams(player, prisoner, ropeSNO, targetHardpoint, isActive);
        }

        void ShowBeams(Player player, Actor prisoner, int ropeSNO, int targetHardpoint, Func<bool> isActive)
        {
            if (!isActive()) return;
            if (player?.World == null || prisoner?.World == null || player.World != prisoner.World) return;
            if (!prisoner.IsRevealedToPlayer(player)) return;

            foreach (var proxy in _proxies.Values)
            {
                if (proxy.World != prisoner.World) continue;
                if (!proxy.IsRevealedToPlayer(player)) proxy.Reveal(player);
                proxy.SendRopeEffect(player, ropeSNO, prisoner, targetHardpoint: targetHardpoint);
            }
        }

        void EndBeam(uint cultistId, Action onAllEnded)
        {
            if (!_proxies.TryRemove(cultistId, out var proxy)) return;
            if (proxy.World != null) proxy.Destroy();

            if (_proxies.IsEmpty && !_freed)
            {
                _freed = true;
                onAllEnded?.Invoke();
            }
        }

        internal void End(bool resetPrisonerIdle)
        {
            if (_prisoner != null && _onRevealed != null)
                _prisoner.Revealed -= _onRevealed;
            _onRevealed = null;

            foreach (var key in _proxies.Keys.ToArray())
                if (_proxies.TryRemove(key, out var proxy) && proxy.World != null)
                    proxy.Destroy();

            if (resetPrisonerIdle && _prisoner?.World != null)
                _prisoner.ResetIdleAnimation();
            _prisoner = null;
            _freed = false;

            foreach (var cultist in _channelers)
                if (cultist.World != null && !cultist.Dead)
                    cultist.Brain?.Activate();
            _channelers.Clear();
        }
    }
}
