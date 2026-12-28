using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using System;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem
{
	public class Spawner : Actor
	{
		static readonly Logger Logger = LogManager.CreateLogger();

		private SNOHandle ActorToSpawnSNO { get; set; }

		private bool triggered = false;

		// Every other spawner puts a copy of itself in the world instead: what their markers name was never tried in play.
		private bool SpawnsWhatItsMarkerNames => SNO == ActorSno._snakeman_melee_a_spawner_evacuation;

		public override ActorType ActorType
		{
			get { return ActorType.Gizmo; }
		}

		public Spawner(World world, ActorSno sno, TagMap tags)
			: base(world, sno, tags, false)
		{
			Field2 = 8;
			Field7 = 0x00000000;

			if (Tags.ContainsKey(MarkerKeys.SpawnActor))
				ActorToSpawnSNO = Tags[MarkerKeys.SpawnActor];

			if (SNO == ActorSno._spawner_zolt_centerpiece) ActorToSpawnSNO = new SNOHandle(SNOGroup.Actor, (int)ActorSno._a2dun_zolt_centerpiece_a);
		}

		protected override void QuestProgress()
		{
			if (SNO == ActorSno._spawner_zolt_centerpiece) return;

            if (!SpawnsWhatItsMarkerNames) ActorToSpawnSNO = new SNOHandle(SNOGroup.Actor, (int)SNO);

            try
            {
				if (World.Game.QuestManager.IsInQuestRange(_questRange) && !triggered)
				{
					Spawn();
				}
			}
			catch { }
		}

		public override void AfterChangeWorld()
		{
			base.AfterChangeWorld();
		}

		public void Spawn()
		{

			triggered = true;
            if (ActorToSpawnSNO == null)
			{
				Logger.Trace("Triggered spawner with no ActorToSpawnSNO found.");
				return;
			}
			var location = new PRTransform()
			{
				Quaternion = new Quaternion
				{
					W = RotationW,
					Vector3D = RotationAxis
				},
				Vector3D = Position
			};

			World.Game.WorldGenerator.LoadActor(ActorToSpawnSNO, location, World, ((DiIiS_NA.Core.MPQ.FileFormats.ActorData)ActorToSpawnSNO.Target).TagMap);
		}

		protected override bool OnReveal(Player player)
		{
			return false;
		}
	}
}
