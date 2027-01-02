using DiIiS_NA.GameServer.Core.Types.Math;

namespace DiIiS_NA.GameServer.GSSystem.ActorSystem.Movement
{
	// Why an actor's position changed other than by walking. Test harnesses listen to tell a real teleport or a power's
	// movement from a walk that went wrong; nothing listens in production.
	public enum MoveCause
	{
		Teleport,
		World,
		WithHero,
		CatchUp,
		Power,
	}

	public static class MovementEvents
	{
		public static System.Action<Actor, Vector3D, Vector3D, MoveCause> Observer;

		// An actor is about to be shown to a hero under this client id. Ids are used again, so the id alone doesn't say who it is.
		public static System.Action<PlayerSystem.Player, Actor, uint> Shown;

		public static void Note(Actor actor, Vector3D from, Vector3D to, MoveCause cause) => Observer?.Invoke(actor, from, to, cause);
	}
}
