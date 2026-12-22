using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.QuestSystem.QuestEvents;

namespace DiIiS_NA.GameServer.GSSystem.QuestSystem
{
	public partial class ActI
	{
		const int FallenStar = 87700;
		const int GateAttackAmbientZombies = 193432;
		const string GateFight = "gate-fight", InnFight = "inn-fight";

		const int OldRuins = 101351, OldTristramCallout = 174619;

		public bool HuntsWretchedMothers => Game.CurrentQuest == FallenStar && Game.CurrentStep is not (55 or 26) &&
			!(QuestTriggers.TryGetValue((int)ActorSno._zombiefemale_a_tristramquest_unique, out var bonus) && Game.CurrentStep == 27 && bonus.Counter >= bonus.Count);

		// "Old Tristram. Diablo himself once walked this place.": no data file starts it; retail plays it about 4 s after
		// the hero reaches The Old Ruins (#223).
		public void HeroReaches(Player hero, int levelArea)
		{
			bool Hunting() => Game.CurrentQuest == FallenStar && Game.CurrentStep == 27;
			if (levelArea != OldRuins || !Hunting() || !Game.TryMarkHeroCallout(hero.HeroKey, OldTristramCallout)) return;
			hero.Conversations.Schedule(OldTristramCallout, 210, () => hero.World?.SNO == WorldSno.trout_town && Hunting(), source: "code:old-ruins");
		}

		// Scene markers of trOut_Tristram_E10_S15: Rumford_TalkLoc, Loc_RumfordFace, GateGuardMark3 and GateGuardMark4.
		static readonly Vector3D RumfordPost = new(20.85f, 173.82f, 23.95f), RumfordFaces = new(26.1f, 196.33f, 24.49f);
		static readonly Vector3D RightGuardPost = new(40.72f, 175.67f, 24.02f), LeftGuardPost = new(13.71f, 167.36f, 24.3f);

		// Rumford and his guards are still fighting the last Risen when the hero arrives; he only has time to talk after that.
		void GuardsFightAtTheGate()
		{
			if (Game.CurrentQuest != FallenStar || Game.CurrentStep != -1) return;
			var town = Game.GetWorld(WorldSno.trout_town);
			town.LockNpcs(GateFight, ActorSno._captainrumfoord);
			var attackers = GateSpawners(town).Select(spawner => town.SpawnMonster(ActorSno._zombieskinny_a, spawner.Position)).OfType<Living>().ToList();
			var left = attackers.Count;
			if (left == 0) RumfordHasTimeToTalk(town);
			foreach (var risen in attackers) risen.OnKilled = () => { if (--left == 0) RumfordHasTimeToTalk(town); };
		}

		static IEnumerable<Actor> GateSpawners(World town) => town.GetActorsBySNO(ActorSno._spawner_zombieskinny_a_immediate)
			.Where(s => s.Tags.ContainsKey(MarkerKeys.QuestRange) && s.Tags[MarkerKeys.QuestRange].Id == GateAttackAmbientZombies);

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
			// The posts are relative to the gate's scene, which a guard may have left while fighting.
			if (GateSpawners(town).FirstOrDefault()?.CurrentScene is not { } gate) return;
			TakePost(ActorSno._captainrumfoord, RumfordPost);
			TakePost(ActorSno._tristramguard_c_gateattack, RightGuardPost);
			TakePost(ActorSno._tristramguard_c, LeftGuardPost);

			void TakePost(ActorSno sno, Vector3D post)
			{
				var guard = town.GetActorsBySNO(sno).FirstOrDefault(a => a.Visible);
				if (guard is not Living { Brain: AggressiveNPCBrain brain }) return;
				brain.TakePost(gate.Position + post, gate.Position + post + (RumfordFaces - RumfordPost));
			}
		}
	}
}
