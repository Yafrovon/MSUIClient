namespace MSUIClient.Engine.UI;

/// <summary>What hides a unit from the mouse. A building or a hill does so with its collision.
/// A prop (a fence, a tree) does so only where its solid part is drawn, because its collision is
/// a rough hull that also fills the gaps one can see through.</summary>
public static class PickOcclusionLaw
{
    /// <summary>Collision sources carry the file name of the model they came from, some with
    /// "#id" after it.</summary>
    public static bool IsProp(string collisionSource)
    {
        int mark = collisionSource.IndexOf('#');
        string file = mark < 0 ? collisionSource : collisionSource[..mark];
        return file.EndsWith(".m2", StringComparison.OrdinalIgnoreCase) ||
            file.EndsWith(".mdx", StringComparison.OrdinalIgnoreCase) ||
            file.EndsWith(".mdl", StringComparison.OrdinalIgnoreCase);
    }
}
