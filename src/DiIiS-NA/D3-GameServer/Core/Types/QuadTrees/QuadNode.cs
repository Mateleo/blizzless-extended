using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;

namespace DiIiS_NA.GameServer.Core.Types.QuadTrees
{
	internal sealed class QuadEntry
	{
		public readonly WorldObject Object;
		public RectangleF Bounds;
		public QuadNode Node;

		public QuadEntry(WorldObject @object, RectangleF bounds)
		{
			Object = @object;
			Bounds = bounds;
		}
	}

	public class QuadNode
	{
		public QuadNode Parent { get; internal set; }

		private readonly QuadNode[] _nodes = new QuadNode[4];

		public ReadOnlyCollection<QuadNode> Nodes;

		public QuadNode this[Direction direction]
		{
			get
			{
				switch (direction)
				{
					case Direction.NorthWest:
						return _nodes[0];
					case Direction.NorthEast:
						return _nodes[1];
					case Direction.SouthWest:
						return _nodes[2];
					case Direction.SouthEast:
						return _nodes[3];
					default:
						return null;
				}
			}
			set
			{
				switch (direction)
				{
					case Direction.NorthWest:
						_nodes[0] = value;
						break;
					case Direction.NorthEast:
						_nodes[1] = value;
						break;
					case Direction.SouthWest:
						_nodes[2] = value;
						break;
					case Direction.SouthEast:
						_nodes[3] = value;
						break;
				}
				if (value != null)
					value.Parent = this;
			}
		}

		internal readonly Dictionary<uint, QuadEntry> ContainedObjects = new();

		public RectangleF Bounds { get; internal set; }

		public QuadNode(RectangleF bounds)
		{
			Bounds = bounds;
			Nodes = new ReadOnlyCollection<QuadNode>(_nodes);
		}

		public QuadNode(double x, double y, double width, double height)
			: this(new RectangleF((float)x, (float)y, (float)width, (float)height))
		{ }

		public bool HasChildNodes()
		{
			return _nodes[0] != null;
		}
	}
}
