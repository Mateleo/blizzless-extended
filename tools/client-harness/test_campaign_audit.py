import unittest
from campaign_audit import audit, EXPECTED


def actor(name, idx=1, **values):
    return dict(dict(sno=name, id=idx, x=0, y=0, z=0, known=True, visible=True,
                     npc=True, dead=False, escort=False, owner=None, action=None, attack=None), **values)


def frame(t, *actors, quest=72095, step=7, hero="a", world="town", **values):
    return dict(dict(game=1, act=0, hero=hero, player=8, quest=quest, step=step,
                     world=world, atGate=True, tick=t, time=t, actors=actors, x=0, y=0, z=0), **values)


def findings(*frames):
    issues = []
    audit(frames, lambda f, text: issues.append((f["hero"], text)))
    return str(issues)


class CampaignAudit(unittest.TestCase):
    def test_completed_step_without_cast(self):
        for quest, step in EXPECTED:
            with self.subTest(quest=quest, step=step):
                self.assertIn("observed 0/", findings(frame(0, quest=quest, step=step), frame(250, step=99)))

    def test_reveals_are_per_observer(self):
        leah = actor("_leah", escort=True, owner=8)
        result = findings(frame(0, leah, step=28), frame(0, step=28, hero="b"),
                          frame(250, step=49), frame(250, step=49, hero="b"))
        self.assertIn("('b', 'observed 0/1 _leah", result)
        self.assertNotIn("('a',", result)

    def test_daltyn_alone_is_insufficient(self):
        captain = actor("_unique_captaindaltyn")
        result = findings(frame(0, captain, step=43), frame(250, step=45))
        self.assertIn("0/4 _zombieskinny_a", result)
        self.assertIn("no Leah combat", result)
        wave = [actor("_zombieskinny_a", i, npc=False) for i in range(3, 7)]
        leah = actor("_leah", 2, escort=True, owner=8, attack=0)
        self.assertEqual("[]", findings(frame(0, captain, leah, *wave, step=43), frame(250, step=45)))

    def test_stale_reveal_and_overlap_require_persistence(self):
        actors = [actor("_cain_intro"), actor("_cain_intro", 2, x=5), actor("_leah", 3, visible=False)]
        self.assertEqual("[]", findings(frame(0, *actors), frame(250)))
        result = findings(frame(0, *actors), frame(1000, *actors))
        self.assertIn("hidden but still revealed", result)
        self.assertIn("duplicate", result)

    def test_stuck_and_jump_reset_on_world_change(self):
        far = actor("_leah", escort=True, owner=8, x=80)
        self.assertIn("left behind", findings(*(frame(t, far) for t in range(0, 5000, 500))))
        self.assertIn("jump", findings(frame(0, far), frame(250, actor("_leah"))))
        self.assertEqual("[]", findings(frame(0, far), frame(250, actor("_leah"), world="cellar")))

    def test_shared_goal_even_when_positions_are_distinct(self):
        crowd = [actor("_skeleton_cain", i, x=i*3, goal=[1, 2, 0]) for i in (1, 2)]
        self.assertIn("shared cinematic", findings(frame(0, *crowd), frame(1000, *crowd)))

    def test_ending_mid_scene_is_not_completion(self):
        self.assertEqual("[]", findings(frame(0, step=15)))
        self.assertIn("no Cain movement", findings(frame(0, step=19), frame(250, step=32)))

    def test_idle_combat_action_is_not_an_attack(self):
        for attack in (None, 42):
            leah = actor("_leah", escort=True, action="PowerAction", attack=attack)
            self.assertIn("no Leah combat", findings(frame(100, leah, step=43), frame(350, step=45)))

    def test_garden_only_when_player_passes_cain(self):
        cain = actor("_caindungeon", goal=[0, 0, 0])
        self.assertIn("garden platform", findings(frame(0, cain, step=32), frame(250, step=21)))
        self.assertEqual("[]", findings(frame(0, step=32), frame(250, step=21)))

    def test_remote_party_member_cannot_prove_gate_coverage(self):
        completed = set()
        audit([frame(0, step=28, atGate=False), frame(250, step=49)], self.fail, completed)
        self.assertNotIn((72095, 28), completed)

    def test_telemetry_gap_breaks_sustained_failure(self):
        hidden = actor("_adria", visible=False)
        self.assertEqual("[]", findings(frame(0, hidden), frame(5000, hidden)))

    def test_waypoint_moves_escort_and_player_together(self):
        escort = actor("_leah", escort=True, owner=8)
        moved = dict(escort, x=840)
        self.assertEqual("[]", findings(frame(0, escort), frame(250, moved, x=840)))
        self.assertIn("jump", findings(frame(0, escort), frame(250, moved)))

    def test_leaving_garden_closes_observation_before_turn_in(self):
        cain = actor("_caindungeon", known=False)
        self.assertIn("garden platform", findings(frame(0, cain, step=32), frame(250, step=32, x=100)))
        visible = dict(cain, known=True, goal=[22, 0, 0])
        self.assertEqual("[]", findings(frame(0, visible, step=32), frame(250, step=32, x=100)))
