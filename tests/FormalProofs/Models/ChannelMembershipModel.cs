using TlaCs;

namespace FormalProofs.Models;

[TlaModel("ChannelMembership")]
public sealed class ChannelMembershipModel
{
    [TlaState] public bool Dissolved;
    [TlaState] public int MemberCount;
    [TlaState] public bool HasOwner;

    [TlaInit]
    public void Init()
    {
        Dissolved = false;
        MemberCount = 0;
        HasOwner = false;
    }

    [TlaAction]
    public bool AddMember()
    {
        Tla.Guard(!Dissolved && MemberCount < 4);
        MemberCount += 1;
        return true;
    }

    [TlaAction]
    public bool SetOwner()
    {
        Tla.Guard(!Dissolved && MemberCount > 0 && !HasOwner);
        HasOwner = true;
        return true;
    }

    [TlaAction]
    public bool RemoveMember()
    {
        Tla.Guard(!Dissolved && MemberCount > 1);
        MemberCount -= 1;
        return true;
    }

    [TlaAction]
    [TlaFair(FairnessKind.Weak)]
    public bool Dissolve()
    {
        Tla.Guard(!Dissolved);
        Dissolved = true;
        HasOwner = false;
        return true;
    }

    // A dissolved channel can only stutter. Keep deadlock checks on for live channels.
    [TlaAction]
    public bool RemainDissolved()
    {
        Tla.Guard(Dissolved);
        return true;
    }

    [TlaInvariant]
    public bool MemberCountBounded() => MemberCount >= 0 && MemberCount <= 4;

    [TlaInvariant]
    public bool OwnerRequiresMember() => !HasOwner || (!Dissolved && MemberCount > 0);

    [TlaInvariant]
    public bool DissolvedHasNoOwner() => !Dissolved || !HasOwner;

    [TlaProperty]
    public static TlaTemporal EventuallyDissolves =>
        TlaTemporal.Eventually<ChannelMembershipModel>(m => m.Dissolved);
}
