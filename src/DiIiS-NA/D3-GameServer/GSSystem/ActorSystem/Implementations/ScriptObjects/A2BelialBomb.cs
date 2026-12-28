using System.Linq;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	// A place in Caldeum where Belial's fire falls every few seconds, whether or not a hero stands on it.
	[HandledSNO(ActorSno._belialfirebomb)]
	class A2BelialBomb : ProximityTriggeredGizmo, IUpdateable
	{
		const int FallingFire = 153000;
		const float InSight = 60f;

		private int _nextFall;

		public A2BelialBomb(MapSystem.World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags)
		{
			CollFlags = 0;
			float DamageMin = World.Game.MonsterLevel * 10f;

			if (World.Game.MonsterLevel > 30)
				DamageMin = World.Game.MonsterLevel * 50f;

			if (World.Game.MonsterLevel > 60)
				DamageMin = World.Game.MonsterLevel * 120f;

			float DamageDelta = DamageMin * 0.3f * World.Game.DmgModifier;
			Attributes[GameAttributes.Damage_Weapon_Min, 0] = DamageMin * World.Game.DmgModifier;
			Attributes[GameAttributes.Damage_Weapon_Delta, 0] = DamageDelta;

			Attributes[GameAttributes.Team_Override] = 2;
			Attributes[GameAttributes.Untargetable] = true;
			Attributes[GameAttributes.NPC_Is_Operatable] = false;
			Attributes[GameAttributes.Operatable] = false;
			Attributes[GameAttributes.Operatable_Story_Gizmo] = false;
			Attributes[GameAttributes.Immunity] = true;
			Attributes.BroadcastChangedIfRevealed();
		}

		public override void OnPlayerApproaching(PlayerSystem.Player player)
		{
		}

		public void Update(int tickCounter)
		{
			if (tickCounter < _nextFall || World == null || !Visible || Hidden) return;
			if (!World.Players.Values.Any(hero => PowerMath.Distance2D(hero.Position, Position) < InSight)) return;
			// The first look only sets the time, or they would all fall at once.
			var first = _nextFall == 0;
			_nextFall = tickCounter + RandomHelper.Next(first ? 0 : 5 * 60, 10 * 60);
			if (!first) World.PowerManager.RunPower(this, FallingFire);
		}
	}
}
