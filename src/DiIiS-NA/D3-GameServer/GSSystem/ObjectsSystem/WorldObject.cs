using DiIiS_NA.GameServer.Core.Types.Math;
using DiIiS_NA.GameServer.GSSystem.ActorSystem;
using DiIiS_NA.GameServer.GSSystem.MapSystem;
using DiIiS_NA.GameServer.GSSystem.PlayerSystem;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DiIiS_NA.GameServer.GSSystem.ObjectsSystem
{
	public abstract class WorldObject : DynamicObject, IRevealable, IDisposable
	{
		/// <summary>
		/// The world object belongs to.
		/// </summary>
		public World World { get; set; }

		protected Vector3D _position;
		private RectangleF _bounds;
		private readonly object _positionSync = new();

		/// <summary>
		/// The position of the object.
		/// </summary>
		public Vector3D Position
		{
			get => _position;
			set
			{
				// Together, so that two threads moving the object can't leave the bounds of one move with the
				// position of the other (#190). The event is raised outside: it takes the quad-tree's lock.
				lock (_positionSync)
				{
					_position = value;
					if (value == null) return;
					_bounds = new RectangleF(value.X, value.Y, Size.Width, Size.Height);
				}
				var handler = PositionChanged;
				if (handler != null) handler(this, EventArgs.Empty);
			}
		}

		/// <summary>
		/// Event handler for position-change.
		/// </summary>
		public event EventHandler PositionChanged;

		/// <summary>
		/// Size of the object.
		/// </summary>
		public Size Size { get; protected set; }

		/// <summary>
		/// Automatically calculated bounds for object used by QuadTree.
		/// </summary>
		public RectangleF Bounds
		{
			get { lock (_positionSync) return _bounds; }
		}

		/// <summary>
		/// Scale of the object.
		/// </summary>
		public float Scale { get; set; }

		public Vector3D RotationAxis { get; set; }

		public float RotationW { get; set; }

		/// <summary>
		/// Creates a new world object.
		/// </summary>
		/// <param name="world">The world object belongs to.</param>
		/// <param name="dynamicID">The dynamicId of the object.</param>
		protected WorldObject(World world, uint dynamicID)
			: base(dynamicID)
		{
			if (world == null) return;
			//if (dynamicID == 0)
			//this.DynamicID = world.NewActorID;
			World = world;
			//this.World.StartTracking(this); // track the object.
			RotationAxis = new Vector3D(); 
			_position = new Vector3D();
		}

		/// <summary>
		/// Reveals the object to given player.
		/// </summary>
		/// <param name="player">The player to reveal the object.</param>
		/// <returns>true if the object was revealed or false if the object was already revealed.</returns>
		/// <remarks>
		/// Holds the game's reveal gate for the whole reveal, overrides included, so an unreveal on
		/// another thread cannot remove the object while the override still sends messages that use its
		/// dynamic id.
		/// </remarks>
		public bool Reveal(Player player)
		{
			lock (player.RevealSync)
				return OnReveal(player);
		}

		/// <summary>Reveals the object under the game's reveal gate (see <see cref="Reveal"/>).</summary>
		protected abstract bool OnReveal(Player player);

		/// <summary>
		/// Unreveals the object to given plaer.
		/// </summary>
		/// <param name="player">The player to unreveal the object.</param>
		/// <returns>true if the object was unrevealed or false if the object wasn't already revealed.</returns>
		public bool Unreveal(Player player)
		{
			lock (player.RevealSync)
				return OnUnreveal(player);
		}

		/// <summary>Unreveals the object under the game's reveal gate (see <see cref="Reveal"/>).</summary>
		protected abstract bool OnUnreveal(Player player);

		/// <summary>
		/// Makes the object leave the world and then destroys it.
		/// </summary>
		public override void Destroy()
		{
			try
			{
				if (this is Actor actor)
					if (World != null)
						World.Leave(actor);

				//this.World.EndTracking(this);
			}
			catch { }
			World = null;
		}


		public void Dispose()
		{
			Destroy();
		}
	}
}
