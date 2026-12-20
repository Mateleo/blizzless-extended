using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using DiIiS_NA.GameServer.GSSystem.TickerSystem;
using DiIiS_NA.GameServer.MessageSystem;

namespace DiIiS_NA.GameServer.GSSystem.PowerSystem.Implementations
{
	[ImplementsPowerSNO(30176)]
	[ImplementsPowerBuff(0)]
	public class CooldownBuff : PowerBuff
	{
		public int TargetPowerSNO;
		private float? _seconds;

		public CooldownBuff(int targetPowerSNO, TickTimer timeout)
		{
			TargetPowerSNO = targetPowerSNO;
			Timeout = timeout;
		}

		public CooldownBuff(int targetPowerSNO, float seconds)
		{
			TargetPowerSNO = targetPowerSNO;
			_seconds = seconds;
		}

		public override void Init()
		{
			base.Init();
			if (_seconds.HasValue)
				Timeout = WaitSeconds(_seconds.Value);
		}

		public override bool Apply()
		{
			if (!base.Apply())
				return false;

			Target.Attributes[GameAttributes.Power_Cooldown_Start, TargetPowerSNO] = World.Game.TickCounter;
			Target.Attributes[GameAttributes.Power_Cooldown, TargetPowerSNO] = Timeout.TimeoutTick;
			Target.Attributes.BroadcastChangedIfRevealed();
			return true;
		}

		public override void Remove()
		{
			base.Remove();
			Target.Attributes[GameAttributes.Power_Cooldown_Start, TargetPowerSNO] = 0;
			Target.Attributes[GameAttributes.Power_Cooldown, TargetPowerSNO] = 0;
			Target.Attributes.BroadcastChangedIfRevealed();
		}

		public override bool Stack(Buff buff)
		{
			return false;
		}
	}
	[ImplementsPowerBuff(1)]
	public class CooldownChargesBuff : PowerBuff
	{
		public int TargetPowerSNO;
		private float? _seconds;

		public CooldownChargesBuff(int targetPowerSNO, TickTimer timeout)
		{
			TargetPowerSNO = targetPowerSNO;
			Timeout = timeout;
		}

		public CooldownChargesBuff(int targetPowerSNO, float seconds)
		{
			TargetPowerSNO = targetPowerSNO;
			_seconds = seconds;
		}

		public override void Init()
		{
			base.Init();
			if (_seconds.HasValue)
				Timeout = WaitSeconds(_seconds.Value);
		}

		public override bool Apply()
		{
			if (!base.Apply())
				return false;

			Target.Attributes[GameAttributes.Recharge_Start_Time, TargetPowerSNO] = World.Game.TickCounter;
			Target.Attributes[GameAttributes.Next_Charge_Gained_time, TargetPowerSNO] = Timeout.TimeoutTick;
			Target.Attributes.BroadcastChangedIfRevealed();
			return true;
		}

		public override void Remove()
		{
			base.Remove();
			Target.Attributes[GameAttributes.Recharge_Start_Time, TargetPowerSNO] = 0;
			Target.Attributes[GameAttributes.Next_Charge_Gained_time, TargetPowerSNO] = 0;
			Target.Attributes.BroadcastChangedIfRevealed();
		}

		public override bool Stack(Buff buff)
		{
			return false;
		}
	}

	[ImplementsPowerSNO(129212)]
	[ImplementsPowerBuff(0)]
	public class PVPSkirmishBuff : PowerBuff
	{

		public PVPSkirmishBuff(TickTimer timeout)
		{
			Timeout = timeout;
		}

		public override bool Apply()
		{
			if (!base.Apply())
				return false;
			Target.Attributes[GameAttributes.Disabled] = true;
			Target.Attributes[GameAttributes.Immobolize] = true;
			Target.Attributes[GameAttributes.Untargetable] = true;
			Target.Attributes[GameAttributes.CantStartDisplayedPowers] = true;
			Target.Attributes.BroadcastChangedIfRevealed();
			return true;
		}

		public override void Remove()
		{
			base.Remove();
			Target.Attributes[GameAttributes.Disabled] = false;
			Target.Attributes[GameAttributes.Immobolize] = false;
			Target.Attributes[GameAttributes.Untargetable] = false;
			Target.Attributes[GameAttributes.CantStartDisplayedPowers] = false;
			Target.Attributes.BroadcastChangedIfRevealed();
		}
	}

	[ImplementsPowerSNO(97359)]
	[ImplementsPowerBuff(0)]
	public class PVPBuff : PowerBuff
	{

		public PVPBuff(TickTimer timeout)
		{
			Timeout = timeout;
		}

		public override bool Apply()
		{
			if (!base.Apply())
				return false;
			return true;
		}

		public override void Remove()
		{
			base.Remove();
		}
	}

	[ImplementsPowerSNO(265724)]
	[ImplementsPowerBuff(0)]
	public class PVPSafeZoneBuff : PowerBuff
	{
		TickTimer _tickTimer = null;

		public PVPSafeZoneBuff()
		{
		}

		public override bool Update()
		{
			if (base.Update())
				return true;

			if (_tickTimer == null || _tickTimer.TimedOut)
			{
				foreach (Actor Ally in Target.GetActorsInRange(45f))
				{
					if (Ally is Minion || Ally is Player)
					{
						AddBuff(Ally, new PVPSafeBuff(WaitSeconds(1f)));
					}
				}
				_tickTimer = WaitSeconds(1f);
			}
			return false;
		}
	}

	[ImplementsPowerSNO(220304)]
	[ImplementsPowerBuff(0)]
	public class PVPSafeBuff : PowerBuff
	{

		public PVPSafeBuff(TickTimer timeout)
		{
			Timeout = timeout;
		}

		public override bool Apply()
		{
			if (!base.Apply())
				return false;
			Target.Attributes[GameAttributes.Invulnerable] = true;
			Target.Attributes[GameAttributes.Disabled] = true;
			Target.Attributes.BroadcastChangedIfRevealed();
			return true;
		}

		public override void Remove()
		{
			base.Remove();
			Target.Attributes[GameAttributes.Invulnerable] = false;
			Target.Attributes[GameAttributes.Disabled] = false;
			Target.Attributes.BroadcastChangedIfRevealed();
		}
	}
}
