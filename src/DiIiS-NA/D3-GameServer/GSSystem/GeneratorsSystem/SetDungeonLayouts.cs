using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Logging;
using DiIiS_NA.Core.MPQ;
using DiIiS_NA.Core.MPQ.FileFormats;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.Scene;
using DiIiS_NA.GameServer.Core.Types.SNO;
using SceneAsset = DiIiS_NA.Core.MPQ.FileFormats.Scene;

namespace DiIiS_NA.GameServer.GSSystem.GeneratorsSystem
{
	/// <summary>
	/// The floor plans of the 28 Set Dungeons (#185). Their worlds carry no layout in the installed game (no scene list,
	/// no DRLG tiles): the live servers held it, one fixed plan per dungeon. The scenes are there (p4_SetDung_&lt;Key>_*),
	/// so each plan places them on a grid where every walkable edge meets one of the same width and height and none is
	/// left open; dungeons with only a few scenes of their own are completed with their tileset's. The first tile is
	/// the entrance. Fillers close the view around the plan where the tileset has one.
	/// </summary>
	public static class SetDungeonLayouts
	{
		static readonly Logger Logger = LogManager.CreateLogger();

		/// <param name="Unit">Side of a grid cell; a 240-unit tile in a 120-unit plan covers 2x2 cells.</param>
		/// <param name="Filler">Filler scene, 0 for none.</param>
		/// <param name="Tiles">"scene:x,y" per tile, in cells.</param>
		readonly record struct Plan(int Unit, int Filler, string Tiles);

		static readonly Dictionary<string, Plan> Plans = new()
		{
			["Barb_Kings"] = new(120, 31004, "444793:2,0 444795:2,1 444804:2,2 444797:1,2 444796:1,3 444794:2,3 444800:2,4 444801:1,4 444805:0,4 444805:1,5 444797:0,3 444798:2,5 444799:3,1 444802:3,2 444798:3,3"),
			["Barb_Might"] = new(200, 31084, "444930:1,0 444935:1,1 444936:1,2 444933:2,2 444932:2,3 444937:1,3 444938:0,3 444934:0,2"),
			["Barb_Raekor"] = new(240, 0, "444886:0,1 444887:1,1 444888:1,2 450011:1,3 444887:2,3 444891:2,2 444894:2,1 444889:1,4 444890:2,4 444894:1,0"),
			["Barb_Wastes"] = new(240, 410676, "445282:1,3 444844:1,2 447091:1,1 445284:0,1 444846:0,0 444845:1,0"),
			["Cru_Akkhan"] = new(240, 154952, "444687:3,0 444688:2,0 444685:2,1 444684:1,0 444690:1,1 444689:0,0 444683:0,1"),
			["Cru_Roland"] = new(240, 167942, "444737:3,1 445297:3,2 444741:3,3 444740:4,3 445300:4,2 445302:4,1 445301:2,3 444743:2,2 445304:1,2 444739:5,3 445306:1,3 445298:5,2 444739:5,1 444744:5,0 444742:6,0 444745:0,2 445299:2,4 445303:0,1 444738:5,4 445299:5,5"),
			["Cru_Seeker"] = new(240, 74880, "447557:1,3 447562:2,3 71536:2,2 447561:1,2 447558:2,4 30992:2,1 69953:0,2 447559:2,0 447560:3,2 31000:3,3"),
			["Cru_Thorns"] = new(240, 154775, "75138:0,1 135685:1,1 75144:2,1 33029:3,1 33032:4,1 75141:3,0 33027:2,0 33037:1,0"),
			["DH_Ess"] = new(240, 269728, "445380:2,3 450370:1,3 449103:1,2 450372:1,1 269047:2,1 450376:1,0 269427:2,0 445382:0,3"),
			["DH_Mar"] = new(240, 0, "445319:4,2 451128:3,2 451133:3,1 445320:3,0 451130:2,2 451131:2,1 445320:2,0 451129:3,3 447441:2,3 451132:1,3 445323:1,2 445323:0,3"),
			["DH_Nat"] = new(120, 269017, "445418:0,3 284961:1,2 284990:1,1 268742:1,0 289933:2,0 295143:3,0 270151:3,1 268705:3,2 445422:3,3 284887:2,3 269372:2,2 329968:2,1"),
			["DH_Shadow"] = new(240, 33060, "445431:2,0 33086:1,0 450103:1,1 61748:1,2 33068:2,2 445434:2,3 450105:1,3 445433:0,2 450101:0,3 450102:0,4 450119:1,4 61449:2,4"),
			["Monk_Innas"] = new(240, 288276, "445529:2,2 447398:3,2 447392:3,3 447391:2,3 292969:3,1 447393:3,4 292833:1,3 292957:0,3 447397:3,0 447383:4,2 288966:4,3"),
			["Monk_Storms"] = new(120, 31004, "445539:2,6 446054:1,6 446042:0,6 446098:0,5 446086:1,5 445537:2,5 446056:3,5 446077:3,6 446080:4,5 446100:4,6 446104:5,6 446036:5,5 446055:6,5 446038:1,4 446046:0,4 446093:6,6 446053:0,3 446059:3,4 446042:2,4 446095:4,4 446046:1,3 446073:2,3 446050:7,5 446048:5,4 446067:7,6 446059:1,2 446093:2,2 446036:0,2 446080:6,4 446106:2,1 446088:2,0 446090:3,7 446052:6,7 446042:5,7"),
			["Monk_Sunwuko"] = new(240, 32936, "445547:0,0 66589:1,0 32958:1,1 445549:1,2 32956:2,1 32985:2,2 32970:3,2 32989:0,1"),
			["Monk_Uliana"] = new(240, 30924, "445582:2,0 445594:3,0 445590:3,1 445591:2,1 445596:2,2 445592:3,2 30943:2,3 450224:3,3 445584:1,3 445588:0,3 30955:0,4 30955:3,4 30944:4,1"),
			["WD_Haunt"] = new(120, 264731, "445450:0,4 447475:0,3 447473:0,2 447474:0,1 265327:0,0 447470:1,0 447471:2,0 447471:3,0 265314:4,0 265083:4,1 447477:1,1 265374:4,2 276930:3,1 265362:5,2 265297:0,5 447479:3,2 265327:5,1 265250:6,1 447478:2,1 447476:2,2 265223:1,5 265314:7,1 276863:1,2 265223:7,2 265411:6,2 265083:1,4 265411:1,3 265223:6,3 447472:5,3 264635:2,3 447472:4,3 447472:3,3"),
			["WD_Jade"] = new(240, 33060, "33094:0,1 33072:1,1 33071:2,1 1890:2,2 33091:1,2 33073:3,1 33066:3,2 61237:3,3 61449:4,1 33068:2,0 33086:1,0"),
			["WD_Spider"] = new(120, 31004, "445476:0,2 31032:0,1 1782:1,1 31023:2,1 31020:3,1 31013:4,1 31017:3,2 31011:4,2 445479:2,2 445483:4,3 31036:3,3 445478:1,0"),
			["WD_Tooth"] = new(240, 0, "445507:0,0 234745:0,1 234668:1,1 248230:1,0 254036:2,1 234628:2,0 234782:2,2 234703:3,1"),
			["Wiz_Firebird"] = new(240, 188860, "444597:3,2 444599:3,1 444603:2,1 444598:2,2 444600:1,1 444601:2,3 444598:1,2 444602:1,3 444605:1,0 444599:2,0 444604:0,1"),
			["Wiz_Opus"] = new(240, 255405, "444332:1,0 444330:0,0 444368:0,1 444367:1,1 444331:0,2 444329:1,2 444334:0,3 444327:2,1 444371:2,2"),
			["Wiz_Rasha"] = new(240, 30924, "444544:3,2 444542:2,2 444548:2,3 444547:1,3 444545:1,4 444551:2,4 444549:0,4 444550:2,1 450442:3,1 444546:3,0 444543:2,0 444549:1,1 444549:1,0"),
			["Wiz_Vyr"] = new(240, 91311, "445440:0,1 99182:0,0 447436:0,2 91385:1,2 91373:2,2 91397:1,0 99186:2,3 91373:3,3 91322:3,4 447432:1,1 447434:3,2 447437:2,1 447438:2,0 99182:2,4 99186:2,5 91385:3,5 99178:4,5 445442:4,4 445442:4,3 91393:4,2 447439:3,0 91381:3,1 99174:4,1"),
			["Necro_Blood"] = new(240, 456502, "468182:3,1 474543:2,1 474539:2,0 474538:2,2 476221:1,0 474537:1,1 474540:1,2 468185:0,2"),
			["Necro_Bone"] = new(240, 285651, "469228:1,3 475079:1,2 475080:2,2 475084:2,3 475082:3,2 476245:3,3 475084:0,2 475080:1,1 475083:0,1 475082:2,1 469229:1,0"),
			["Necro_Plague"] = new(240, 313270, "469188:0,0 475957:1,0 475958:2,0 475959:1,1 475960:2,1 475955:1,2 475956:2,2"),
			["Necro_Saint"] = new(120, 460489, "469099:0,4 475536:1,3 475519:1,2 475532:2,4 475533:3,4 475530:2,3 475529:3,3 475534:4,4 475525:4,3 475522:4,2 475528:2,2 475534:5,2 475524:5,1 475527:4,1 475531:3,2 475526:3,1 475523:2,1 475524:2,0 475535:1,0 475520:1,1 475535:0,1 475537:0,2"),
		};

		/// <summary>The scene the players arrive in.</summary>
		public static int EntranceScene(string key) => int.Parse(Plans[key].Tiles.Split(':')[0]);

		/// <summary>The world's scene list, or null when it is not a Set Dungeon or its scenes are missing.</summary>
		public static SceneParams Scenes(WorldSno world)
		{
			if (GameSystem.SetDungeons.ByWorld(world) is not { } dungeon || !Plans.TryGetValue(dungeon.Key, out var plan)) return null;
			var scenes = MPQStorage.Data.Assets[SNOGroup.Scene];
			var chunks = new List<SceneChunk>();
			var taken = new HashSet<(int X, int Y)>();
			foreach (var tile in plan.Tiles.Split(' '))
			{
				var parts = tile.Split(':', ',');
				int id = int.Parse(parts[0]), x = int.Parse(parts[1]), y = int.Parse(parts[2]);
				if (!scenes.TryGetValue(id, out var asset) || asset.Data is not SceneAsset scene)
				{
					Logger.Error("{0}: scene {1} is missing.", world, id);
					return null;
				}
				chunks.Add(Chunk(id, scene, x * plan.Unit, y * plan.Unit, dungeon.LevelArea));
				var side = (int)Math.Round(scene.NavMesh.SquaresCountX * 2.5 / plan.Unit);
				for (var i = 0; i < side; i++)
				for (var j = 0; j < side; j++)
					taken.Add((x + i, y + j));
			}
			if (plan.Filler != 0 && scenes.TryGetValue(plan.Filler, out var filler) && filler.Data is SceneAsset fillerScene)
				foreach (var (x, y) in taken.SelectMany(c => new[] { -1, 0, 1 }.SelectMany(i => new[] { -1, 0, 1 }.Select(j => (c.X + i, c.Y + j))))
					         .Distinct().Where(c => !taken.Contains(c)).OrderBy(c => c).ToArray())
					chunks.Add(Chunk(plan.Filler, fillerScene, x * plan.Unit, y * plan.Unit, dungeon.LevelArea));
			return new SceneParams { ChunkCount = chunks.Count, SceneChunks = chunks };
		}

		/// <summary>A scene placed by the server in a level area, with the music and weather of another world's scene if given.</summary>
		internal static SceneChunk Chunk(int id, SceneAsset scene, float x, float y, int area, SceneSpecification template = null) => new()
		{
			SNOHandle = new SNOHandle(SNOGroup.Scene, id),
			PRTransform = new PRTransform(new Quaternion(new Vector3D(0, 0, 0), 1), new Vector3D(x, y, 0)),
			SceneSpecification = new SceneSpecification
			{
				Cell = new Vector2D { X = 0, Y = 0 },
				SNOLevelAreas = new[] { area, -1, -1, -1 },
				SNOPrevWorld = -1,
				SNOPrevLevelArea = -1,
				SNONextWorld = -1,
				SNONextLevelArea = -1,
				SNOMusic = template?.SNOMusic ?? -1,
				SNOCombatMusic = template?.SNOCombatMusic ?? -1,
				SNOAmbient = template?.SNOAmbient ?? -1,
				SNOReverb = template?.SNOReverb ?? -1,
				SNOWeather = template?.SNOWeather ?? -1,
				SNOPresetWorld = -1,
				PrevEntranceGUID = -1,
				NextEntranceGUID = -1,
				DRLGIndex = -1,
				SceneChunk = -1,
				ClusterID = -1,
				SceneCachedValues = new SceneCachedValues
				{
					CachedValuesValid = 63,
					NavMeshSizeX = scene.NavMesh.SquaresCountX,
					NavMeshSizeY = scene.NavMesh.SquaresCountY,
					AABB1 = scene.AABBBounds,
					AABB2 = scene.AABBMarketSetBounds,
					Unknown4 = new int[4],
				},
			},
		};
	}
}
