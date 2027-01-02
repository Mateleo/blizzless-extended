using DiIiS_NA.Core.Helpers.Hash;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations.Hirelings;
using DiIiS_NA.GameServer.GSSystem.GameSystem;
using DiIiS_NA.GameServer.GSSystem.GeneratorsSystem;
using DiIiS_NA.GameServer.GSSystem.ItemsSystem;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Animation;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Base;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Effect;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.Misc;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.World;
using DiIiS_NA.GameServer.MessageSystem.Message.Fields;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.GSSystem.GameSystem;
using DiIiS_NA.LoginServer.Battle;
using Circle = DiIiS_NA.GameServer.Core.Types.Misc.Circle;
using Player = DiIiS_NA.GameServer.GSSystem.PlayerSystem.Player;
using Scene = DiIiS_NA.GameServer.GSSystem.MapSystem.Scene;
using World = DiIiS_NA.GameServer.GSSystem.MapSystem.World;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem
{
	public abstract class Actor : WorldObject
	{
		private static readonly Logger Logger = LogManager.CreateLogger();

		public SNOHandle ActorSNO { get; private set; }

		public ActorSno SNO => (ActorSno)ActorSNO.Id;

		public string Name => ActorSNO.Name;

		public ActorSno NameSNO { get; set; }

		public bool Disable = false;

		public bool Spawner = false;

		public abstract ActorType ActorType { get; }

		public object _payloadLock = new();

		public virtual Scene CurrentScene
		{
			get { return World.QuadTree.Query<Scene>(Bounds).FirstOrDefault(); }
		}

		public bool Spawned { get; private set; }
		public int GroupId = 0;
		public int NumberInWorld = 0;
		public const int DefaultQueryProximityLenght = 240;

		public int DefaultQueryProximityRadius = 100;
		public float LastSecondCasts = 0;

		public virtual PRTransform Transform
		{
			get { return new PRTransform { Quaternion = new Quaternion { W = RotationW, Vector3D = RotationAxis }, Vector3D = Position }; }
		}

		public void SetFacingRotation(float facingAngle)
		{
			if (!Spawner)
			{
				Quaternion q = Quaternion.FacingRotation(facingAngle);
				RotationW = q.W;
				RotationAxis = q.Vector3D;
			}
		}

		public TagMap Tags { get; private set; }

		public GameAttributeMap Attributes { get; }

		public List<Affix> AffixList { get; set; }

		public GBHandle GBHandle { get; private set; }

		public int CollFlags { get; set; }

		public bool HasLoot { get; set; }

		public bool Dead = false;
		public bool Alive => !Dead;

		public bool Visible { get; private set; }

		public DiIiS_NA.Core.MPQ.FileFormats.QuestRange _questRange;

		protected DiIiS_NA.Core.MPQ.FileFormats.ConversationList ConversationList;
		protected int ConversationListSno = -1;
		public Vector3D CheckPointPosition { get; set; }
		public Vector3D CurrentDestination { get; set; }

		public virtual bool HasWorldLocation
		{
			get { return true; }
		}

		public float HitRadius => SNO is ActorSno._x1_death_orb_monster or ActorSno._x1_death_orb_master_monster
			? ActorData.Sphere.Radius
			: ActorData.Cylinder.Ax2;

		public DiIiS_NA.Core.MPQ.FileFormats.ActorData ActorData
			=> (DiIiS_NA.Core.MPQ.FileFormats.ActorData)MPQStorage.Data.Assets[SNOGroup.Actor][(int)SNO].Data;

		public DiIiS_NA.Core.MPQ.FileFormats.AnimSet AnimationSet
		{
			get
			{
				if (ActorData.AnimSetSNO != -1)
					return (DiIiS_NA.Core.MPQ.FileFormats.AnimSet)MPQStorage.Data.Assets[SNOGroup.AnimSet][ActorData.AnimSetSNO].Data;
				else
					return null;
			}
		}

		public float WalkSpeed = 0.108f;

		public int Field2 = 0x00000000;
		public int Field7 = -1;

		public virtual int Quality { get; set; }

		public byte Field10 = 0x00;
		public int? Field11 = null;

		public int? MarkerSetSNO { get; private set; }

		public bool Hidden = false;

		public bool AdjustPosition = true;

		public int OriginalLevelArea = -1;

		public int? MarkerSetIndex { get; private set; }

		private const int FalseCrypt = 123267, SecondFalseCrypt = 123280;
		private int _snoTriggeredConversation = -1;
		private int _snoTriggeredConversationList = -1;
		private DiIiS_NA.Core.MPQ.FileFormats.QuestRange _questRange2;
		private float _triggerDistance = -1f;
		private float _triggerBoxX = -1f;
		private float _triggerBoxY = -1f;
		private float _triggerBoxZ = -1f;
		private bool _isOneShotTrigger;
		private bool _isBoxTrigger;
		private bool _isTriggerGizmo;
		private int _triggerCooldownTicks = 900;
		private System.Collections.Concurrent.ConcurrentDictionary<ulong, bool> _triggeredHeroes;
		private System.Collections.Concurrent.ConcurrentDictionary<ulong, bool> _heroesInTrigger;
		private System.Collections.Concurrent.ConcurrentDictionary<ulong, int> _lastTriggerTickByHero;

		protected Actor(World world, ActorSno sno, TagMap tags, bool isMarker = false)
			: base(world, world.IsPvP ? World.NewActorPvPID : world.Game.NewActorGameId)
		{
			Tags = tags;

			Attributes = new GameAttributeMap(this);

			if (isMarker) return;

			AffixList = new List<Affix>();

			ActorSNO = new SNOHandle(SNOGroup.Actor, (int)sno);
			NameSNO = sno;
			HasLoot = true;

			if (ActorData.TagMap.ContainsKey(ActorKeys.TeamID))
			{
				Attributes[GameAttributes.TeamID] = ActorData.TagMap[ActorKeys.TeamID];
			}
			Spawned = false;
			Size = new Size(1, 1);
			GBHandle = new GBHandle { Type = -1, GBID = -1 };
			CollFlags = ActorData.ActorCollisionData.CollFlags.I3;

			ReadTags();
			if (_questRange != null)
				World.Game.QuestManager.OnQuestProgress += QuestProgress;
			UpdateQuestRangeVisibility();
		}

		protected Actor(World world, ActorSno sno)
			: this(world, sno, null)
		{ }

		protected virtual void QuestProgress()
		{
			try
			{
				UpdateQuestRangeVisibility();
			}
			catch (Exception e)
			{
				Logger.WarnException(e, "quest_OnQuestProgress exception: ");
			}
		}
		private bool _isDestroyed = false;

		public override void Destroy()
		{
			if (_isDestroyed) return;
			if (SNO == ActorSno._p6_necro_corpse_flesh)
				if (World != null)
					foreach (var plr in World.Game.Players.Values)
						if (plr.SkillSet.HasPassive(208594) && DiIiS_NA.Core.Helpers.Math.RandomHelper.Next(0,100) > 45)
							World.SpawnHealthGlobe(this, plr, Position);

			if (_questRange != null)
				if (World == null)
					Logger.Debug("World is null? {0}", GetType());
				else if (World.Game == null)
					Logger.Debug("Game is null? {0}", GetType());
				else if (World.Game.QuestManager != null)
					World.Game.QuestManager.OnQuestProgress -= QuestProgress;

			base.Destroy();
		}

		#region enter-world, change-world, teleport helpers

		public virtual void EnterWorld(Vector3D position)
		{

			if (World != null && this is not Projectile)
			{
				int count = World.GetActorsBySNO(SNO).Count;
				if (count > 0)
					NumberInWorld = count;
            }

            if (Spawned)
				return;

			Position = position;
			CheckPointPosition = position;
			CurrentDestination = position;

			if (World != null)
			{
				World.Enter(this);
				GameSystem.PilotTrace.OnWorld(this, null, World);
				if ((this is Monster && AdjustPosition) || this is Item)
					if (!World.CheckLocationForFlag(position, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk))
						Unstuck();
			}
		}

		public virtual void BeforeChangeWorld() {}

		public virtual void AfterChangeWorld() {}

		public void ChangeWorld(World world, Vector3D position)
		{
			if (World == world)
				return;

			var prevWorld = World;
			BeforeChangeWorld();

			World?.Leave(this);

			Movement.MovementEvents.Note(this, Position, position, Movement.MoveCause.World);
			World = world;
			Position = position;

			if (world.IsPvP)
			{
				Attributes[GameAttributes.Team_Override] = 10;
			}
			else
			{
				Attributes[GameAttributes.Team_Override] = -1;
			}

			World?.Enter(this);

			CheckPointPosition = position;
			if (this is Player)
				world.BroadcastIfRevealed(ACDWorldPositionMessage, this);
			AfterChangeWorld();
			GameSystem.PilotTrace.OnWorld(this, prevWorld, world);

			if (this is Player plr)
			{
				var companionSlot = 0;
				Vector3D CompanionSpot() => Movement.MovementHelpers.Beside(world, position, angleOffset: companionSlot++ * 2.1f);

				Hireling hireling = plr.ActiveHireling;
				if (hireling != null)
				{
					hireling.Brain.DeActivate();
					hireling.ChangeWorld(world, CompanionSpot());
					hireling.Brain.Activate();
					plr.ActiveHireling = hireling;
				}
				Hireling questHireling = plr.QuestHireling;
				if (questHireling != null)
				{
					questHireling.Brain.DeActivate();
					questHireling.ChangeWorld(world, CompanionSpot());
					questHireling.Brain.Activate();
					plr.QuestHireling = questHireling;
				}
				foreach (var fol in plr.Followers.Keys.ToList())
				{
					var minion = prevWorld.GetActorByGlobalId(fol);
					if (minion is Minion m)
					{
						m.Brain.DeActivate();
						plr.Followers.Remove(fol);
						minion.ChangeWorld(world, m.QuestFollower ? CompanionSpot() : position);
						plr.Followers.Add(minion.GlobalID, minion.SNO);
						m.Brain.Activate();
					}
				}

			}
		}

		public void ChangeWorld(World world, StartingPoint startingPoint)
		{
			if (startingPoint != null)
			{
				RotationAxis = startingPoint.RotationAxis;
				RotationW = startingPoint.RotationW;

				ChangeWorld(world, startingPoint.Position);
			}
		}

		// Moves the actor a short way inside its world, for a pull or a push. Teleport would re-reveal the whole
		// world to a player (its own actor destroyed and created again): two Vortex pulls in a row crashed the 2.8 client.
		public void Snap(Vector3D position)
		{
			if (this is not Player) { Teleport(position); return; }
			Position = position;
			World.BroadcastIfRevealed(plr => new ACDTranslateSyncMessage { ActorId = DynamicID(plr), Position = Position, Snap = true }, this);
		}

		public void Teleport(Vector3D position, Movement.MoveCause cause = Movement.MoveCause.Teleport)
		{
			var from = Position;
			Movement.MovementEvents.Note(this, from, position, cause);
			Position = position;
			CurrentDestination = position;
			if (this is Player player)
			{
				// The client is about to create the hero again, and what was attached to the old one goes with it (#439).
				World.PowerManager.InterruptChannels(player);
				player.BetweenWorlds = true;
				player.InGameClient.SendMessage(new ACDTranslateSyncMessage()
				{
					ActorId = DynamicID(this as Player),
					Position = Position
				});
			}
			else
			{
				World.BroadcastIfRevealed(plr => new ACDTranslateSyncMessage()
				{
					ActorId = DynamicID(plr),
					Position = Position

				}, this);
			}

			OnTeleport();
			World.BroadcastIfRevealed(ACDWorldPositionMessage, this);
			if (this is Player plr)
			{
				var companionSlot = 0;
				void MoveCompanionOnTeleport(Actor companion)
				{
					var slot = companionSlot++;
					if (from == null || PowerMath.Distance2D(from, position) > 25f ||
						!Movement.MovementHelpers.IsWalkableLine(World, companion.Position, position))
					{
						var spot = Movement.MovementHelpers.Beside(World, position, angleOffset: slot * 2.1f);
						Movement.MovementEvents.Note(companion, companion.Position, spot, Movement.MoveCause.WithHero);
						foreach (var other in World.Players.Values) companion.Unreveal(other);
						companion.Position = spot;
						companion.CurrentDestination = spot;
						companion.RefreshRevealState();
					}
				}

				var hireling = plr.ActiveHireling;
				if (hireling != null)
				{
					hireling.Brain.DeActivate();
					MoveCompanionOnTeleport(hireling);
					hireling.Brain.Activate();
				}
				var questHireling = plr.QuestHireling;
				if (questHireling != null)
				{
					questHireling.Brain.DeActivate();
					MoveCompanionOnTeleport(questHireling);
					questHireling.Brain.Activate();
				}
				foreach (var fol in plr.Followers)
				{
					if (World.GetActorByGlobalId(fol.Key) is Minion minion)
					{
						minion.Brain.DeActivate();
						if (minion.QuestFollower)
							MoveCompanionOnTeleport(minion);
						else
						{
							Movement.MovementEvents.Note(minion, minion.Position, position, Movement.MoveCause.WithHero);
							minion.Position = position;
							minion.CurrentDestination = position;
						}
						minion.Brain.Activate();
					}
				}

				plr.RevealActorsToPlayer();
				plr.ReRevealPlayersToPlayer();
				Attributes[GameAttributes.Looping_Animation_Start_Time] = -1;
				Attributes[GameAttributes.Looping_Animation_End_Time] = -1;
				Attributes.BroadcastChangedIfRevealed();
				plr.Inventory.RefreshInventoryToClient();
			}
		}

		#endregion

		#region Movement/Translation

		public float FacingAngle => 2f * (float)Math.Atan2(RotationAxis.Z, RotationW);

		public void TranslateFacing(Vector3D target, bool immediately = false) =>
			TranslateFacing(Movement.MovementHelpers.GetFacingAngle(this, target), immediately);

		public void TranslateFacing(float facingAngle, bool immediately = false)
		{
			SetFacingRotation(facingAngle);

			if (World == null) return;
			if (!Spawner)
				World.BroadcastIfRevealed(plr => new ACDTranslateFacingMessage
				{
					ActorId = DynamicID(plr),
					Angle = facingAngle,
					TurnImmediately = immediately
				}, this);
		}

		public void Unstuck()
		{
			if (World == null) return;
			for (int i = 1; i <= 8; i++)
			{
				int radius = (int)Math.Pow(2, i);
				for (int a = 0; a < 8; a++)
				{
					float angle = (float)(0.125f * a * (Math.PI * 2));
					Vector3D correctPosition = Position + new Vector3D((float)Math.Cos(angle) * radius, (float)Math.Sin(angle) * radius, 0);
					if (World.CheckLocationForFlag(correctPosition, DiIiS_NA.Core.MPQ.FileFormats.Scene.NavCellFlags.AllowWalk))
					{
						Position = correctPosition;
						World.BroadcastIfRevealed(ACDWorldPositionMessage, this);
						return;
					}
				}
			}
		}

		#endregion

		#region Effects

		public void PlayEffectGroup(int effectGroupSNO)
		{
			#if DEBUG
			if (DiIiS_NA.Core.MPQ.Data.DictSNOEffectGroup.ContainsValue(effectGroupSNO))
			{
				var effectGroupKey = DiIiS_NA.Core.MPQ.Data.DictSNOEffectGroup.FirstOrDefault(x => x.Value == effectGroupSNO).Key;
				Logger.MethodTrace($"{effectGroupSNO} on {GetType().Name}. Type: $[green]${effectGroupKey}$[/]$");
			}
			else
			{
				Logger.MethodTrace($"{effectGroupSNO} on {GetType().Name}. Type: $[red]$Unknown$[/]$");
			}
			#endif
			PlayEffect(Effect.PlayEffectGroup, effectGroupSNO);
		}

		public void PlayEffectGroup(int effectGroupSNO, Actor target)
		{
			if (target == null || World == null) return;

			World.BroadcastIfRevealed(plr => new EffectGroupACDToACDMessage
			{
				ActorID = DynamicID(plr),
				TargetID = target.DynamicID(plr),
				EffectSNOId = effectGroupSNO
			}, this);
		}

		public void PlayHitEffect(int hitEffect, Actor hitDealer)
		{
			if (hitDealer.World == null || World == null) return;

			World.BroadcastIfRevealed(plr => new PlayHitEffectMessage
			{
				ActorID = DynamicID(plr),
				HitDealer = hitDealer.IsRevealedToPlayer(plr) ? hitDealer.DynamicID(plr) : DynamicID(plr),
				DamageType = hitEffect,
				CriticalDamage = false
			}, this);
		}

		public void PlayEffect(Effect effect, int? param = null, bool broadcast = true)
		{
			if (World == null) return;

			if (broadcast)
				World.BroadcastIfRevealed(plr => new PlayEffectMessage
				{
					ActorId = DynamicID(plr),
					Effect = effect,
					OptionalParameter = param,
					PlayerId = (this as Player)?.PlayerIndex
				}, this);
			else
			{
				(this as Player)?.InGameClient.SendMessage(new PlayEffectMessage
				{
					ActorId = DynamicID(this as Player),
					Effect = effect,
					OptionalParameter = param,
					PlayerId = (this as Player)?.PlayerIndex
				});
			}
		}

		public void AddRopeEffect(int ropeSNO, Actor target)
		{
			if (target?.World == null || World == null) return;

			World.BroadcastIfRevealed(plr => new RopeEffectMessageACDToACD
			{
				RopeSNO = ropeSNO,
				StartSourceActorId = (int)DynamicID(plr),
				Field2 = 4,
				DestinationActorId = (int)(target.IsRevealedToPlayer(plr) ? target.DynamicID(plr) : DynamicID(plr)),
				Field4 = 5,
				Field5 = true
			}, this);
		}

		public void SendRopeEffect(Player player, int ropeSNO, Actor target, int sourceHardpoint = 4, int targetHardpoint = 5)
		{
			if (player == null || target?.World == null || World == null) return;
			if (!IsRevealedToPlayer(player) || !target.IsRevealedToPlayer(player)) return;

			player.InGameClient.SendMessage(new RopeEffectMessageACDToACD
			{
				RopeSNO = ropeSNO,
				StartSourceActorId = (int)DynamicID(player),
				Field2 = sourceHardpoint,
				DestinationActorId = (int)target.DynamicID(player),
				Field4 = targetHardpoint,
				Field5 = true
			});
		}

		public void AddRopeEffect(int ropeSNO, Vector3D target)
		{
			World?.BroadcastIfRevealed(plr => new RopeEffectMessageACDToPlace
			{
				RopeSNO = ropeSNO,
				StartSourceActorId = (int)DynamicID(plr),
				Field2 = 4,
				EndPosition = new WorldPlace { Position = target, WorldID = World.GlobalID },
				Field4 = true
			}, this);
		}

		public void AddComplexEffect(int effectGroupSNO, Actor target)
		{
			// The client keeps a slot for an effect that does not exist until it leaves the world, and draws no more beams once they run out (#218).
			if (effectGroupSNO <= 0 || target?.World == null || World == null) return;

			World.BroadcastIfRevealed(plr => new ComplexEffectAddMessage
			{
				EffectId = World.LastCEId++,
				Type = 1,
				EffectSNO = effectGroupSNO,
				SourceActorId = (int)DynamicID(plr),
				TargetActorId = (int)(target.IsRevealedToPlayer(plr) ? target.DynamicID(plr) : DynamicID(plr)),
				Param1 = 0,
				Param2 = 0,
				IgroneOwnerAlpha = true
			}, target);
		}

		// PlayAnimationMessage.Duration: the client stores no end for -2 (0x140777ec0), so the actor never goes back to its
		// idle and a one-shot animation stands still on its last frame (#368).
		public const int UntilReplaced = -2;

		private const int NoIdleTag = -1;
		private int _idleTag = NoIdleTag;
		private AnimationSno _idlePose = AnimationSno._NONE;

		protected bool HasScriptedIdle => _idleTag != NoIdleTag || _idlePose != AnimationSno._NONE;

		// The client keeps an actor's idle as a tag of its anim set (0x140776990) and finds nothing to play for an SNO.
		public void SetIdleAnimation(AnimationSno animationSNO)
		{
			if (World == null || animationSNO == AnimationSno._NONE) return;
			var tagged = AnimationSet?.Animations.FirstOrDefault(entry => entry.Value == animationSNO) ?? default;
			_idleTag = tagged.Value == animationSNO ? tagged.Key : NoIdleTag;
			_idlePose = _idleTag == NoIdleTag ? animationSNO : AnimationSno._NONE;
			ShowIdle();
		}

		public void SetIdleAnimation(TagKeyInt tag)
		{
			if (World == null) return;
			_idleTag = tag.ID;
			_idlePose = AnimationSno._NONE;
			ShowIdle();
		}

		private void ShowIdle()
		{
			var (tag, pose) = (_idleTag, _idlePose);
			World.BroadcastIfRevealed(plr => IdleMessage(plr, tag, pose), this);
		}

		// Back to the idle of the actor's anim set.
		public void ResetIdleAnimation()
		{
			if (World == null || !HasScriptedIdle) return;
			_idleTag = UsualIdleTag;
			_idlePose = AnimationSno._NONE;
			ShowIdle();
			_idleTag = NoIdleTag;
		}

		private int UsualIdleTag => this is Living && AnimationSet?.TagExists(AnimationTags.Idle) == true ? AnimationSetKeys.Idle.ID : AnimationSetKeys.IdleDefault.ID;

		private bool HasTalkIdle => !HasScriptedIdle && AnimationSet?.Animations.ContainsKey(AnimationSetKeys.Talk.ID) == true;

		protected virtual bool IsBusy => IsWalkingScripted;

		protected virtual int GestureReason => 5;

		/// <summary>
		/// Moves the actor's hands as it says a line. The 2.8.0 client does nothing with a line's AnimationTag of its own. Retail:
		/// the animation the line names, else the first take of the talk animation as the actor begins to speak, and the talk
		/// animation for an idle, whose takes the client picks (#366). One player sees it, as each hears a conversation of
		/// their own.
		/// </summary>
		public void GestureTo(Player player, int lineTag, bool beginsToSpeak)
		{
			if (World == null || Dead || !IsRevealedToPlayer(player)) return;
			if (beginsToSpeak && HasTalkIdle)
				player.InGameClient.SendMessage(IdleMessage(player, AnimationSetKeys.Talk.ID, AnimationSno._NONE));
			if (lineTag == -1 && beginsToSpeak && HasTalkIdle) lineTag = AnimationSetKeys.Talk.ID;
			if (IsBusy || AnimationSet == null || !AnimationSet.Animations.TryGetValue(lineTag, out var gesture) || gesture == AnimationSno._NONE) return;
			player.InGameClient.SendMessage(new PlayAnimationMessage
			{
				ActorID = DynamicID(player),
				AnimReason = GestureReason,
				tAnim = new[] { new PlayAnimationMessageSpec { Duration = DiIiS_NA.Core.MPQ.FileFormats.Anim.TicksOf(gesture), AnimationSNO = (int)gesture, Speed = 1f } }
			});
		}

		public void StopGesturingTo(Player player)
		{
			if (World == null || Dead || !HasTalkIdle || !IsRevealedToPlayer(player)) return;
			player.InGameClient.SendMessage(IdleMessage(player, UsualIdleTag, AnimationSno._NONE));
		}

		// An idle the actor's anim set does not hold can only be played, and kept.
		private GameMessage IdleMessage(Player plr, int tag, AnimationSno pose) => tag != NoIdleTag
			? new SetIdleAnimationMessage { ActorID = DynamicID(plr), AnimationSNO = tag }
			: new PlayAnimationMessage
			{
				ActorID = DynamicID(plr),
				AnimReason = 3,
				tAnim = new[] { new PlayAnimationMessageSpec { Duration = UntilReplaced, AnimationSNO = (int)pose, Speed = 1f } }
			};

		// One pass of an animation. Its frame rate is in frames a tick.
		public static int AnimationTicks(AnimationSno animation, float speed = 1f, int permutation = 0)
		{
			if (OneShot(animation) is not { } anim) return UntilReplaced;
			var pass = anim.Permutations[Math.Clamp(permutation, 0, anim.Permutations.Count - 1)];
			return pass.FrameRate > 0f && speed > 0f ? Math.Max(1, (int)Math.Ceiling((pass.KeyframePosCount - 1) / pass.FrameRate / speed)) : UntilReplaced;
		}

		private static DiIiS_NA.Core.MPQ.FileFormats.Anim OneShot(AnimationSno animation) =>
			MPQStorage.Data.Assets[SNOGroup.Anim].TryGetValue((int)animation, out var asset) &&
			asset.Data is DiIiS_NA.Core.MPQ.FileFormats.Anim { PlaybackMode: 0, Permutations.Count: > 0 } anim ? anim : null;

		private const int DeathReason = 11;

		public void PlayAnimationAsSpawn(AnimationSno animationSNO)
		{
			if (this is Monster)
			{
				var length = AnimationTicks(animationSNO);
				World.BroadcastIfRevealed(plr => new PlayAnimationMessage
					{
						ActorID = DynamicID(plr),
						AnimReason = 9,
						UnitAniimStartTime = 0,
						tAnim = new PlayAnimationMessageSpec[]
						{
							new PlayAnimationMessageSpec
							{
								Duration = length,
								AnimationSNO = (int)animationSNO,
								PermutationIndex = 0x0,
								AnimationTag = 0,
								Speed = 1.0f,
							}
						}
					},
					this);
			}
		}

		public void PlayAnimation(int animationType, AnimationSno animationSNO, float speed = 1.0f, int? ticksToPlay = null, int type2 = 0, int permutation = 0)
		{
			if (animationSNO == AnimationSno._NONE)
			{
				Logger.Warn($"PlayAnimation: {(int)animationSNO} is not a valid animation");
				return;
			}
			if (this.World == null) return;

			// Bodies and gizmos keep the last frame: a corpse stays down and a lever stays pulled.
			var length = this is Living && animationType != DeathReason ? AnimationTicks(animationSNO, speed, permutation) : UntilReplaced;
			World.BroadcastIfRevealed(plr => new PlayAnimationMessage
			{
				ActorID = DynamicID(plr),
				AnimReason = animationType,
				UnitAniimStartTime = type2,
				tAnim = new PlayAnimationMessageSpec[]
				{
					new()
					{
						Duration = ticksToPlay ?? length,
						AnimationSNO = (int)animationSNO,
						PermutationIndex = permutation,
						AnimationTag = 0,
						Speed = speed,
					}
				}
			}, this);
		}

		public void PlayActionAnimation(AnimationSno animationSNO, float speed = 1.0f, int? ticksToPlay = null)
		{
			PlayAnimation(3, animationSNO, speed, ticksToPlay);
		}

		public virtual void NotifyConversation(int status)
		{
			Attributes[GameAttributes.Conversation_Icon, 0] = status + 1;

			Attributes.BroadcastChangedIfRevealed();
		}

		public void AddPercentHP(int percentage, bool GuidingLight = false)
		{
			float quantity = percentage * Attributes[GameAttributes.Hitpoints_Max_Total] / 100;
			AddHP(quantity, GuidingLight);
		}

		public virtual void AddHP(float quantity, bool guidingLight = false)
		{
			if (quantity > 0)
			{
				if (Attributes[GameAttributes.Hitpoints_Cur] < Attributes[GameAttributes.Hitpoints_Max_Total])
				{
					Attributes[GameAttributes.Hitpoints_Cur] = Math.Min(
						Attributes[GameAttributes.Hitpoints_Cur] + quantity,
						Attributes[GameAttributes.Hitpoints_Max_Total]);

					Attributes.BroadcastChangedIfRevealed();
				}
			}
			else
			{
				Attributes[GameAttributes.Hitpoints_Cur] = Math.Max(
					Attributes[GameAttributes.Hitpoints_Cur] + quantity,
					0);

				Attributes.BroadcastChangedIfRevealed();
			}

		}
		#endregion

		#region reveal & unreveal handling

		private bool? _scriptVisibility;

		public void SetScriptVisibility(bool? visibility)
		{
			_scriptVisibility = visibility;
			UpdateQuestRangeVisibility();
		}

		public void UpdateQuestRangeVisibility()
		{
			bool wasVisible = Visible;
			bool hasQuestRange = _questRange != null;
			bool inRange = hasQuestRange && World != null && World.Game.QuestManager.IsInQuestRange(_questRange);
			bool advPersistent = hasQuestRange && World != null && StaysInAdventureMode;
			Visible = GameServer.GSSystem.StateMachines.QuestVisibilityEvaluator.IsVisible(
				World != null, Hidden, _scriptVisibility, hasQuestRange, inRange, advPersistent);

			if (Visible != wasVisible || Hidden) RefreshRevealState();
		}

		private bool StaysInAdventureMode => World.Game.CurrentAct == 3000 && this is not Monster && World.Game.QuestManager.IsOpenInAdventureMode(_questRange);

		public void RefreshRevealState()
		{
			if (World == null || Position == null || World.GetActorByGlobalId(GlobalID) != this) return;

			bool shown = Visible && !Hidden;
			foreach (var player in World.Players.Values)
			{
				if (player == this) continue;
				if (!shown) Unreveal(player);
				else if (!IsRevealedToPlayer(player) && player.IsInRevealRange(this)) Reveal(player);
			}
		}

		public virtual void SetUsable(bool activated)
		{
			Attributes[GameAttributes.Team_Override] = activated ? -1 : 2;
			Attributes[GameAttributes.Untargetable] = !activated;
			Attributes[GameAttributes.NPC_Is_Operatable] = activated;
			Attributes[GameAttributes.Operatable] = activated;
			Attributes[GameAttributes.Operatable_Story_Gizmo] = activated;
			Attributes[GameAttributes.Disabled] = !activated;
			Attributes[GameAttributes.Immunity] = !activated;
			Attributes.BroadcastChangedIfRevealed();
		}

		public void HideFromPlayers()
		{
			Hidden = true;
			SetVisible(false);
		}

		// Leaves the scene as an actor does who goes through a door or a portal. The client fades the body of an actor marked
		// Deleted_On_Server over Scripted_Fade_Time ticks (0x1403ab440, 0x1403bbde0); any other vanishes at once (#368).
		public void FadeAway()
		{
			if (World == null) return;
			Attributes[GameAttributes.Deleted_On_Server] = true;
			Attributes[GameAttributes.Scripted_Fade_Time] = 60;
			Attributes.BroadcastChangedIfRevealed();
			HideFromPlayers();
			Attributes[GameAttributes.Deleted_On_Server] = false;
			Attributes[GameAttributes.Scripted_Fade_Time] = 0;
		}

		public void SetVisible(bool visibility)
		{
			Visible = visibility;
			RefreshRevealState();
		}

		public bool IsRevealedToPlayer(Player player)
		{
			return player.RevealedObjects.ContainsKey(GlobalID);
		}

		public virtual ACDEnterKnownMessage ACDEnterKnown(Player plr)
		{
			return new ACDEnterKnownMessage
			{
				ActorID = DynamicID(plr),
				ActorSNOId = (int)SNO,
				Flags = Field2,
				LocationType = HasWorldLocation ? 0 : 1,
				WorldLocation = HasWorldLocation ? WorldLocationMessage() : null,
				InventoryLocation = HasWorldLocation ? null : InventoryLocationMessage(plr),
				GBHandle = GBHandle,
				snoGroup = Field7,
				snoHandle = (int)NameSNO,
				Quality = Quality,
				LookLinkIndex = Field10,
				snoAmbientOcclusionOverrideTex = null,
				MarkerSetSNO = null,
				MarkerSetIndex = null,
				EnterKnownLookOverrides = null
			};
		}

		public static bool IsHiddenRiftNpc(World world, Actor actor)
		{
			if (world?.Game == null || actor == null) return false;
			bool inRift = world.SNO == world.Game.WorldOfPortalNephalem || world.SNO == world.Game.WorldOfPortalNephalemSec;
			// Followers are InteractiveNPCs too.
			if (!inRift || actor is Hireling || actor.SNO == ActorSno._p1_lr_tieredrift_nephalem) return false;
			return actor is InteractiveNPC or Implementations.Vendor or Implementations.Healer or Implementations.Ghost
				|| actor.SNO is ActorSno._pt_mystic_novendor_nonglobalfollower or ActorSno._pt_mystic_novendor or ActorSno._pt_mystic;
		}

		protected override bool OnReveal(Player player)
		{
			lock (player.RevealSync)
			{
				if (Hidden || Dead || !Visible || World == null) return false;

				// Keep stray campaign/town NPCs out of Nephalem, Greater, and Challenge Rifts (keep Urshi inside GRs).
				if (IsHiddenRiftNpc(World, this))
					return false;
				if (SNO.IsUberWorldActor() && !World.SNO.IsUberWorld()) return false;
				if (SNO.IsAdventureModeActor() && World.Game.CurrentAct != 3000) return false;

				if (player.RevealedObjects.ContainsKey(GlobalID)) return false;

				if (player.World == null) return false;

				if (SNO == ActorSno._zombieskinny_custom_a && World.SNO == WorldSno.trout_town && CurrentScene.SceneSNO.Id == 33348 && Position.X < 2896) return false;

				if (!(this is Item) && player.World.GlobalID != World.GlobalID) return false;

				if (!(this is Item) && GetScenesInRange().Count > 0 && !GetScenesInRange().OrderBy(scene => PowerMath.Distance2D(scene.Position, Position)).First().IsRevealedToPlayer(player)) return false;

				uint objId = player.NewDynamicID(GlobalID, this is Player thisPlayer && (!thisPlayer.IsInPvPWorld || this == player) ? thisPlayer.PlayerIndex : -1);

				player.RevealedObjects.TryAdd(GlobalID, objId);

				var gbIdBank = new int[AffixList.Count];
				int i = 0;
				foreach (var affix in AffixList)
				{
					gbIdBank[i] = affix.AffixGbid;
					i++;
				}
				var msg = ACDEnterKnown(player);

				if (this is Player)
				{
					msg.Flags = this == player ? 0x09 : 0x01;
				}

				// The client gives an actor something to carry items with only for this bit (FUN_140769930); without it, it
				// drops every VisualInventoryMessage. A Minion is sent without, so Leah lost her bow by following (#307).
				if (CarriesBow) msg.Flags |= 0x1;

				player.InGameClient.SendMessage(msg);

				if (this is not Projectile && this is not Item)
				{
					player.InGameClient.SendMessage(new ACDCollFlagsMessage
					{
						ActorID = objId,
						CollFlags = CollFlags
					});
				}

				// On self-reveal, the 2.8.0 client runs HUD setup (FUN_140347330) during PlayerActorSetInitialMessage
				// and enqueues the "You have reached Paragon Level N" banner if Paragon_Bonus_Points_Available (1315)
				// is already > 0 on the ACD. Player.OnReveal sends it right after PlayerActorSetInitialMessage (#285).
				Attributes.SendMessage(player.InGameClient,
					this == player ? GameAttributes.Paragon_Bonus_Points_Available.Id : null);

				if (this is Monster)
				{
					Attributes[GameAttributes.Hitpoints_Cur] += 0.001f;
					Attributes.BroadcastChangedIfRevealed();
				}

				player.InGameClient.SendMessage(new PrefetchMessage
				{
					Name = ActorSNO
				});

				// The client puts an actor on its minimap list only on this message (FUN_14035d3c0): without it a quest
				// monster has no red dot, whatever its attributes (#223).
				if (this is Player or NPC or Monster || Attributes[GameAttributes.Quest_Monster])
					player.InGameClient.SendMessage(new ACDCreateActorMessage(objId));

				TrickleMessage trickle = new TrickleMessage()
				{
					ActorId = DynamicID(player),
					ActorSNO = (int)SNO,
					WorldLocation = new WorldPlace()
					{
						WorldID = World.GlobalID,
						Position = Position
					},
					HealthPercent = 1f,

				};

				if (this is Player playerTrickle)
				{
					trickle.PlayerIndex = playerTrickle.PlayerIndex;
					trickle.gbidPortraitFrame = playerTrickle.Toon.Cosmetic4;
				}

				player.InGameClient.SendMessage(trickle);

				player.InGameClient.SendMessage(new ACDGroupMessage
				{
					ActorID = objId,
					Group1Hash = 0,
					Group2Hash = 0,
				});

				#region Special cases

				switch (World.SNO)
				{
					case WorldSno.trout_town:
					{
						if (Tags != null)
							if (Tags.ContainsKey(MarkerKeys.Group1Hash))
								if (Tags[MarkerKeys.Group1Hash] == -1248096796)
									PlayActionAnimation(AnimationSno.zombie_male_skinny_eating);
						break;
					}
					case WorldSno.trout_tristram_inn when SNO == ActorSno._omninpc_tristram_male_a:
						PlayActionAnimation(AnimationSno.omninpc_male_hth_injured);
						break;
				}

				if (CarriesBow)
				{
					// The 2.8.0 client creates an actor some frames after this and then takes its items off (FUN_1404a6b60),
					// so the bow is named again once she stands there; naming a drawn item twice changes nothing.
					SendBow(player, objId);
					foreach (var delay in new[] { 0.25f, 1f, 3f })
						player.AddTimedAction(delay, _ => SendBow(player, objId));
				}

				#endregion

				if (HasScriptedIdle) player.InGameClient.SendMessage(IdleMessage(player, _idleTag, _idlePose));

				Revealed?.Invoke(player);

				return true;
			}
		}

		internal event Action<Player> Revealed;

		protected virtual bool CarriesBow => SNO is ActorSno._leah or ActorSno._leah_adriacellar or ActorSno._leahrefugeecamp
			or ActorSno._leahsewer or ActorSno._leah_in_wortham or ActorSno._leah_in_caldeum_uprising or ActorSno._leah_event47;

		private void SendBow(Player player, uint objId)
		{
			if (!player.RevealedObjects.TryGetValue(GlobalID, out var known) || known != objId) return;
			player.InGameClient.SendMessage(new MessageSystem.Message.Definitions.Inventory.VisualInventoryMessage
			{
				ActorID = objId,
				EquipmentList = new VisualEquipment
				{
					Equipment = Enumerable.Range(0, 8).Select(slot => new VisualItem
					{
						GbId = slot == 4 ? StringHashHelper.HashItemName("Bow_001") : -1,
						EffectLevel = -1
					}).ToArray()
				}
			});
		}

		protected override bool OnUnreveal(Player player)
		{
			lock (player.RevealSync)
			{
				if (!player.RevealedObjects.ContainsKey(GlobalID)) return false;
				if (!(this is Item) && player.World.GlobalID != World.GlobalID) return false;

				var gbidbank = new int[AffixList.Count];
				int i = 0;
				foreach(var affix in AffixList)
                {
					gbidbank[i] = affix.AffixGbid;
					i++;
                }
				// ACDEnterKnown already creates a player ACD's inventory (FUN_14073a1d0 -> FUN_140769930) and
				// ACDDestroyActorMessage frees it (FUN_140736b30); InventoryCreateMessage here double-initialises it (#403).
				if (this is Minion)
				{
					uint DynID = 0;
					player.RevealedObjects.TryGetValue(GlobalID, out DynID);
					if (DynID != 0)
					{
						player.InGameClient.SendMessage(new MessageSystem.Message.Definitions.Pet.PetDetachMessage()
						{
							PetId = DynID,
						});
					}
				}
				player.InGameClient.SendMessage(new ACDDestroyActorMessage(DynamicID(player)));

				player.RevealedObjects.TryRemove(GlobalID, out _);

				return true;
			}
		}

		#endregion

		#region proximity-based query helpers

		#region circurlar region queries

		public List<Player> GetPlayersInRange(float? radius = null)
		{
			radius ??= DefaultQueryProximityRadius;
			return GetObjectsInRange<Player>(radius);
		}

		public List<Item> GetItemsInRange(float? radius = null)
		{
			radius ??= DefaultQueryProximityRadius;
			return GetObjectsInRange<Item>(radius);
		}

		public List<Monster> GetMonstersInRange(float? radius = null)
		{
			radius ??= DefaultQueryProximityRadius;
			return GetObjectsInRange<Monster>(radius);
		}

		public List<Actor> GetActorsInRange(float? radius = null)
		{
			radius ??= DefaultQueryProximityRadius;
			if (World == null || Position == null) return new List<Actor>();

			return GetObjectsInRange<Actor>(radius);
		}

		public List<Actor> GetActorsInRange(Vector3D TPosition, float? radius = null)
		{
			radius ??= DefaultQueryProximityRadius;
			return GetObjectsInRange<Actor>(TPosition, radius);
		}

		public List<T> GetObjectsInRange<T>(Vector3D TPosition, float? radius = null) where T : WorldObject
		{
			var proximityCircle = new Circle(TPosition.X, TPosition.Y, radius ?? DefaultQueryProximityRadius);
			return World.QuadTree.Query<T>(proximityCircle);
		}

		public List<T> GetActorsInRange<T>(float? radius = null) where T : Actor
		{
			radius ??= DefaultQueryProximityRadius;
			return GetObjectsInRange<T>(radius);
		}

		public List<Scene> GetScenesInRange(float? radius = null)
		{
			radius ??= DefaultQueryProximityRadius;
			return GetObjectsInRange<Scene>(radius);
		}

		public List<WorldObject> GetObjectsInRange(float? radius = null)
		{
			radius ??= DefaultQueryProximityRadius;
			return GetObjectsInRange<WorldObject>(radius);
		}

		public List<T> GetObjectsInRange<T>(float? radius = null, bool includeHierarchy = false) where T : WorldObject
		{
			if (World == null || Position == null) return new List<T>();
			radius ??= DefaultQueryProximityRadius;
			var proximityCircle = new Circle(Position.X, Position.Y, radius.Value);
			return World.QuadTree.Query<T>(proximityCircle, includeHierarchy);
		}

		#endregion

		#region rectangluar region queries
		public List<Player> GetPlayersInRegion(int lenght = DefaultQueryProximityLenght) => GetObjectsInRegion<Player>(lenght);
		public List<Item> GetItemsInRegion(int lenght = DefaultQueryProximityLenght) => GetObjectsInRegion<Item>(lenght);
		public List<Monster> GetMonstersInRegion(int lenght = DefaultQueryProximityLenght) => GetObjectsInRegion<Monster>(lenght);
		public List<Actor> GetActorsInRegion(int lenght = DefaultQueryProximityLenght) => GetObjectsInRegion<Actor>(lenght);
		public List<T> GetActorsInRegion<T>(int lenght = DefaultQueryProximityLenght) where T : Actor => GetObjectsInRegion<T>(lenght);
		public List<Scene> GetScenesInRegion(int lenght = DefaultQueryProximityLenght) => GetObjectsInRegion<Scene>(lenght);
		public List<WorldObject> GetObjectsInRegion(int lenght = DefaultQueryProximityLenght) => GetObjectsInRegion<WorldObject>(lenght);

		public List<T> GetObjectsInRegion<T>(int lenght = DefaultQueryProximityLenght) where T : WorldObject
		{
			var proximityRectangle = new RectangleF(Position.X - lenght / 2, Position.Y - lenght / 2, lenght, lenght);
			return World.QuadTree.Query<T>(proximityRectangle);
		}

		#endregion

		#endregion

		#region events

		public virtual void OnEnter(World world)
		{

		}

		public virtual void OnLeave(World world)
		{

		}

		public void OnActorMove(Actor actor, Vector3D prevPosition)
		{
		}

		public virtual void OnTargeted(Player player, TargetMessage message)
		{

		}

		public virtual void OnTeleport()
		{

		}

		public virtual void OnPlayerApproaching(Player player)
		{
			if (_snoTriggeredConversation <= 0 && _snoTriggeredConversationList <= 0) return;
			TryTriggerConversation(player);
		}

		private void TryTriggerConversation(Player player)
		{
			if (player?.World == null || World == null || Position == null || player.Position == null || Hidden) return;
			if (Tags != null && Tags.ContainsKey(MarkerKeys.StoryModeOnly) && Tags[MarkerKeys.StoryModeOnly] == 1 &&
			    World.Game.CurrentAct == 3000 && !World.IsPvP) return;
			if (_questRange != null && !World.Game.QuestManager.IsInQuestRange(_questRange) && (_isTriggerGizmo || !StaysInAdventureMode)) return;
			if (_questRange2 != null && !World.Game.QuestManager.IsInQuestRange(_questRange2)) return;
			if (!_isTriggerGizmo && !IsRevealedToPlayer(player)) return;

			var heroKey = player.HeroKey;
			if (!IsInTriggerVolume(player.Position))
			{
				_heroesInTrigger?.TryRemove(heroKey, out _);
				return;
			}

			var now = World.Game.TickCounter;
			if (_isOneShotTrigger)
			{
				_triggeredHeroes ??= new System.Collections.Concurrent.ConcurrentDictionary<ulong, bool>();
				if (_triggeredHeroes.ContainsKey(heroKey)) return;
			}
			else
			{
				_heroesInTrigger ??= new System.Collections.Concurrent.ConcurrentDictionary<ulong, bool>();
				_lastTriggerTickByHero ??= new System.Collections.Concurrent.ConcurrentDictionary<ulong, int>();
				if (_heroesInTrigger.ContainsKey(heroKey)) return;
				if (_lastTriggerTickByHero.TryGetValue(heroKey, out var lastTick) && now - lastTick < _triggerCooldownTicks)
				{
					_heroesInTrigger.TryAdd(heroKey, true);
					return;
				}
			}

			var convSno = _snoTriggeredConversation > 0 && (_isTriggerGizmo || !IsOnceOnly(_snoTriggeredConversation) || player.Conversations.Plays(_snoTriggeredConversation) == 0)
				? _snoTriggeredConversation : PickBanter(player);
			// The way out of the second crypt without the crown: the data names the line of the first one in both.
			if (convSno == FalseCrypt && player.Conversations.Plays(FalseCrypt) > 0) convSno = SecondFalseCrypt;
			if (convSno <= 0 || IsIdleTalk(convSno) && player.Conversations.MustWaitToBark(this)) return;
			if (!player.Conversations.StartConversation(convSno, this, requirePresentSpeakers: true, source: "trigger")) return;

			if (_isOneShotTrigger)
				_triggeredHeroes.TryAdd(heroKey, true);
			else
			{
				_heroesInTrigger.TryAdd(heroKey, true);
				_lastTriggerTickByHero[heroKey] = now;
			}
		}

		// A bark no objective waits for.
		private bool IsIdleTalk(int snoConversation) => !World.Game.QuestProgress.QuestTriggers.ContainsKey(snoConversation) &&
			Interactions.ConversationMetadata.Get(snoConversation) is { } talk && PlayerSystem.Conversation.IsBarkType(talk.ConversationType);

		private int PickBanter(Player player)
		{
			if (!MPQStorage.Data.Assets[SNOGroup.ConversationList].TryGetValue(_snoTriggeredConversationList, out var asset) ||
				asset.Data is not DiIiS_NA.Core.MPQ.FileFormats.ConversationList list) return -1;
			var state = InteractiveNPC.QuestStateOf(World.Game);
			var present = GetActorsInRange(_position, 50f).Where(actor => actor is Living && actor.Visible && !actor.Hidden && IsInTriggerVolume(actor.Position) &&
				actor.IsRevealedToPlayer(player)).Select(actor => (int)actor.SNO).ToHashSet();
			return Interactions.Banter.Pick(list.ConversationListEntries
				.Where(entry => Interactions.ConversationEligibility.IsEligible(_snoTriggeredConversationList, entry, state)).Select(entry => entry.SNOConversation),
				present, player.Conversations.Plays, _isTriggerGizmo ? -1 : (int)SNO);
		}

		private static bool IsOnceOnly(int snoConversation) => Interactions.ConversationMetadata.Get(snoConversation) is { } talk && Interactions.Banter.IsOnceOnly(talk);

		protected virtual float UntaggedTriggerRadius => _isTriggerGizmo ? (Scale > 0f ? Scale : 10f) : 15f;

		protected bool IsInTriggerVolume(Vector3D point)
		{
			float dx = point.X - _position.X;
			float dy = point.Y - _position.Y;
			float dz = point.Z - _position.Z;

			if (_isBoxTrigger)
			{
				float qz = RotationAxis?.Z ?? 0f;
				float qw = RotationW;
				float yaw = 2f * MathF.Atan2(qz, qw);
				float c = MathF.Cos(-yaw);
				float s = MathF.Sin(-yaw);
				float lx = dx * c - dy * s;
				float ly = dx * s + dy * c;
				float def = Scale > 0f ? Scale : 10f;
				float hx = _triggerBoxX > 0f ? _triggerBoxX : def;
				float hy = _triggerBoxY > 0f ? _triggerBoxY : def;
				float hz = _triggerBoxZ > 0f ? _triggerBoxZ : MathF.Max(def, 15f);
				return MathF.Abs(lx) <= hx && MathF.Abs(ly) <= hy && MathF.Abs(dz) <= hz;
			}

			float r = _triggerDistance > 0f ? _triggerDistance : UntaggedTriggerRadius;
			return dx * dx + dy * dy <= r * r && MathF.Abs(dz) <= MathF.Max(r, 15f);
		}

		#endregion

		#region cooked messages

		public virtual InventoryLocationMessageData InventoryLocationMessage(Player plr)
		{
			return new InventoryLocationMessageData { OwnerID = 0, EquipmentSlot = 0, InventoryLocation = new Vector2D() };
		}

		public virtual ACDWorldPositionMessage ACDWorldPositionMessage(Player plr)
		{
			return new ACDWorldPositionMessage { ActorID = DynamicID(plr), WorldLocation = WorldLocationMessage() };
		}

		public virtual ACDInventoryPositionMessage ACDInventoryPositionMessage(Player plr)
		{
			return new ACDInventoryPositionMessage()
			{
				ItemId = DynamicID(plr),
				InventoryLocation = InventoryLocationMessage(plr),
				LocType = 1
			};
		}

		public virtual WorldLocationMessageData WorldLocationMessage()
		{
			return new WorldLocationMessageData { Scale = Scale, Transform = Transform, WorldID = World.GlobalID };
		}

		#endregion

		#region tag-readers

		protected virtual int UntaggedConversationList => -1;

		protected virtual void ReadTags()
		{
			if (Tags == null) return;

			Scale = ActorData.TagMap.ContainsKey(ActorKeys.Scale) ? ActorData.TagMap[ActorKeys.Scale] : 1;
			Scale = Tags.ContainsKey(MarkerKeys.Scale) ? Tags[MarkerKeys.Scale] : Scale;

			if (Tags.ContainsKey(MarkerKeys.QuestRange))
			{
				int snoQuestRange = Tags[MarkerKeys.QuestRange].Id;
				if (MPQStorage.Data.Assets[SNOGroup.QuestRange].ContainsKey(snoQuestRange))
					_questRange = MPQStorage.Data.Assets[SNOGroup.QuestRange][snoQuestRange].Data as DiIiS_NA.Core.MPQ.FileFormats.QuestRange;
				else Logger.Debug("Actor {0}  GlobalID {1} is tagged with unknown QuestRange {2}", NameSNO, GlobalID, snoQuestRange);
			}

			int snoConversationList = Tags.ContainsKey(MarkerKeys.ConversationList) ? Tags[MarkerKeys.ConversationList].Id : UntaggedConversationList;
			if (snoConversationList > 0)
			{
				Logger.Debug(" (ReadTags) actor {0} GlobalID {2} has a conversation list {1}", NameSNO, snoConversationList, GlobalID);

				if (MPQStorage.Data.Assets[SNOGroup.ConversationList].ContainsKey(snoConversationList))
				{
					ConversationListSno = snoConversationList;
					ConversationList = MPQStorage.Data.Assets[SNOGroup.ConversationList][snoConversationList].Data as DiIiS_NA.Core.MPQ.FileFormats.ConversationList;
				}
				else
					Logger.Warn("Actor {0} - Conversation list {1} not found!", NameSNO, snoConversationList);
			}

			if (Tags.ContainsKey(MarkerKeys.QuestRange2))
			{
				int snoQuestRange2 = Tags[MarkerKeys.QuestRange2].Id;
				if (MPQStorage.Data.Assets[SNOGroup.QuestRange].TryGetValue(snoQuestRange2, out var qr2))
					_questRange2 = qr2.Data as DiIiS_NA.Core.MPQ.FileFormats.QuestRange;
			}

			if (Tags.ContainsKey(MarkerKeys.TriggeredConversation))
			{
				int snoConv = Tags[MarkerKeys.TriggeredConversation].Id;
				if (MPQStorage.Data.Assets[SNOGroup.Conversation].ContainsKey(snoConv))
					_snoTriggeredConversation = snoConv;
			}

			if (Tags.ContainsKey(MarkerKeys.TriggeredConversation1))
			{
				int snoConv1 = Tags[MarkerKeys.TriggeredConversation1].Id;
				if (MPQStorage.Data.Assets[SNOGroup.Conversation].ContainsKey(snoConv1) && _snoTriggeredConversation <= 0)
					_snoTriggeredConversation = snoConv1;
				else if (MPQStorage.Data.Assets[SNOGroup.ConversationList].ContainsKey(snoConv1))
					_snoTriggeredConversationList = snoConv1;
			}

			if (_snoTriggeredConversation > 0 || _snoTriggeredConversationList > 0)
			{
				var actorTags = ActorData.TagMap;
				_isTriggerGizmo = actorTags.ContainsKey(ActorKeys.GizmoGroup) && actorTags[ActorKeys.GizmoGroup] == GizmoGroup.Trigger;
				_isOneShotTrigger = new[] { actorTags, Tags }.Any(tags => tags.ContainsKey(ActorKeys.TriggerOneShot) && tags[ActorKeys.TriggerOneShot] == 1);
				if (_snoTriggeredConversation > 0 && _snoTriggeredConversationList <= 0 && IsOnceOnly(_snoTriggeredConversation))
					_isOneShotTrigger = true;
				int cooldownSec = actorTags.ContainsKey(ActorKeys.TriggerCooldown) && actorTags[ActorKeys.TriggerCooldown] > 0
					? actorTags[ActorKeys.TriggerCooldown] : 15;
				_triggerCooldownTicks = cooldownSec * 60;
				ReadTriggerVolume();
			}
		}

		// A marker's own size goes before the size its actor type has.
		protected void ReadTriggerVolume()
		{
			var actorTags = ActorData.TagMap;
			_isBoxTrigger = actorTags.ContainsKey(ActorKeys.TriggerShape) && actorTags[ActorKeys.TriggerShape] == 1;
			_triggerDistance = Size(MarkerKeys.TriggerDistance, ActorKeys.TriggerDistance);
			_triggerBoxX = Size(MarkerKeys.TriggerBoxX, ActorKeys.TriggerBoxX);
			_triggerBoxY = Size(MarkerKeys.TriggerBoxY, ActorKeys.TriggerBoxY);
			_triggerBoxZ = Size(MarkerKeys.TriggerBoxZ, ActorKeys.TriggerBoxZ);

			float Size(TagKeyFloat marker, TagKeyFloat actor) =>
				Tags.ContainsKey(marker) && Tags[marker] > 0 ? Tags[marker]
				: actorTags.ContainsKey(actor) && actorTags[actor] > 0 ? actorTags[actor] : -1f;
		}

		#endregion

		#region movement

		public void Move(Vector3D point, float facingAngle, float? speed = null)
		{
			CurrentDestination = point;
			if (point == Position) return;
			SetFacingRotation(facingAngle);

			int aniTag;
			if (AnimationSet == null)
				aniTag = -1;
			else if (speed != null)
				aniTag = Gait(speed.Value);
			else if (AnimationSet.TagExists(DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Walk) && !(this is Minion) && !(this is Hireling))
				aniTag = AnimationSet.GetAnimationTag(DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Walk);
			else if (AnimationSet.TagExists(DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Run))
				aniTag = AnimationSet.GetAnimationTag(DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Run);
			else
				aniTag = -1;
			World?.BroadcastIfRevealed(plr => new ACDTranslateNormalMessage
			{
				ActorId = DynamicID(plr),
				Position = point,
				Angle = facingAngle,
				SnapFacing = false,
				MovementSpeed = speed ?? WalkSpeed,
				MoveFlags = 0,
				AnimationTag = aniTag
			}, this);
		}

		private int Gait(float speed)
		{
			if (AnimationSet == null) return -1;
			foreach (var gait in speed >= 0.2f
				? new[] { DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Run, DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Walk }
				: new[] { DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Walk, DiIiS_NA.Core.MPQ.FileFormats.AnimationTags.Run })
				if (AnimationSet.TagExists(gait)) return AnimationSet.GetAnimationTag(gait);
			return -1;
		}

		public int MoveScripted(Vector3D dest, float facingAngle, float speed, int animationTag = -1, int maxTicksToWalk = 0)
		{
			if (speed <= 0f) speed = WalkSpeed;
			float distance = Movement.MovementHelpers.GetDistance(Position, dest);
			if (World == null || distance < 0.1f || speed <= 0f) return 0;

			if (animationTag == -1) animationTag = Gait(speed);

			SetFacingRotation(facingAngle);
			World.BroadcastIfRevealed(plr => new ACDTranslateNormalMessage
			{
				ActorId = DynamicID(plr),
				Position = dest,
				Angle = facingAngle,
				SnapFacing = false,
				MovementSpeed = speed,
				MoveFlags = 0,
				AnimationTag = animationTag,
				MaxTicksToWalk = maxTicksToWalk > 0 ? maxTicksToWalk : null
			}, this);
			CurrentDestination = dest;
			Position = dest;
			var ticks = (int)Math.Ceiling(distance / speed);
			_scriptedWalkEnd = World.Game.TickCounter + ticks;
			return ticks;
		}

		private int _scriptedWalkEnd;

		public bool IsWalkingScripted => World != null && World.Game.TickCounter < _scriptedWalkEnd;

		public int MoveScripted(Vector3D dest, float speed, int animationTag = -1, int maxTicksToWalk = 0) =>
			MoveScripted(dest, Movement.MovementHelpers.GetFacingAngle(Position, dest), speed, animationTag, maxTicksToWalk);

		public void MoveSnapped(Vector3D point, float facingAngle)
		{
			Position = point;
			SetFacingRotation(facingAngle);

			World.BroadcastIfRevealed(plr => new ACDTranslateSnappedMessage
			{
				ActorId = (int)DynamicID(plr),
				Position = point,
				Angle = facingAngle,
				Field3 = false,
				Field4 = 0x900
			}, this);
		}

		#endregion

		public override string ToString() => $"[Actor] [Type: {ActorType}] SNOId:{SNO} GlobalId: {GlobalID} Position: {Position} Name: {Name}";
	}

	public enum ActorType : int
	{
		Invalid = 0,
		Monster = 1,
		Gizmo = 2,
		ClientEffect = 3,
		ServerProp = 4,
		Environment = 5,
		Critter = 6,
		Player = 7,
		Item = 8,
		AxeSymbol = 9,
		Projectile = 10,
		CustomBrain = 11
	}
}
