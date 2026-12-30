using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Pet;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Minions;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem
{
	public class Minion : Living, IUpdateable
	{
		public Actor Master;

		public override ActorType ActorType { get { return ActorType.Monster; } }

		public int SummonLimit = 10;

		public TickTimer LifeTime = null;

		public float DamageCoefficient = 1f;

		// Whom the hero sent it at: struck before any other, as long as it is in reach.
		public Actor PriorityTarget;

		public float CooldownReduction = 1f;

		// Farther than this from the hero, a quest follower stops fighting and catches up.
		public const float EscortLeash = 50f;

		public bool QuestFollower = false;
		public int? LastAttackTick { get; internal set; }
		private int _lastResourceUpdateTick;
		private readonly HashSet<uint> _announcedToPlayers = new();

		public override int Quality
		{
			get
			{
				return (int)SpawnType.Normal;
			}
			set
			{
			}
		}

		// The master's own, now: a pet that lives for hours grows with its master.
		public float PrimaryAttribute => (Master as Player)?.PrimaryAttribute ?? 0f;

		public Minion(MapSystem.World world, ActorSno sno, Actor master, TagMap tags, bool QuestFollow = false, bool Revived = false)
			: base(world, sno, tags)
		{
			Master = master;
			Field2 = 0x8;
			GBHandle.Type = (int)ActorType.Monster; GBHandle.GBID = 1;
			QuestFollower = QuestFollow;
			var monsterLevels = (GameBalance)DiIiS_NA.Core.MPQ.MPQStorage.Data.Assets[SNOGroup.GameBalance][19760].Data;
			if (Revived)
				LifeTime = TickTimer.WaitSeconds(world.Game, 15f);
			Attributes[GameAttributes.Level] = master.Attributes[GameAttributes.Level];
			if (!QuestFollower)
			{
				Attributes[GameAttributes.Hitpoints_Max] = 1000f + (Attributes[GameAttributes.Level] * 150f) + (Attributes[GameAttributes.Alt_Level] * 150f) + (master.Attributes[GameAttributes.Hitpoints_Max_Total] * 0.35f);
				Attributes[GameAttributes.Hitpoints_Cur] = Attributes[GameAttributes.Hitpoints_Max];
				Attributes[GameAttributes.Hitpoints_Max_Percent_Bonus_Multiplicative] = 1;
				Attributes[GameAttributes.Hitpoints_Regen_Per_Second] = 1f;
			}
			TakeCritFromMaster();
			Attributes[GameAttributes.Damage_Weapon_Min, 0] = master.Attributes[GameAttributes.Damage_Weapon_Min_Total, 0];
			Attributes[GameAttributes.Damage_Weapon_Delta, 0] = master.Attributes[GameAttributes.Damage_Weapon_Delta_Total, 0];

			_lastResourceUpdateTick = 0;

			if (master != null)
			{
				Attributes[GameAttributes.TeamID] = master.Attributes[GameAttributes.TeamID];
				if (master is Player)
				{
					if ((master as Player).Followers.Values.Count(a => a == sno) >= SummonLimit)
						(master as Player).DestroyFollower(sno);

					(master as Player).SetFollowerIndex(sno);
					(master as Player).Followers.Add(GlobalID, sno);
				}
			}
		}

		private static readonly GameAttributeF[] Crit = { GameAttributes.Weapon_Crit_Chance, GameAttributes.Crit_Damage_Percent, GameAttributes.Crit_Percent_Bonus_Capped };
		private readonly float[] _masterCrit = new float[Crit.Length];

		// Adds what changed, so that the pet's own buffs stay.
		private void TakeCritFromMaster()
		{
			for (var i = 0; i < Crit.Length; i++)
			{
				var now = Master.Attributes[Crit[i]];
				if (now == _masterCrit[i]) continue;
				Attributes[Crit[i]] += now - _masterCrit[i];
				_masterCrit[i] = now;
			}
		}

		private bool _offersTalk;

		internal bool OffersTalk(int conversation) => QuestFollower && World?.Game.QuestProgress?.Talk is { } talk &&
			talk.Speaker == SNO && talk.Conversation == conversation;

		private void RefreshTalk()
		{
			var offered = World.Game.QuestProgress?.Talk is { } talk && talk.Speaker == SNO;
			if (offered == _offersTalk) return;
			_offersTalk = offered;
			Attributes[GameAttributes.Untargetable] = !offered;
			Attributes[GameAttributes.NPC_Is_Operatable] = offered;
			for (var slot = 0; slot < 8; slot++)
			{
				Attributes[GameAttributes.NPC_Has_Interact_Options, slot] = offered;
				Attributes[GameAttributes.Conversation_Icon, slot] = offered ? 2 : 0;
			}
			Attributes.BroadcastChangedIfRevealed();
		}

		public override void OnTargeted(Player player, TargetMessage message)
		{
			if (World.Game.QuestProgress?.Talk is { } talk && OffersTalk(talk.Conversation))
				player.Conversations.StartConversation(talk.Conversation, this);
		}

		public virtual void Update(int tickCounter)
		{
			if (Brain == null || World == null)
				return;

			if (QuestFollower) RefreshTalk();
			Brain.Update(tickCounter);

			if (World.Game.TickCounter % 30 == 0 && !Dead)
			{
				if (Master != null) TakeCritFromMaster();
				float tickSeconds = 1f / 60f * (World.Game.TickCounter - _lastResourceUpdateTick);
				_lastResourceUpdateTick = World.Game.TickCounter;
				if (!QuestFollower)
				{
					float quantity = tickSeconds * Attributes[GameAttributes.Hitpoints_Regen_Per_Second];

					if (Attributes[GameAttributes.Hitpoints_Cur] < Attributes[GameAttributes.Hitpoints_Max_Total])
					{
						Attributes[GameAttributes.Hitpoints_Cur] = Math.Min(
							Attributes[GameAttributes.Hitpoints_Cur] + quantity,
							Attributes[GameAttributes.Hitpoints_Max_Total]);

						Attributes.BroadcastChangedIfRevealed();
					}
				}
			}

			if (LifeTime != null && LifeTime.TimedOut)
			{
				if (Master != null && Master is Player)
				{
					(Master as Player).Followers.Remove(GlobalID);
					(Master as Player).FreeFollowerIndex(SNO);
					(Master as Player).Revived.Remove(this);
				}
				(Master as Player).InGameClient.SendMessage(new PetDetachMessage()
				{
					PetId = DynamicID(Master as Player)
				});
				if (this is SkeletalMage)
				{
					if ((this as SkeletalMage).Rune_Flesh)
						World.SpawnMonster(ActorSno._p6_necro_corpse_flesh, Position);
				}

				Destroy();
				return;
			}
		}

		public void SetBrain(AISystem.Brain brain)
		{
			Brain = brain;
		}

		public void AddPresetPower(int powerSNO)
		{
			(Brain as MinionBrain).AddPresetPower(powerSNO);
		}

		protected virtual bool ListedAsPet => true;

		protected override bool OnReveal(Player player)
		{
			if (!base.OnReveal(player))
				return false;
			if (!ListedAsPet) return true;
			if (QuestFollower)
			{
				// The 2.8.0 client (FUN_1401c08e0) unconditionally prints "<Name> is now following you!"
				// on PetMessage Type 0x18. On re-reveals (teleports, world changes, re-entering range),
				// Type 0x1b binds the new actor ID to the same named top-left portrait (FUN_14028d970,
				// FUN_140290270) without re-announcing.
				int petType = _announcedToPlayers.Add(player.GlobalID) ? 0x18 : 0x1b;
				player.InGameClient.SendMessage(new PetMessage()
				{
					Owner = player.PlayerIndex,
					Index = 1,
					PetId = DynamicID(player),
					Type = petType,
				});
			}
			else
			{
				int TypeID = 7;
				int PlusIndex = 0;
				if (this is BaseGolem ||
					this is IceGolem ||
					this is BoneGolem ||
					this is DecayGolem ||
					this is ConsumeFleshGolem ||
					this is BloodGolem)
					TypeID = 27;
				if (this is SkeletalMage)
				{
					PlusIndex += 10;
					TypeID = 9;
				}
				if (this is NecromancerSkeleton_A)
					TypeID = 28;

				if (player.GlobalID == Master.GlobalID && !(this is CorpseSpider || this is CorpseSpiderQueen))
					player.InGameClient.SendMessage(new PetMessage()
					{
						Owner = player.PlayerIndex,
						Index = player.CountFollowers(SNO) + PlusIndex,
						PetId = DynamicID(player),
						Type = TypeID,
					});
			}
			return true;
		}
		protected override bool OnUnreveal(Player player)
		{
			if (!base.OnUnreveal(player))
				return false;

			if (QuestFollower && ListedAsPet)
			{
				if(IsRevealedToPlayer(player))
				player.InGameClient.SendMessage(new PetDetachMessage()
				{
					PetId = DynamicID(player),
				});
			}

			return true;
		}
	}
}
