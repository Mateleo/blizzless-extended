using DiIiS_NA.GameServer.Core.Types.Misc;
using DiIiS_NA.GameServer.GSSystem.ObjectsSystem;
using System;
using System.Collections.Generic;
using System.Drawing;

namespace DiIiS_NA.GameServer.Core.Types.QuadTrees
{
	/// <summary>
	/// The position index of a world's scenes and actors.
	/// </summary>
	/// <remarks>
	/// Players move on the network threads while powers, teleports and the game tick move and query on others, and
	/// re-indexing an object splits and merges the nodes around it: every access holds <see cref="_sync"/> (#190).
	/// It is a leaf lock: nothing is called under it that takes another one, except the object's own for its bounds.
	/// </remarks>
	public class QuadTree
	{
		private readonly object _sync = new();

		/// <summary>
		/// The smallest size a leaf will split into.
		/// </summary>
		public Size MinimumLeafSize { get; private set; }

		/// <summary>
		/// Maximum number of objects per left before it's forced to split into sub-quadrans.
		/// </summary>
		public int MaximumObjectsPerLeaf { get; private set; }

		/// <summary>
		/// The root QuadNode.
		/// </summary>
		public QuadNode RootNode { get; private set; }

		/// <summary>
		/// Lookup dictionary mapping objects to their entry, which knows its node.
		/// </summary>
		private readonly Dictionary<WorldObject, QuadEntry> _entries = new();

		/// <summary>
		/// Creates a new QuadTree.
		/// </summary>
		/// <param name="minimumLeafSize">The smallest size a leaf will split into.</param>
		/// <param name="maximumObjectsPerLeaf">Maximum number of objects per left before it's forced to split into sub-quadrans.</param>
		public QuadTree(Size minimumLeafSize, int maximumObjectsPerLeaf)
		{
			RootNode = null;
			MinimumLeafSize = minimumLeafSize;
			MaximumObjectsPerLeaf = maximumObjectsPerLeaf;
		}

		/// <summary>
		/// Inserts a new object.
		/// </summary>
		/// <param name="object">The object to be inserted.</param>
		public void Insert(WorldObject @object)
		{
			lock (_sync)
			{
				if (_entries.ContainsKey(@object)) return;
				// Listen before reading the bounds, so a move that comes in meanwhile is not missed: it waits for the lock.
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
			if (RootNode == null) // create a new root-node if it does not exist yet.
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
			// if root-node's bounds does not contain object, expand the root.
			{
				ExpandRoot(entry.Bounds);
				cycle++;
				if (cycle > 5) break;
			}

			InsertNodeObject(RootNode, entry); // insert the object to rootNode.
		}

		/// <summary>
		/// Returns list of objects with type T in given bounds.
		/// </summary>
		/// <typeparam name="T">Type of object to query for.</typeparam>
		/// <param name="bounds">The bounds for query.</param>
		/// <returns>Returns list of objects.</returns>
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

		/// <summary>
		/// Queries given bounds for node for object type T.
		/// </summary>
		/// <typeparam name="T">The objects to look for.</typeparam>
		/// <param name="bounds">The bounds.</param>
		/// <param name="node">The node to queryy.</param>
		/// <param name="results">The objects found.</param>
		private void Query<T>(RectangleF bounds, QuadNode node, List<T> results, bool includeHierarchy = false) where T : WorldObject
		{
			if (node == null) return;
			if (!bounds.IntersectsWith(node.Bounds))
				return; // if given bounds does not intersect with given node return.

			foreach (var (_, entry) in node.ContainedObjects) // loop through objects contained in node.
			{
				var @object = entry.Object;
				if (!includeHierarchy)
					if (!(@object is T)) continue; // if object is not in given type, skip it.
					else
					if (!(@object is T) && !@object.GetType().IsSubclassOf(typeof(T))) continue; // if object is not in given type, skip it.

				if (bounds.IntersectsWith(entry.Bounds))
					// if object's bounds intersects our given bounds, add it to results list.
					results.Add(@object as T);
			}

			foreach (QuadNode childNode in node.Nodes) // query child-nodes too.
			{
				Query(bounds, childNode, results);
			}
		}

		private void Query<T>(Circle proximity, QuadNode node, List<T> results, bool includeHierarchy = false) where T : WorldObject
		{
			if (node == null) return;
			if (!proximity.Intersects(node.Bounds))
				return; // if given proximity circle does not intersect with given node return.

			foreach (var (_, entry) in node.ContainedObjects) // loop through objects contained in node.
			{
				var @object = entry.Object;
				if (!includeHierarchy)
					if (!(@object is T)) continue; // if object is not in given type, skip it.
					else
					if (!(@object is T) && !@object.GetType().IsSubclassOf(typeof(T))) continue; // if object is not in given type, skip it.

				if (proximity.Intersects(entry.Bounds))
					// if object's bounds intersects our given proximity circle, add it to results list.
					results.Add(@object as T);
			}

			foreach (QuadNode childNode in node.Nodes) // query child-nodes too.
			{
				Query(proximity, childNode, results);
			}
		}

		/// <summary>
		/// Expands the root node bounds.
		/// </summary>
		/// <param name="newChildBounds"></param>
		private void ExpandRoot(RectangleF newChildBounds)
		{
			bool isNorth = RootNode.Bounds.Y < newChildBounds.Y;
			bool isWest = RootNode.Bounds.X < newChildBounds.X;

			Direction rootDirection = isNorth // find the direction.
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

		/// <summary>
		/// Inserts object to given node or either one of it's childs.
		/// </summary>
		/// <param name="node">The node.</param>
		/// <param name="entry">The entry to be inserted.</param>
		private void InsertNodeObject(QuadNode node, QuadEntry entry, int recursionLimit = 0)
		{
			if (!node.Bounds.Contains(entry.Bounds))
				throw new Exception(
					"QuadTree:InsertNodeObject(): This should not happen, child does not fit within node bounds");
			recursionLimit++;
			if (recursionLimit >= 20) return;
			// If there's no child-nodes and when new object is insertedi if node's object count will be bigger then MaximumObjectsPerLeaf, force a split.
			if (!node.HasChildNodes() && node.ContainedObjects.Count + 1 > MaximumObjectsPerLeaf)
			{
				SetupChildNodes(node);

				var childObjects = new List<QuadEntry>(node.ContainedObjects.Values); // node's child objects.
				var childrenToRelocate = new List<QuadEntry>(); // child object to be relocated.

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

				foreach (QuadEntry childObject in childrenToRelocate) // relocate the child objects we marked.
				{
					RemoveObjectFromNode(childObject);
					InsertNodeObject(node, childObject, recursionLimit);
				}
			}

			// Find a child-node that the object can be inserted.
			foreach (QuadNode childNode in node.Nodes)
			{
				if (childNode == null)
					continue;

				if (!childNode.Bounds.Contains(entry.Bounds))
					continue;

				InsertNodeObject(childNode, entry, recursionLimit);
				return;
			}

			AddObjectToNode(node, entry); // add the object to current node.
		}

		/// <summary>
		/// Removes a given entry from its node.
		/// </summary>
		/// <param name="entry">The entry to remove.</param>
		private void RemoveObjectFromNode(QuadEntry entry)
		{
			entry.Node.ContainedObjects.Remove(entry.Object.GlobalID);
			_entries.Remove(entry.Object);
			entry.Node = null;
		}

		/// <summary>
		/// Adds an entry to a given node.
		/// </summary>
		/// <param name="node"></param>
		/// <param name="entry"></param>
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
				// Not in here any more: it was removed on another thread after its position was set.
				if (!_entries.TryGetValue(@object, out var entry)) return;

				// The latest bounds, which may be newer than the move that raised this event.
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

		/// <summary>
		/// Creates childs nodes for a given node.
		/// </summary>
		/// <param name="node">The node.</param>
		private void SetupChildNodes(QuadNode node)
		{
			if (MinimumLeafSize.Width > node.Bounds.Width / 2 || MinimumLeafSize.Height > node.Bounds.Height / 2)
				// make sure we obey MinimumLeafSize.
				return;

			node[Direction.NorthWest] = new QuadNode(node.Bounds.X, node.Bounds.Y, node.Bounds.Width / 2, node.Bounds.Height / 2);
			node[Direction.NorthEast] = new QuadNode(node.Bounds.X + node.Bounds.Width / 2, node.Bounds.Y, node.Bounds.Width / 2, node.Bounds.Height / 2);
			node[Direction.SouthWest] = new QuadNode(node.Bounds.X, node.Bounds.Y + node.Bounds.Height / 2, node.Bounds.Width / 2, node.Bounds.Height / 2);
			node[Direction.SouthEast] = new QuadNode(node.Bounds.X + node.Bounds.Width / 2, node.Bounds.Y + node.Bounds.Height / 2, node.Bounds.Width / 2, node.Bounds.Height / 2);
		}

		/// <summary>
		/// Removes object from it's node.
		/// </summary>
		/// <param name="object">The object to remove.</param>
		public void Remove(WorldObject @object)
		{
			lock (_sync)
			{
				if (!_entries.TryGetValue(@object, out var entry))
					throw new KeyNotFoundException("QuadTree:Remove() - Object not found in dictionary for removal.");

				@object.PositionChanged -= ObjectPositionChanged;
				QuadNode containingNode = entry.Node;
				RemoveObjectFromNode(entry); // remove it.

				if (containingNode.Parent != null)
					CheckChildNodes(containingNode.Parent); // check all child nodes of parent.
			}
		}

		/// <summary>
		/// Checks child nodes of the node.
		/// </summary>
		/// <param name="node">The parent node.</param>
		private void CheckChildNodes(QuadNode node)
		{
			if (GetTotalObjectCount(node) > MaximumObjectsPerLeaf) return;

			// Move child objects into this node, and delete sub nodes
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
				// Its the root node, see if we're down to one quadrant, with none in local storage - if so, ditch the other three.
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
				// if we have only one quadrand with objects, make it the new rootNode.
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

		/// <summary>
		/// Returns objects for given node, including the one in it's child-node.s
		/// </summary>
		/// <param name="node">The node.</param>
		/// <returns>The contained object list.</returns>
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

		/// <summary>
		/// Returns total object count.
		/// </summary>
		/// <returns>The count of objects.</returns>
		public int GetTotalObjectCount()
		{
			lock (_sync)
				return RootNode == null ? 0 : GetTotalObjectCount(RootNode);
		}

		/// <summary>
		/// Returns contained object count for given node - including it's child-nodes.
		/// </summary>
		/// <param name="node">The node.</param>
		/// <returns>The count of objects.</returns>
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

		/// <summary>
		/// Returns total node count.
		/// </summary>
		/// <returns>The count of nodes.</returns>
		public int GetQuadNodeCount()
		{
			lock (_sync)
				return RootNode == null ? 0 : GetQuadNodeCount(RootNode, 1);
		}

		/// <summary>
		/// Returns node count for given node including it's childs.
		/// </summary>
		/// <param name="node">The node</param>
		/// <param name="count">Starting value for count.</param>
		/// <returns>The counf on nodes.</returns>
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

		/// <summary>
		/// Returns list of all nodes.
		/// </summary>
		/// <returns>List of all nodes.</returns>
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

		/// <summary>
		/// Adds all child-nodes to given results collection.
		/// </summary>
		/// <param name="node">The node.</param>
		/// <param name="results">The list to add.</param>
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

	/// <summary>
	/// Node directions.
	/// </summary>
	public enum Direction : int
	{
		NorthWest = 0,
		NorthEast = 1,
		SouthWest = 2,
		SouthEast = 3
	}
}
