namespace MSUIClient.Engine.UI;

/// <summary>Who gets a "has come online" line from the guild under 1.12's Guild Member Alert.</summary>
public static class GuildPresenceLaw
{
    public static bool Announces(bool alert, bool self, bool friend, bool ignored) =>
        alert && !self && !friend && !ignored;
}
