using DiIiS_NA.GameServer.Core.Types.Math;
using System.Drawing;

namespace DiIiS_NA.GameServer.Core.Types.Misc
{
	public struct Circle
	{
		public Vector2F Center;

		public float Radius;

		public Circle(Vector2F position, float radius)
		{
			Center = position;
			Radius = radius;
		}

		public Circle(float x, float y, float radius)
			: this(new Vector2F(x, y), radius)
		{ }

		public bool Intersects(Rectangle rectangle)
		{
			float closestX = Clamp(Center.X, (float)rectangle.Left, (float)rectangle.Right);
			float closestY = Clamp(Center.Y, (float)rectangle.Top, (float)rectangle.Bottom);

			float distanceX = Center.X - closestX;
			float distanceY = Center.Y - closestY;

			float distanceSquared = (distanceX * distanceX) + (distanceY * distanceY);
			return distanceSquared < (Radius * Radius);
		}

		public bool Intersects(RectangleF rectangle)
		{
			float closestX = Clamp(Center.X, (float)rectangle.Left, (float)rectangle.Right);
			float closestY = Clamp(Center.Y, (float)rectangle.Top, (float)rectangle.Bottom);

			float distanceX = Center.X - closestX;
			float distanceY = Center.Y - closestY;

			float distanceSquared = (distanceX * distanceX) + (distanceY * distanceY);
			return distanceSquared < (Radius * Radius);
		}

		public static float Clamp(float value, float min, float max)
		{
			value = (value > max) ? max : value;
			value = (value < min) ? min : value;
			return value;
		}
	}
}
