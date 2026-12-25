using System.Numerics;
using MSUIClient.World.Collision;

namespace MSUIClient.World.Doodads;

/// <summary>Collision answers for a body near props and server objects.</summary>
public sealed partial class DoodadRenderer
{
    /// <summary>A placed prop inside the box whose faces <paramref name="solid"/> was built without.</summary>
    public bool HasUnsolidProp(Vector3 min, Vector3 max, CollisionWorld? solid)
    {
        foreach (var (model, instances) in _byModel)
        {
            if (model.CollisionTriangles.Length < 3) continue;
            foreach (Instance instance in instances)
                if (instance.DynamicGuid == 0 && !instance.LiveCollision && !instance.CosmeticOnly &&
                    Meets(instance.WorldMin, instance.WorldMax, min, max) &&
                    solid?.HoldsPlacement(instance.Path, instance.Transform.Translation) != true)
                    return true;
        }
        return false;
    }

    /// <summary>
    /// The faces of owner-keyed objects inside the box, at their current place: the volume
    /// counterpart of <see cref="TryRaycastDynamicCollision"/>.
    /// </summary>
    public void GatherDynamicCollision(Vector3 min, Vector3 max, Predicate<ulong> accept, List<SolidFace> into)
    {
        foreach ((ulong key, var entry) in _dynamicByKey)
        {
            Instance instance = entry.Instance;
            Vector3[] triangles = entry.Model.CollisionTriangles;
            if (triangles.Length < 3 || !Meets(instance.WorldMin, instance.WorldMax, min, max) || !accept(key))
                continue;
            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                var face = new SolidFace(
                    Vector3.Transform(triangles[i], instance.Transform),
                    Vector3.Transform(triangles[i + 1], instance.Transform),
                    Vector3.Transform(triangles[i + 2], instance.Transform), triangle: -1);
                if (Meets(face.Min, face.Max, min, max)) into.Add(face);
            }
        }
    }

    private static bool Meets(Vector3 aMin, Vector3 aMax, Vector3 bMin, Vector3 bMax) =>
        aMin.X <= bMax.X && aMax.X >= bMin.X && aMin.Y <= bMax.Y && aMax.Y >= bMin.Y &&
        aMin.Z <= bMax.Z && aMax.Z >= bMin.Z;
}
