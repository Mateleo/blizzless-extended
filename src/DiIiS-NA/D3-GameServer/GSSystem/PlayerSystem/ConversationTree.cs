using System;
using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.MPQ.FileFormats;

namespace DiIiS_NA.GameServer.GSSystem.PlayerSystem
{
	internal static class ConversationTree
	{
		private const int Condition = 1, Pick = 4, Presence = 6;

		// Most conditions name no variable: the scripts that decided them are not in the 2.8.0 data. They count as false, so that
		// the branch meant for the usual case plays. A talk with nothing but conditions plays as if they held.
		// A Presence node asks whether its speaker is there, and has its lines in TrueNodes and FalseNodes, never in ChildNodes.
		public static List<ConversationTreeNode> Resolve(DiIiS_NA.Core.MPQ.FileFormats.Conversation conversation, Func<Speaker, bool> isPresent)
		{
			var nodes = conversation.RootTreeNodes ?? new List<ConversationTreeNode>();
			if (!nodes.Any(HasCondition)) return nodes;
			var lines = Walk(nodes, isPresent, false);
			return lines.Count > 0 ? lines : Walk(nodes, isPresent, true);
		}

		public static ConversationTreeNode PickLine(IEnumerable<ConversationTreeNode> choices) =>
			RandomHelper.RandomItem(choices, choice => choice.Weight);

		// The lines a resolved node can come to.
		public static IEnumerable<ConversationTreeNode> LinesOf(ConversationTreeNode node) => node.ConvNodeType == Pick ? node.ChildNodes : [node];

		public static bool IsPick(ConversationTreeNode node) => node.ConvNodeType == Pick;

		private static bool HasCondition(ConversationTreeNode node) =>
			node.ConvNodeType is Condition or Presence || node.ConvNodeType == Pick && node.ChildNodes?.Any(HasCondition) == true;

		private static List<ConversationTreeNode> Walk(IEnumerable<ConversationTreeNode> nodes, Func<Speaker, bool> isPresent, bool unknownHolds)
		{
			var lines = new List<ConversationTreeNode>();
			foreach (var node in nodes)
				if (node.ConvNodeType is Condition or Presence)
				{
					var holds = node.ConvNodeType == Presence ? isPresent(node.LineSpeaker) : Holds(node, unknownHolds);
					lines.AddRange(Walk(holds ? node.TrueNodes : node.FalseNodes, isPresent, unknownHolds));
				}
				else if (HasCondition(node))
				{
					var choices = node.ChildNodes.Select(child => (child.Weight, Lines: Walk(new[] { child }, isPresent, unknownHolds)))
						.Where(choice => choice.Lines.Count > 0).ToArray();
					if (choices.Length > 0) lines.AddRange(RandomHelper.RandomItem(choices, choice => choice.Weight).Lines);
				}
				else
					lines.Add(node);
			return lines;
		}

		// No conversation of the data sets a variable: each is 0.
		private static bool Holds(ConversationTreeNode node, bool unknownHolds) => node.GBIDConvVarCheck == -1 ? unknownHolds : node.ConvVarCheckOp switch
		{
			TypeConv.EqualTo => 0 == node.ConvVarCheckVal,
			TypeConv.LessThan => 0 < node.ConvVarCheckVal,
			TypeConv.GreaterThan => 0 > node.ConvVarCheckVal,
			TypeConv.LessThanOrEqualTo => 0 <= node.ConvVarCheckVal,
			TypeConv.GreaterThanOrEqualTo => 0 >= node.ConvVarCheckVal,
			TypeConv.NotEqualTo => 0 != node.ConvVarCheckVal,
			_ => unknownHolds
		};
	}
}
