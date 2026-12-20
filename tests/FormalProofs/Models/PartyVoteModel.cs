using TlaCs;

namespace FormalProofs.Models;

public enum RiftVotePhase
{
    Idle,
    Voting,
    AskedToContinue
}

public enum KickVotePhase
{
    Idle,
    Voting
}

[TlaModel("PartyVote")]
public sealed class PartyVoteModel
{
    [TlaState] public RiftVotePhase RiftPhase;
    [TlaState] public int RiftPending;
    [TlaState] public int RiftAccepted;
    [TlaState] public int RiftDeclined;
    [TlaState] public KickVotePhase KickPhase;
    [TlaState] public int KickPending;
    [TlaState] public int KickYes;
    [TlaState] public int KickNo;

    [TlaInit]
    public void Init()
    {
        RiftPhase = RiftVotePhase.Idle;
        RiftPending = 0;
        RiftAccepted = 0;
        RiftDeclined = 0;
        KickPhase = KickVotePhase.Idle;
        KickPending = 0;
        KickYes = 0;
        KickNo = 0;
    }

    [TlaAction]
    public bool StartRiftVote([TlaRange(1, 3)] int pending)
    {
        Tla.Guard(RiftPhase == RiftVotePhase.Idle);
        RiftPhase = RiftVotePhase.Voting;
        RiftAccepted = 1;
        RiftPending = pending;
        RiftDeclined = 0;
        return true;
    }

    [TlaAction]
    public bool AcceptRift()
    {
        Tla.Guard(RiftPhase == RiftVotePhase.Voting && RiftPending > 0);
        RiftPending = RiftPending - 1;
        RiftAccepted = RiftAccepted + 1;
        if (RiftPending == 0)
        {
            if (RiftDeclined == 0)
            {
                RiftPhase = RiftVotePhase.Idle;
                RiftAccepted = 0;
                RiftDeclined = 0;
            }
            else
            {
                RiftPhase = RiftVotePhase.AskedToContinue;
            }
        }
        return true;
    }

    [TlaAction]
    public bool DeclineRift()
    {
        Tla.Guard(RiftPhase == RiftVotePhase.Voting && RiftPending > 0);
        RiftPending = RiftPending - 1;
        RiftDeclined = RiftDeclined + 1;
        if (RiftPending == 0)
        {
            RiftPhase = RiftVotePhase.AskedToContinue;
        }
        return true;
    }

    [TlaAction]
    [TlaFair(FairnessKind.Weak)]
    public bool ContinueRift()
    {
        Tla.Guard(RiftPhase == RiftVotePhase.AskedToContinue && RiftAccepted > 0);
        RiftPhase = RiftVotePhase.Idle;
        RiftPending = 0;
        RiftAccepted = 0;
        RiftDeclined = 0;
        return true;
    }

    [TlaAction]
    [TlaFair(FairnessKind.Weak)]
    public bool CancelRift()
    {
        Tla.Guard(RiftPhase != RiftVotePhase.Idle);
        RiftPhase = RiftVotePhase.Idle;
        RiftPending = 0;
        RiftAccepted = 0;
        RiftDeclined = 0;
        return true;
    }

    [TlaAction]
    [TlaFair(FairnessKind.Weak)]
    public bool TimeoutRift()
    {
        Tla.Guard(RiftPhase != RiftVotePhase.Idle);
        if (RiftPhase == RiftVotePhase.Voting)
        {
            RiftDeclined = RiftDeclined + RiftPending;
            RiftPending = 0;
            RiftPhase = RiftVotePhase.AskedToContinue;
        }
        else
        {
            RiftPhase = RiftVotePhase.Idle;
            RiftPending = 0;
            RiftAccepted = 0;
            RiftDeclined = 0;
        }
        return true;
    }

    [TlaAction]
    public bool StartKickVote([TlaRange(1, 2)] int pending)
    {
        Tla.Guard(KickPhase == KickVotePhase.Idle);
        KickPhase = KickVotePhase.Voting;
        KickYes = 1;
        KickNo = 0;
        KickPending = pending;
        return true;
    }

    [TlaAction]
    [TlaFair(FairnessKind.Weak)]
    public bool CastKickVote(bool yes)
    {
        Tla.Guard(KickPhase == KickVotePhase.Voting && KickPending > 0);
        KickPending = KickPending - 1;
        if (yes)
        {
            KickYes = KickYes + 1;
        }
        else
        {
            KickNo = KickNo + 1;
        }
        int voters = KickYes + KickNo + KickPending;
        if (KickYes * 2 > voters || (KickYes + KickPending) * 2 <= voters)
        {
            KickPhase = KickVotePhase.Idle;
            KickPending = 0;
            KickYes = 0;
            KickNo = 0;
        }
        return true;
    }

    [TlaAction]
    [TlaFair(FairnessKind.Weak)]
    public bool TimeoutKick()
    {
        Tla.Guard(KickPhase == KickVotePhase.Voting);
        KickPhase = KickVotePhase.Idle;
        KickPending = 0;
        KickYes = 0;
        KickNo = 0;
        return true;
    }

    [TlaInvariant]
    public bool RiftCountsValid() =>
        RiftPending >= 0 && RiftAccepted >= 0 && RiftDeclined >= 0 &&
        RiftPending + RiftAccepted + RiftDeclined <= 4;

    [TlaInvariant]
    public bool RiftIdleClean() =>
        RiftPhase != RiftVotePhase.Idle || (RiftPending == 0 && RiftAccepted == 0 && RiftDeclined == 0);

    [TlaInvariant]
    public bool KickCountsValid() =>
        KickPending >= 0 && KickYes >= 0 && KickNo >= 0 &&
        KickPending + KickYes + KickNo <= 3;

    [TlaInvariant]
    public bool KickIdleClean() =>
        KickPhase != KickVotePhase.Idle || (KickPending == 0 && KickYes == 0 && KickNo == 0);

    [TlaProperty]
    public static TlaTemporal RiftVoteAlwaysResolves =>
        TlaTemporal.LeadsTo<PartyVoteModel>(m => m.RiftPhase != RiftVotePhase.Idle, m => m.RiftPhase == RiftVotePhase.Idle);

    [TlaProperty]
    public static TlaTemporal KickVoteAlwaysResolves =>
        TlaTemporal.LeadsTo<PartyVoteModel>(m => m.KickPhase != KickVotePhase.Idle, m => m.KickPhase == KickVotePhase.Idle);
}
