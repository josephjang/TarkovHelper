using System.IO;

namespace TarkovDBEditor.Services;

/// <summary>
/// Finds the icon file of an item. The icons are in <c>wiki_data/icons</c> beside the open
/// database, which is where a data refresh puts them.
/// </summary>
internal static class ItemIconFile
{
    private static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".gif", ".webp" };

    /// <summary>
    /// The path of the first file that exists for the item, in the order of
    /// <see cref="Extensions"/>, or null for an empty id or an item without a file.
    /// </summary>
    public static string? Find(string? itemId)
    {
        if (string.IsNullOrEmpty(itemId))
            return null;

        var databaseDir = Path.GetDirectoryName(DatabaseService.Instance.DatabasePath) ?? "";
        var iconDir = Path.Combine(databaseDir, "wiki_data", "icons");

        return Extensions
            .Select(extension => Path.Combine(iconDir, itemId + extension))
            .FirstOrDefault(File.Exists);
    }
}
