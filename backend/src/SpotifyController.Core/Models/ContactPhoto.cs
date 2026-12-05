namespace SpotifyController.Core.Models;

/// <summary>
/// One contact photo: the name it's shown for, and its file in the photo folder.
/// </summary>
public sealed record ContactPhoto
{
    /// <summary>The contact's name as saved on the phone, e.g. "kit ♡".</summary>
    public string Name { get; init; } = "";

    /// <summary>The photo's file name, served at <c>/api/phone/contacts/{FileName}</c>.</summary>
    public string FileName { get; init; } = "";
}
