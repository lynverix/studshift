using System.Text.RegularExpressions;

namespace Studshift.Core.Roblox;

/// <summary>
/// Censors rude words in names that reach Roblox. It cannot see what a picture shows: textures.html
/// still has to be reviewed before uploading.
/// </summary>
public static partial class NameFilter
{
    public static string Clean(string name) => Rude().Replace(name, m => new string('*', m.Length));

    // Only words that are not part of ordinary ones ("cock" would hit "cockpit").
    [GeneratedRegex("fuck|shit|bitch|cunt|nigg(?:a|er)|faggot|retard|whore|slut|porn|hentai|penis|vagina", RegexOptions.IgnoreCase)]
    private static partial Regex Rude();
}
