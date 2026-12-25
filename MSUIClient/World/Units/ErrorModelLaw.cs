namespace MSUIClient.World.Units;

/// <summary>
/// A unit or gameobject whose model file cannot be read is shown as the client's own error cube
/// instead of vanishing. A file that reads but holds nothing to draw (invisible triggers) is not an
/// error and stays invisible.
/// </summary>
public static class ErrorModelLaw
{
    public const string ModelPath = @"Spells\ErrorCube.m2";

    public static bool FailedToLoad(byte[]? file) => file is null || file.Length < 4 ||
        file[0] != 'M' || file[1] != 'D' || file[2] != '2' || file[3] != '0';
}
