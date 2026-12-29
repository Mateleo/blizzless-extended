using DiIiS_NA.Core.MPQ;
using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.MessageSystem;
using DiIiS_NA.GameServer.MessageSystem.Message.Definitions.ACD;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem
{
	// Inert offscreen carrier for a voiceover or absent conversation speaker.
	// Bypassing ActorFactory ensures a missing boss or monster SNO never spawns live combat AI or a boss bar.
	internal sealed class ConversationStandIn : NPC
	{
		private ConversationStandIn(World world, ActorSno sno)
			: base(world, sno, new TagMap())
		{
			HasLoot = false;
			CollFlags = 0;
			WalkSpeed = 0f;
			Attributes[GameAttributes.TeamID] = 2;
			Attributes[GameAttributes.Is_NPC] = true;
			Attributes[GameAttributes.Invulnerable] = true;
			Attributes[GameAttributes.Untargetable] = true;
			Attributes[GameAttributes.God] = true;
		}

		public override ACDEnterKnownMessage ACDEnterKnown(Player plr)
		{
			var msg = base.ACDEnterKnown(plr);
			// Use the invisible proxy model on the client while keeping NameSNO (snoHandle) for the speaker's chat name.
			msg.ActorSNOId = (int)ActorSno._generic_proxy;
			return msg;
		}

		public static ConversationStandIn Spawn(World world, ActorSno sno, Vector3D position)
		{
			if (world == null || sno == ActorSno.__NONE) return null;
			if (!MPQStorage.Data.Assets[SNOGroup.Actor].TryGetValue((int)sno, out var asset) ||
			    asset.Data is not DiIiS_NA.Core.MPQ.FileFormats.ActorData { Type: not ActorType.Invalid })
				return null;

			var standIn = new ConversationStandIn(world, sno);
			standIn.EnterWorld(position);
			return standIn;
		}
	}
}
