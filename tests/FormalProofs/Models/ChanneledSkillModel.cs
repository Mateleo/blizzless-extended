using TlaCs;

namespace FormalProofs.Models;

public enum ChannelPhase
{
    Closed,
    Open
}

[TlaModel("ChanneledSkill")]
public sealed class ChanneledSkillModel
{
    [TlaState] public ChannelPhase Phase;
    [TlaState] public int ActivePowerSno;
    [TlaState] public bool BeamActive;
    [TlaState] public bool BeamRevealed;

    [TlaInit]
    public void Init()
    {
        Phase = ChannelPhase.Closed;
        ActivePowerSno = 0;
        BeamActive = false;
        BeamRevealed = false;
    }

    [TlaAction]
    public bool Open([TlaDomain(30725, 91549)] int powerSno)
    {
        Tla.Guard(Phase == ChannelPhase.Closed);
        Phase = ChannelPhase.Open;
        ActivePowerSno = powerSno;
        BeamActive = false;
        BeamRevealed = false;
        return true;
    }

    [TlaAction]
    public bool RevealBeam()
    {
        Tla.Guard(Phase == ChannelPhase.Open && !BeamRevealed);
        BeamRevealed = true;
        BeamActive = true;
        return true;
    }

    [TlaAction]
    public bool Update()
    {
        Tla.Guard(Phase == ChannelPhase.Open);
        return true;
    }

    [TlaAction]
    [TlaFair(FairnessKind.Weak)]
    public bool Cancel()
    {
        Tla.Guard(Phase == ChannelPhase.Open);
        Phase = ChannelPhase.Closed;
        ActivePowerSno = 0;
        BeamActive = false;
        BeamRevealed = false;
        return true;
    }

    [TlaAction]
    public bool Interrupt()
    {
        Tla.Guard(Phase == ChannelPhase.Open);
        Phase = ChannelPhase.Closed;
        ActivePowerSno = 0;
        BeamActive = false;
        BeamRevealed = false;
        return true;
    }

    [TlaAction]
    public bool SwitchSkill([TlaDomain(30725, 91549)] int newPowerSno)
    {
        Tla.Guard(Phase == ChannelPhase.Open && newPowerSno != ActivePowerSno);
        ActivePowerSno = newPowerSno;
        BeamActive = false;
        BeamRevealed = false;
        return true;
    }

    [TlaInvariant]
    public bool ClosedHasNoBeam() =>
        Phase != ChannelPhase.Closed || (!BeamActive && !BeamRevealed && ActivePowerSno == 0);

    [TlaInvariant]
    public bool BeamRequiresReveal() => !BeamActive || (BeamRevealed && Phase == ChannelPhase.Open);

    [TlaInvariant]
    public bool OpenHasPower() => Phase != ChannelPhase.Open || ActivePowerSno > 0;

    [TlaProperty]
    public static TlaTemporal ChannelAlwaysCloses =>
        TlaTemporal.LeadsTo<ChanneledSkillModel>(m => m.Phase == ChannelPhase.Open, m => m.Phase == ChannelPhase.Closed);
}
