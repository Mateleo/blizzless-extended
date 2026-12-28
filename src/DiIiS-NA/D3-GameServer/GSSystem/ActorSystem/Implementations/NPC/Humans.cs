using DiIiS_NA.D3_GameServer.Core.Types.SNO;
using DiIiS_NA.GameServer.Core.Types.TagMap;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Implementations
{
    [HandledSNO(
        ActorSno._x1_westm_intro_human_male,
        ActorSno._x1_westm_intro_human_male2,
        ActorSno._vizjereimale_a_town,
        ActorSno._zakarum_female_wealthy_gates,
        ActorSno._a3_hub_sacrificeladynew,
        ActorSno._x1_westmhub_guard_nolos_knownwithscene
    )]
    class Humans : NPC
    {
        private bool _collapsed = false;
        public Humans(World world, ActorSno sno, TagMap tags)
            : base(world, sno, tags)
        {
            Field7 = 1;
            Attributes[GameAttributes.TeamID] = 2;
            Attributes[GameAttributes.NPC_Has_Interact_Options, 0] = false;
        }

		protected override bool OnReveal(PlayerSystem.Player player)
		{
			if (!base.OnReveal(player))
				return false;

			return true;
		}

        public override void OnPlayerApproaching(PlayerSystem.Player player)
        {
            // Kasadya kills the ones in the alley (ActV.KasadyaInTheStreet).
            if (CurrentScene?.SceneSNO.Id == 306708) return;
            try
            {
                if (player.Position.DistanceSquared(ref _position) < ActorData.Sphere.Radius * ActorData.Sphere.Radius * Scale * Scale && ! _collapsed)
                {
                    _collapsed = true;

                    if (World.SNO == WorldSno.x1_westm_intro)
                        switch (SNO)
                        {
                            case ActorSno._x1_westm_intro_human_male:
                                if (Position.X > 1440)
                                    StartConversation(World, 311433);
                                else
                                {
                                    foreach (var man in World.GetActorsBySNO(
                                        ActorSno._x1_westm_intro_human_male,
                                        ActorSno._x1_westm_intro_human_male2,
                                        ActorSno._x1_westm_intro_human_female,
                                        ActorSno._x1_westmarchfemale_deathmaidenkill
                                        ))
                                    {
                                        if (man.CurrentScene.SceneSNO.Id == this.CurrentScene.SceneSNO.Id) man.PlayActionAnimation(AnimationSno.x1_westmhub_guard_wispkilled_transform_01, ticksToPlay: UntilReplaced);
                                    }
                                }
                                break;
                            case ActorSno._x1_westm_intro_human_male2:
                                if (Position.X > 1300 & Position.Y > 440)
                                {
                                    StartConversation(World, 311435);
                                    foreach (var man in World.GetActorsBySNO(
                                        ActorSno._x1_westm_intro_human_male,
                                        ActorSno._x1_westm_intro_human_male2,
                                        ActorSno._x1_westm_intro_human_female
                                        ))
                                    {
                                        if (man.CurrentScene.SceneSNO.Id == this.CurrentScene.SceneSNO.Id) man.PlayActionAnimation(AnimationSno.x1_westmhub_guard_wispkilled_transform_01, ticksToPlay: UntilReplaced);
                                    }

                                }
                                break;

                        }

                }
            }
            catch { }
        }

        protected bool StartConversation(World world, int conversationId)
        {
            foreach (var plr in world.Players)
                plr.Value.Conversations.StartConversation(conversationId);
            return true;
        }
    }
}
