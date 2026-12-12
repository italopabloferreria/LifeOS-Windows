namespace Plano2027.Core;

public static class UserProfile
{
    public static string WritablePath(string path)
    {
        if (!Path.IsPathFullyQualified(path))
            throw new IOException("Escolha um caminho absoluto para os dados do LifeOS.");
        string full = Path.GetFullPath(path);
        string app = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        if (full.Equals(app,StringComparison.OrdinalIgnoreCase) ||
            full.StartsWith(app + Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new IOException("Escolha uma pasta de dados fora da instalação do LifeOS.");
        return full;
    }

    // O canal público não procura config.json, temas nem bancos das prévias.
    public static string PublicDirectory(string roaming) =>
        WritablePath(Path.Combine(roaming,"LifeOS","Caderno"));

    public static string OpenDirectory()
    {
        var test = Environment.GetEnvironmentVariable("PLANO2027_TEST_PROFILE");
        if (!string.IsNullOrWhiteSpace(test)) return WritablePath(test);
        return PublicDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
    }
}
