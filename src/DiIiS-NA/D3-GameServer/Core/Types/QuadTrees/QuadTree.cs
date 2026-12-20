using DiIiS_NA.GameServer.Core.Types.Misc;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using System;
using System.Collections.Generic;
using System.Drawing;

namespace DiIiS_NA.GameServer.Core.Types.QuadTrees
{
	// The position index of a world's scenes and actors.
	// Players move on the network threads while powers, teleports and the game tick move and query on others, and
	// re-indexing an object splits and merges the nodes around it: every access holds _sync (#190).
	// It is a leaf lock: nothing is called under it that takes another one, except the object's own for its bounds.
	public class QuadTree
	{
		private readonly object _sync = new();

		public Size MinimumLeafSize { get; private set; }

		public int MaximumObjectsPerLeaf { get; private set; }

		public QuadNode RootNode { get; private set; }

		private readonly Dictionary<WorldObject, QuadEntry> _entries = new();

		public QuadTree(Size minimumLeafSize, int maximumObjectsPerLeaf)
		{
			RootNode = null;
			MinimumLeafSize = minimumLeafSize;
			MaximumObjectsPerLeaf = maximumObjectsPerLeaf;
		}

		public void Insert(WorldObject @object)
		{
			lock (_sync)
			{
				if (_entries.ContainsKey(@object)) return;
				@object.PositionChanged += ObjectPositionChanged;
				try
				{
					InsertEntry(new QuadEntry(@object, @object.Bounds));
				}
				catch
				{
					@object.PositionChanged -= ObjectPositionChanged;
					throw;
				}
			}
		}

		private void InsertEntry(QuadEntry entry)
		{
			if (RootNode == null)
			{
				var rootSize = new Size((int)System.Math.Ceiling((double)(entry.Bounds.Width / MinimumLeafSize.Width)),
										(int)System.Math.Ceiling((double)(entry.Bounds.Height / MinimumLeafSize.Height)));

				double multiplier = System.Math.Max(rootSize.Width, rootSize.Height);
				rootSize = new Size((int)MinimumLeafSize.Width * (int)multiplier, (int)MinimumLeafSize.Height * (int)multiplier);
				var center = new PointF(entry.Bounds.X + entry.Bounds.Width / 2,
									   entry.Bounds.Y + entry.Bounds.Height / 2);
				var rootOrigin = new PointF(center.X - rootSize.Width / 2, center.Y - rootSize.Height / 2);

				RootNode = new QuadNode(new RectangleF(rootOrigin, rootSize));
			}
			int cycle = 0;
			while (!RootNode.Bounds.Contains(entry.Bounds))
			{
				ExpandRoot(entry.Bounds);
				cycle++;
				if (cycle > 5) break;
			}

			InsertNodeObject(RootNode, entry);
		}

		public List<T> Query<T>(RectangleF bounds, bool includeHierarchy = false) where T : WorldObject
		{
			var results = new List<T>();
			lock (_sync)
			{
				if (RootNode != null)
					Query(bounds, RootNode, results, includeHierarchy);
			}
			return results;
		}

		public List<T> Query<T>(Circle proximity, bool includeHierarchy = false) where T : WorldObject
		{
			var results = new List<T>();
			lock (_sync)
			{
				if (RootNode != null)
					Query(proximity, RootNode, results, includeHierarchy);
			}
			return results;
		}

		private void Query<T>(RectangleF bounds, QuadNode node, List<T> results, bool includeHierarchy = false) where T : WorldObject
		{
			if (node == null) return;
			if (!bounds.IntersectsWith(node.Bounds))
				return;

			foreach (var (_, entry) in node.ContainedObjects)
			{
				var @object = entry.Object;
				if (!includeHierarchy)
					if (!(@object is T)) continue;
					else
					if (!(@object is T) && !@object.GetType().IsSubclassOf(typeof(T))) continue;

				if (bounds.IntersectsWith(entry.Bounds))
					results.Add(@object as T);
			}

			foreach (QuadNode childNode in node.Nodes)
			{
				Query(bounds, childNode, results);
			}
		}

		private void Query<T>(Circle proximity, QuadNode node, List<T> results, bool includeHierarchy = false) where T : WorldObject
		{
			if (node == null) return;
			if (!proximity.Intersects(node.Bounds))
				return;

			foreach (var (_, entry) in node.ContainedObjects)
			{
				var @object = entry.Object;
				if (!includeHierarchy)
					if (!(@object is T)) continue;
					else
					if (!(@object is T) && !@object.GetType().IsSubclassOf(typeof(T))) continue;

				if (proximity.Intersects(entry.Bounds))
					results.Add(@object as T);
			}

			foreach (QuadNode childNode in node.Nodes)
			{
				Query(proximity, childNode, results);
			}
		}

		private void ExpandRoot(RectangleF newChildBounds)
		{
			bool isNorth = RootNode.Bounds.Y < newChildBounds.Y;
			bool isWest = RootNode.Bounds.X < newChildBounds.X;

			Direction rootDirection = isNorth
										  ? (isWest ? Direction.NorthWest : Direction.NorthEast)
										  : (isWest ? Direction.SouthWest : Direction.SouthEast);

			double newX = (rootDirection == Direction.NorthWest || rootDirection == Direction.SouthWest)
							  ? RootNode.Bounds.X
							  : RootNode.Bounds.X - RootNode.Bounds.Width;
			double newY = (rootDirection == Direction.NorthWest || rootDirection == Direction.NorthEast)
							  ? RootNode.Bounds.Y
							  : RootNode.Bounds.Y - RootNode.Bounds.Height;

			var newRootBounds = new RectangleF((float)newX, (float)newY, RootNode.Bounds.Width * 2f, RootNode.Bounds.Height * 2f);
			var newRoot = new QuadNode(newRootBounds);

			SetupChildNodes(newRoot);
			newRoot[rootDirection] = RootNode;
			RootNode = newRoot;
		}

		private void InsertNodeObject(QuadNode node, QuadEntry entry, int recursionLimit = 0)
		{
			if (!node.Bounds.Contains(entry.Bounds))
				throw new Exception(
					"QuadTree:InsertNodeObject(): This should not happen, child does not fit within node bounds");
			recursionLimit++;
			if (recursionLimit >= 20) return;
			if (!node.HasChildNodes() && node.ContainedObjects.Count + 1 > MaximumObjectsPerLeaf)
			{
				SetupChildNodes(node);

				var childObjects = new List<QuadEntry>(node.ContainedObjects.Values);
				var childrenToRelocate = new List<QuadEntry>();

				foreach (QuadEntry childObject in childObjects)
				{
					foreach (QuadNode childNode in node.Nodes)
					{
						if (childNode == null)
							continue;

						if (childNode.Bounds.Contains(childObject.Bounds))
						{
							childrenToRelocate.Add(childObject);
						}
					}
				}

				foreach (QuadEntry childObject in childrenToRelocate)
				{
					RemoveObjectFromNode(childObject);
					InsertNodeObject(node, childObject, recursionLimit);
				}
			}

			foreach (QuadNode childNode in node.Nodes)
			{
				if (childNode == null)
					continue;

				if (!childNode.Bounds.Contains(entry.Bounds))
					continue;

				InsertNodeObject(childNode, entry, recursionLimit);
				return;
			}

			AddObjectToNode(node, entry);
		}

		private void RemoveObjectFromNode(QuadEntry entry)
		{
			entry.Node.ContainedObjects.Remove(entry.Object.GlobalID);
			_entries.Remove(entry.Object);
			entry.Node = null;
		}

		private void AddObjectToNode(QuadNode node, QuadEntry entry)
		{
			node.ContainedObjects.TryAdd(entry.Object.GlobalID, entry);
			_entries[entry.Object] = entry;
			entry.Node = node;
		}

		private void ObjectPositionChanged(object sender, EventArgs e)
		{
			if (sender is not WorldObject @object) return;
			lock (_sync)
			{
				if (!_entries.TryGetValue(@object, out var entry)) return;

				var bounds = @object.Bounds;
				var node = entry.Node;
				if (node.Bounds.Contains(bounds) && !node.HasChildNodes())
				{
					entry.Bounds = bounds;
					return;
				}

				RemoveObjectFromNode(entry);
				entry.Bounds = bounds;
				InsertEntry(entry);
				if (node.Parent != null)
					CheckChildNodes(node.Parent);
			}
		}

		private void SetupChildNodes(QuadNode node)
		{
			if (MinimumLeafSize.Width > node.Bounds.Width / 2 || MinimumLeafSize.Height > node.Bounds.Height / 2)
				return;

			node[Direction.NorthWest] = new QuadNode(node.Bounds.X, node.Bounds.Y, node.Bounds.Width / 2, node.Bounds.Height / 2);
			node[Direction.NorthEast] = new QuadNode(node.Bounds.X + node.Bounds.Width / 2, node.Bounds.Y, node.Bounds.Width / 2, node.Bounds.Height / 2);
			node[Direction.SouthWest] = new QuadNode(node.Bounds.X, node.Bounds.Y + node.Bounds.Height / 2, node.Bounds.Width / 2, node.Bounds.Height / 2);
			node[Direction.SouthEast] = new QuadNode(node.Bounds.X + node.Bounds.Width / 2, node.Bounds.Y + node.Bounds.Height / 2, node.Bounds.Width / 2, node.Bounds.Height / 2);
		}

		public void Remove(WorldObject @object)
		{
			lock (_sync)
			{
				if (!_entries.TryGetValue(@object, out var entry))
					throw new KeyNotFoundException("QuadTree:Remove() - Object not found in dictionary for removal.");

				@object.PositionChanged -= ObjectPositionChanged;
				QuadNode containingNode = entry.Node;
				RemoveObjectFromNode(entry);

				if (containingNode.Parent != null)
					CheckChildNodes(containingNode.Parent);
			}
		}

		private void CheckChildNodes(QuadNode node)
		{
			if (GetTotalObjectCount(node) > MaximumObjectsPerLeaf) return;

			List<QuadEntry> subChildObjects = GetChildObjects(node);

			foreach (QuadEntry childObject in subChildObjects)
			{
				if (childObject.Node == node) continue;

				RemoveObjectFromNode(childObject);
				AddObjectToNode(node, childObject);
			}

			if (node[Direction.NorthWest] != null)
			{
				node[Direction.NorthWest].Parent = null;
				node[Direction.NorthWest] = null;
			}

			if (node[Direction.NorthEast] != null)
			{
				node[Direction.NorthEast].Parent = null;
				node[Direction.NorthEast] = null;
			}

			if (node[Direction.SouthWest] != null)
			{
				node[Direction.SouthWest].Parent = null;
				node[Direction.SouthWest] = null;
			}

			if (node[Direction.SouthEast] != null)
			{
				node[Direction.SouthEast].Parent = null;
				node[Direction.SouthEast] = null;
			}

			if (node.Parent != null)
				CheckChildNodes(node.Parent);
			else
			{
				int numQuadrantsWithObjects = 0;
				QuadNode nodeWithObjects = null;

				foreach (QuadNode childNode in node.Nodes)
				{
					if (childNode == null || GetTotalObjectCount(childNode) <= 0) continue;

					numQuadrantsWithObjects++;
					nodeWithObjects = childNode;
					if (numQuadrantsWithObjects > 1) break;
				}

				if (numQuadrantsWithObjects == 1)
				{
					foreach (QuadNode childNode in node.Nodes)
					{
						if (childNode != nodeWithObjects)
							childNode.Parent = null;
					}

					RootNode = nodeWithObjects;
				}
			}
		}

		private List<QuadEntry> GetChildObjects(QuadNode node, int recursionLimit = 0)
		{
			var results = new List<QuadEntry>();
			results.AddRange(node.ContainedObjects.Values);

			recursionLimit++;
			if (recursionLimit >= 20) return results;

			foreach (QuadNode childNode in node.Nodes)
			{
				if (childNode != null)
					results.AddRange(GetChildObjects(childNode, recursionLimit));
			}
			return results;
		}

		public int GetTotalObjectCount()
		{
			lock (_sync)
				return RootNode == null ? 0 : GetTotalObjectCount(RootNode);
		}

		private int GetTotalObjectCount(QuadNode node, int recursionLimit = 0)
		{
			int count = node.ContainedObjects.Count;
			recursionLimit++;
			if (recursionLimit >= 20) return count;
			foreach (QuadNode childNode in node.Nodes)
			{
				if (childNode != null)
				{
					count += GetTotalObjectCount(childNode, recursionLimit);
				}
			}
			return count;
		}

		public int GetQuadNodeCount()
		{
			lock (_sync)
				return RootNode == null ? 0 : GetQuadNodeCount(RootNode, 1);
		}

		private int GetQuadNodeCount(QuadNode node, int count)
		{
			if (node == null) return count;

			foreach (QuadNode childNode in node.Nodes)
			{
				if (childNode != null)
					count++;
			}
			return count;
		}

		public List<QuadNode> GetAllNodes()
		{
			var results = new List<QuadNode>();

			lock (_sync)
			{
				if (RootNode != null)
				{
					results.Add(RootNode);
					GetChildNodes(RootNode, results);
				}
			}

			return results;
		}

		private void GetChildNodes(QuadNode node, ICollection<QuadNode> results)
		{
			int cycle = 0;
			foreach (QuadNode childNode in node.Nodes)
			{
				if (childNode == null)
					continue;

				if (cycle >= 100) break;

				results.Add(childNode);
				GetChildNodes(childNode, results);
			}
		}
	}

	public enum Direction : int
	{
		NorthWest = 0,
		NorthEast = 1,
		SouthWest = 2,
		SouthEast = 3
	}
}
