using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	public partial class ActI
	{
		const int FallenStar = 87700;
		const int GateAttackAmbientZombies = 193432;
		const string GateFight = "gate-fight", InnFight = "inn-fight";

		// Scene markers of trOut_Tristram_E10_S15: Rumford_TalkLoc, Loc_RumfordFace, GateGuardMark3 and GateGuardMark4.
		static readonly Vector3D RumfordPost = new(20.85f, 173.82f, 23.95f), RumfordFaces = new(26.1f, 196.33f, 24.49f);
		static readonly Vector3D RightGuardPost = new(40.72f, 175.67f, 24.02f), LeftGuardPost = new(13.71f, 167.36f, 24.3f);

		// Rumford and his guards are still fighting the last Risen when the hero arrives; he only has time to talk after that.
		void GuardsFightAtTheGate()
		{
			if (Game.CurrentQuest != FallenStar || Game.CurrentStep != -1) return;
			var town = Game.GetWorld(WorldSno.trout_town);
			town.LockNpcs(GateFight, ActorSno._captainrumfoord);
			var spawners = town.GetActorsBySNO(ActorSno._spawner_zombieskinny_a_immediate)
				.Where(s => s.Tags.ContainsKey(MarkerKeys.QuestRange) && s.Tags[MarkerKeys.QuestRange].Id == GateAttackAmbientZombies).ToList();
			var left = spawners.Count;
			if (left == 0) RumfordHasTimeToTalk(town);
			foreach (var spawner in spawners)
				if (town.SpawnMonster(ActorSno._zombieskinny_a, spawner.Position) is Living risen)
					risen.OnKilled = () => { if (--left == 0) RumfordHasTimeToTalk(town); };
		}

		void RumfordHasTimeToTalk(World town)
		{
			if (Game.CurrentQuest != FallenStar || Game.CurrentStep != -1) return;
			ListenConversation(151087, new Advance());
			town.UnlockNpcs(GateFight);
			Game.QuestManager.AutoSetQuestMarker();
		}

		void GuardsReturnToTheGate()
		{
			var town = Game.GetWorld(WorldSno.trout_town);
			TakePost(ActorSno._captainrumfoord, RumfordPost);
			TakePost(ActorSno._tristramguard_c_gateattack, RightGuardPost);
			TakePost(ActorSno._tristramguard_c, LeftGuardPost);

			void TakePost(ActorSno sno, Vector3D post)
			{
				var guard = town.GetActorsBySNO(sno).FirstOrDefault(a => a.Visible);
				if (guard is not Living { Brain: AggressiveNPCBrain brain } || guard.CurrentScene is not { } scene) return;
				brain.TakePost(scene.Position + post, scene.Position + post + (RumfordFaces - RumfordPost));
			}
		}
	}
}
