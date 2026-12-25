using System.Numerics;

namespace MSUIClient.Player;

/// <summary>What a moving deck does to the body standing on it, apart from the body's own steps.</summary>
public sealed partial class CharacterController
{
    /// <summary>
    /// The deck took the body along. A fall measures its height on the deck, so its start goes along.
    /// </summary>
    public void CarryTo(Vector3 world)
    {
        _arcLaunchZ = LiftRiderLaw.CarryFallStart(_arcLaunchZ, Position.Z, world.Z) ?? _arcLaunchZ;
        Position = world;
    }

    /// <summary>Something held the body back while its deck moved on: it falls from rest where it is.</summary>
    public void FallOffDeck()
    {
        Transport = null;
        _lastSupportZ = null;
        if (!Grounded) return;
        Grounded = false;
        Velocity.Z = 0f;
        FallTimeMs = 0f;
        BeginArc(Vector3.Zero, 0f, Position.Z);
    }
}
