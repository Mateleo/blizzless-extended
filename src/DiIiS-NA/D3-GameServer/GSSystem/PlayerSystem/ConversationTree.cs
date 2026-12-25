using System.Collections.Generic;
using System.Linq;
using DiIiS_NA.Core.Helpers.Math;
using DiIiS_NA.Core.MPQ.FileFormats;

namespace DiIiS_NA.GameServer.GSSystem.PlayerSystem
{
	internal static class ConversationTree
	{
		private const int Condition = 1, Pick = 4;

		// Most conditions name no variable: the scripts that decided them are not in the 2.8.0 data. They count as false, so that
		// the branch meant for the usual case plays. A talk with nothing but conditions plays as if they held.
		public static List<ConversationTreeNode> Resolve(DiIiS_NA.Core.MPQ.FileFormats.Conversation conversation)
		{
			var nodes = conversation.RootTreeNodes ?? new List<ConversationTreeNode>();
			if (!nodes.Any(HasCondition)) return nodes;
			var lines = Walk(nodes, false);
			return lines.Count > 0 ? lines : Walk(nodes, true);
		}

		public static ConversationTreeNode PickLine(IEnumerable<ConversationTreeNode> choices) =>
			RandomHelper.RandomItem(choices, choice => choice.Weight);

		private static bool HasCondition(ConversationTreeNode node) =>
			node.ConvNodeType == Condition || node.ConvNodeType == Pick && node.ChildNodes?.Any(HasCondition) == true;

		private static List<ConversationTreeNode> Walk(IEnumerable<ConversationTreeNode> nodes, bool unknownHolds)
		{
			var lines = new List<ConversationTreeNode>();
			foreach (var node in nodes)
				if (node.ConvNodeType == Condition)
					lines.AddRange(Walk(Holds(node, unknownHolds) ? node.TrueNodes : node.FalseNodes, unknownHolds));
				else if (HasCondition(node))
				{
					var choices = node.ChildNodes.Select(child => (child.Weight, Lines: Walk(new[] { child }, unknownHolds)))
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
