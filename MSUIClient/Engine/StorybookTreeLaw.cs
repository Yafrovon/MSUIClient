using System.Numerics;

namespace MSUIClient.Engine;

/// <summary>
/// Storybook's proportions. The client's trees are fifteen times as tall as a person, so from the
/// ground a wood is a wall and there is no sky. In the study they are three times as tall.
/// </summary>
public static class StorybookTreeLaw
{
    /// <summary>Across and up. The trunk keeps more of its width than the tree of its height, because
    /// the real trunk is still what you bump into.</summary>
    public static Vector2 Size(float small) =>
        Vector2.Lerp(Vector2.One, new Vector2(.46f, .36f), Math.Clamp(small, 0f, 1f));

    // Words that hold "tree" or "pine" by accident, and what belongs to a tree without being one.
    private static readonly string[] Hidden = ["silverpine", "street", "spine"];
    private static readonly string[] Not = ["stump", "log", "house", "hut", "root", "cone", "banner", "bush", "branch",
        "sign", "spawner", "spewer", "spore", "rocktreebroken"];
    private static readonly string[] Trees = ["tree", "pine", "palm", "peaksfir", "duskwoodcs"];

    /// <summary>Told by the model's name. storybook-lens-check holds it against the whole model index.</summary>
    public static bool IsTree(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path.Replace('\\', '/')).ToLowerInvariant();
        foreach (string word in Hidden) name = name.Replace(word, "");
        return !Not.Any(name.Contains) && Trees.Any(name.Contains);
    }
}
