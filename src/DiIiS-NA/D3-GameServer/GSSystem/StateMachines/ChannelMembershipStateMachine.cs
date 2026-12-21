using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Diagnostics;

namespace DiIiS_NA.LoginServer.ChannelSystem
{
	public readonly record struct ChannelMembershipSnapshot(
		bool Dissolved,
		int MemberCount,
		bool HasOwner);

	public sealed class ChannelMembershipStateMachine<TMember> where TMember : class
	{
		private const string ModelName = "ChannelMembership";

		private readonly string _instance;
		private readonly HashSet<TMember> _members = new();

		public bool IsChatChannel { get; }
		public int MaxMembers { get; }
		public bool Dissolved { get; private set; }
		public TMember Owner { get; private set; }
		public int MemberCount => _members.Count;

		public ChannelMembershipStateMachine(bool isChatChannel, int maxMembers, string instance = "")
		{
			IsChatChannel = isChatChannel;
			MaxMembers = maxMembers;
			_instance = ServerTrace.ResolveInstance(instance);
			if (ServerTrace.Enabled)
				ServerTrace.RecordInit(ModelName, _instance, Snapshot());
		}

		public ChannelMembershipSnapshot Snapshot() =>
			new(Dissolved, _members.Count, Owner != null);

		public bool TryAddMember(TMember member)
		{
			if (member == null || Dissolved || _members.Contains(member) || _members.Count >= MaxMembers)
				return false;
			var before = Snapshot();
			_members.Add(member);
			ServerTrace.Record(ModelName, _instance, "AddMember", new { }, before, Snapshot());
			return true;
		}

		public bool SetOwner(TMember member)
		{
			if (member == null || Dissolved || Owner == member) return false;
			var before = Snapshot();
			Owner = member;
			ServerTrace.Record(ModelName, _instance, "SetOwner", new { }, before, Snapshot());
			return true;
		}

		public TMember SelectNextOwner(Func<TMember, bool> isActive = null)
		{
			if (Owner == null) return null;
			return _members.FirstOrDefault(m => m != Owner && (isActive == null || isActive(m)));
		}

		public bool TryRemoveMember(TMember member, Func<TMember, bool> isActive, out bool shouldDissolve, out bool ownerChanged)
		{
			shouldDissolve = false;
			ownerChanged = false;
			if (member == null || !_members.Contains(member)) return false;

			var before = Snapshot();
			if (_members.Count <= 1 && !Dissolved && !IsChatChannel)
			{
				Dissolved = true;
				Owner = null;
				shouldDissolve = true;
				ServerTrace.Record(ModelName, _instance, "Dissolve", new { }, before, Snapshot());
				return true;
			}

			if (Owner == member)
			{
				Owner = SelectNextOwner(isActive);
				ownerChanged = true;
			}

			_members.Remove(member);
			ServerTrace.Record(ModelName, _instance, "RemoveMember", new { }, before, Snapshot());
			return true;
		}

		public void RemoveUnchecked(TMember member)
		{
			if (member == null) return;
			_members.Remove(member);
			if (Owner == member) Owner = null;
		}

		public bool Dissolve()
		{
			if (Dissolved) return false;
			var before = Snapshot();
			Dissolved = true;
			Owner = null;
			ServerTrace.Record(ModelName, _instance, "Dissolve", new { }, before, Snapshot());
			return true;
		}
	}
}
