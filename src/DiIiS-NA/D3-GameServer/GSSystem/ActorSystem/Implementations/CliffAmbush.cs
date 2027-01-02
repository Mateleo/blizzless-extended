using System;
using System.Linq;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.AISystem.Brains;
using DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.PowerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
	// A monster posted on a cliff above the path (#515). It stays there until a hero walks into the trigger below or someone
	// hurts it, then leaps down beside them, and its brain takes over.
	public sealed class CliffAmbush
	{
		// The markers' script of the Sundered Canyon's Lacuni; the ice caves' come from an encounter and have none.
		private const int WaitScript = 34207;

		private const int LeapIntro = 69825, LeapMiddle = 69824, LeapOut = 69826;
		// Retail's leap at 3:12:00 of the longplay: a short crouch, then 22 to 24 ticks in the air. Only the few ledges more
		// than 50 units from the hero take longer, at the speed of a leap that long.
		private const int CrouchTicks = 6, FlightTicks = 22, LandingTicks = 26;
		private const float FastestLeap = 50f / FlightTicks;
		private const float Crest = 3f;

		// A trigger calls everyone this near to it, and those who have no trigger nearer.
		private const float CallRange = 50f;
		public const float FarthestPost = 90f;

		private enum Stage { Waiting, Crouching, Leaping, Landing, Over }

		private readonly Monster _body;
		private Stage _stage;
		private bool _checked;
		private Player _prey;
		private Vector3D _placed, _landing;
		private int _until;
		private ActorMover _mover;

		private CliffAmbush(Monster body) => _body = body;

		public static CliffAmbush For(Monster body) =>
			body.SNO is ActorSno._lacunifemale_a_cliffleap or ActorSno._lacunifemale_c_cliffleap || HasScript(body.Tags, WaitScript)
				? new CliffAmbush(body) : null;

		internal static bool HasScript(TagMap tags, int script) => tags != null &&
			(tags.ContainsKey(MarkerKeys.OnActorSpawnedScript) && tags[MarkerKeys.OnActorSpawnedScript].Id == script ||
			 // The same key as QuestRange2, and a script on these markers.
			 tags.ContainsKey(MarkerKeys.QuestRange2) && tags[MarkerKeys.QuestRange2].Id == script);

		private CliffAmbushTrigger NearestTrigger() => _body.GetObjectsInRange<CliffAmbushTrigger>(FarthestPost)
			.MinBy(trigger => PowerMath.Distance2D(trigger.Position, _body.Position));

		public void Call(CliffAmbushTrigger trigger, Player hero)
		{
			if (_stage != Stage.Waiting || _prey != null) return;
			if (PowerMath.Distance2D(trigger.Position, _body.Position) <= CallRange || NearestTrigger() == trigger) _prey = hero;
		}

		// True while it is the ambush that moves the monster, and not its brain.
		public bool Update(int tick)
		{
			if (_stage == Stage.Over) return false;
			if (_body.Dead) return Finish();
			_placed ??= _body.Position;
			// Pushed or pulled off its post, or out of the air: from there on it fights like any other.
			if (!ReferenceEquals(_body.Position, _placed) && PowerMath.Distance2D(_body.Position, _placed) > 0.1f) return Finish();

			switch (_stage)
			{
				case Stage.Waiting:
					if (!_checked)
					{
						_checked = true;
						if (NearestTrigger() == null) return Finish();
					}
					_prey ??= Attacker();
					if (_prey == null || tick < _until || Held) return true;
					_until = tick + 15;
					if (_prey.World != _body.World || _prey.Dead) { _prey = null; return true; }
					_landing = LandingSpot(_prey);
					if (_landing == null) return true;
					_body.TranslateFacing(_landing, true);
					if (_body.AnimationSet != null && _body.AnimationSet.Animations.TryGetValue(LeapIntro, out var intro)) _body.PlayActionAnimation(intro);
					_stage = Stage.Crouching;
					_until = tick + CrouchTicks;
					return true;

				case Stage.Crouching:
					if (tick < _until || Held) return true;
					_mover = new ActorMover(_body);
					var ticks = Math.Max(FlightTicks, (int)MathF.Ceiling(PowerMath.Distance2D(_body.Position, _landing) / FastestLeap));
					_mover.MoveLeap(_landing, Crest, ticks, new ACDTranslateArcMessage
					{
						Field3 = 0x2006,
						FlyingAnimationTagID = Tag(LeapMiddle),
						LandingAnimationTagID = Tag(LeapOut),
						PowerSNO = -1,
					});
					_stage = Stage.Leaping;
					return true;

				case Stage.Leaping:
					var landed = _mover.Update();
					_placed = _body.Position;
					if (!landed) return true;
					// What it goes back to when it loses the hero.
					_body.CheckPointPosition = _landing;
					_stage = Stage.Landing;
					_until = tick + LandingTicks;
					return true;

				default:
					return tick < _until || Finish();
			}
		}

		// A hero who starts to see it in the air gets the rest of the leap.
		public void Revealed(Player player)
		{
			if (_stage == Stage.Leaping) _mover.ShowLeap(player);
		}

		private bool Finish()
		{
			_stage = Stage.Over;
			return false;
		}

		private bool Held => _body.Attributes[GameAttributes.Frozen] || _body.Attributes[GameAttributes.Stunned];

		private int Tag(int tag) => _body.AnimationSet?.Animations.ContainsKey(tag) == true ? tag : -1;

		private Player Attacker()
		{
			if (_body.Brain is MonsterBrain { AttackedBy: Player attacker }) return attacker;
			if (_body.Attributes[GameAttributes.Hitpoints_Cur] > _body.Attributes[GameAttributes.Hitpoints_Max_Total] * 0.999f) return null;
			return _body.GetObjectsInRange<Player>(FarthestPost).Where(hero => !hero.Dead)
				.MinBy(hero => PowerMath.Distance2D(hero.Position, _body.Position));
		}

		// Floor a few steps from the hero that leads to the hero and where nobody stands, on the side it comes from if there is
		// any: under a cliff there often is none.
		private Vector3D LandingSpot(Player hero)
		{
			var nav = _body.World.Nav;
			var width = _body.ActorData.Cylinder.Ax2;
			var away = PowerMath.Distance2D(_body.Position, hero.Position);
			var nearest = width + hero.ActorData.Cylinder.Ax2 + 3f;
			var side = away > 0.1f ? MovementHelpers.GetFacingAngle(hero.Position, _body.Position) : 0f;
			var taken = _body.World.Players.Values.Where(other => other.World == _body.World).Select(other => (other.Position, other.ActorData.Cylinder.Ax2))
				.Concat(hero.GetObjectsInRange<Monster>(FarthestPost).Where(other => other != _body && !other.Dead)
					.Select(other => (other.Ambush?._landing ?? other.Position, other.ActorData.Cylinder.Ax2))).ToList();
			for (var ring = nearest; ring < nearest + 13f; ring += 2.5f)
				foreach (var turn in Turns)
				{
					var spot = new Vector3D(hero.Position.X + MathF.Cos(side + turn) * ring, hero.Position.Y + MathF.Sin(side + turn) * ring, hero.Position.Z);
					if (nav.Clearance(spot) < width) continue;
					if (taken.Any(other => PowerMath.Distance2D(other.Item1, spot) < other.Item2 + width + 1f)) continue;
					spot = nav.OnGround(spot);
					if (spot.Z > _body.Position.Z || !LeadsTo(spot, hero)) continue;
					return spot;
				}
			return null;
		}

		private bool LeadsTo(Vector3D spot, Player hero) => _body.World.Nav.LineClear(spot, hero.Position, 0f) ||
			_body.World.Nav.Plan(spot, hero.Position, 0f, _body.World.Game.TickCounter, partial: false) is { Complete: true } way &&
			way.Length(spot) < PowerMath.Distance2D(spot, hero.Position) + 40f;

		private static readonly float[] Turns = { 0f, 0.4f, -0.4f, 0.8f, -0.8f, 1.2f, -1.2f, 1.6f, -1.6f, 2f, -2f, 2.4f, -2.4f, 2.8f, -2.8f };
	}

	// The sphere or box on the path below: a hero who walks into it brings the ambush down.
	public sealed class CliffAmbushTrigger : Gizmo
	{
		private const int CanyonScript = 34175, IceCaveScript = 206651;

		public static bool Handles(TagMap tags) => CliffAmbush.HasScript(tags, CanyonScript) || CliffAmbush.HasScript(tags, IceCaveScript);

		public CliffAmbushTrigger(World world, ActorSno sno, TagMap tags) : base(world, sno, tags) { }

		protected override void ReadTags()
		{
			base.ReadTags();
			if (Tags != null) ReadTriggerVolume(markerShape: true);
		}

		public override void OnPlayerApproaching(Player player)
		{
			base.OnPlayerApproaching(player);
			if (player.Dead || !IsInTriggerVolume(player.Position)) return;
			foreach (var monster in GetObjectsInRange<Monster>(CliffAmbush.FarthestPost))
				monster.Ambush?.Call(this, player);
		}
	}
}
