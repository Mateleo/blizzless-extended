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
		public World World { get; set; }

		protected Vector3D _position;
		private RectangleF _bounds;

		public Vector3D Position
		{
			get => _position;
			set
			{
				// Together, so that two threads moving the object can't leave the bounds of one move with the
				// position of the other (#190). Nothing else locks world objects, and the event is raised outside
				// the lock because it takes the quad-tree's.
				lock (this)
				{
					_position = value;
					if (value == null) return;
					_bounds = new RectangleF(value.X, value.Y, Size.Width, Size.Height);
				}
				var handler = PositionChanged;
				if (handler != null) handler(this, EventArgs.Empty);
			}
		}

		public event EventHandler PositionChanged;

		public Size Size { get; protected set; }

		public RectangleF Bounds
		{
			get { lock (this) return _bounds; }
		}

		public float Scale { get; set; }

		public Vector3D RotationAxis { get; set; }

		public float RotationW { get; set; }

		protected WorldObject(World world, uint dynamicID)
			: base(dynamicID)
		{
			if (world == null) return;
			World = world;
			RotationAxis = new Vector3D();
			_position = new Vector3D();
		}

		public bool Reveal(Player player)
		{
			lock (player.RevealSync)
				return OnReveal(player);
		}

		protected abstract bool OnReveal(Player player);

		public bool Unreveal(Player player)
		{
			lock (player.RevealSync)
				return OnUnreveal(player);
		}

		protected abstract bool OnUnreveal(Player player);

		public override void Destroy()
		{
			try
			{
				if (this is Actor actor)
					if (World != null)
						World.Leave(actor);

			}
			catch { }
			// A reveal on another thread reads World throughout; it must not vanish halfway.
			lock (World?.Game?.RevealSync ?? this)
				World = null;
		}

		public void Dispose()
		{
			Destroy();
		}
	}
}
