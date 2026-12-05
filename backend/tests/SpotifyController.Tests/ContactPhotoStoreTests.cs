using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Infrastructure.Phone;
using Xunit;

namespace SpotifyController.Tests;

/// <summary>
/// Covers matching senders to photos by name, and that only listed photos can be served.
/// </summary>
public sealed class ContactPhotoStoreTests : IDisposable
{
    private readonly string Folder = Path.Combine(Path.GetTempPath(), "contact-photos-" + Guid.NewGuid().ToString("N"));

    public ContactPhotoStoreTests()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllBytes(Path.Combine(Folder, "kit.png"), [0x89, 0x50, 0x4E, 0x47]);
        File.WriteAllText(Path.Combine(Folder, "secret.txt"), "not a photo");
    }

    public void Dispose() => Directory.Delete(Folder, recursive: true);

    private ContactPhotoStore CreateStore(string manifestJson)
    {
        File.WriteAllText(Path.Combine(Folder, ContactPhotoStore.ManifestFileName), manifestJson);
        return new ContactPhotoStore(
            Options.Create(new PhoneOptions { ContactPhotosDirectory = Folder }),
            NullLogger<ContactPhotoStore>.Instance);
    }

    [Theory]
    [InlineData("kit ♡")]
    [InlineData("kit ♥")]
    [InlineData("Kit ❤️")]
    [InlineData("KIT")]
    public void MatchesNamesIgnoringCaseAndSymbols(string title)
    {
        var store = CreateStore("""{ "kit ♡": "kit.png" }""");

        Assert.Equal("kit.png", store.FindPhoto(title));
    }

    [Theory]
    [InlineData("kitty")]
    [InlineData("Alex")]
    [InlineData("♡")]
    [InlineData("")]
    public void DoesNotMatchOtherNames(string title)
    {
        var store = CreateStore("""{ "kit ♡": "kit.png" }""");

        Assert.Null(store.FindPhoto(title));
    }

    [Fact]
    public void ResolvesAListedPhoto()
    {
        var store = CreateStore("""{ "kit ♡": "kit.png" }""");

        var photo = store.Resolve("kit.png");

        Assert.NotNull(photo);
        Assert.Equal("image/png", photo!.Value.ContentType);
        Assert.Equal(Path.Combine(Folder, "kit.png"), photo.Value.Path);
    }

    [Theory]
    [InlineData("secret.txt")]
    [InlineData("../kit.png")]
    [InlineData("missing.png")]
    public void ResolvesNothingElse(string fileName)
    {
        var store = CreateStore("""{ "kit ♡": "kit.png", "x": "../kit.png", "y": "secret.txt" }""");

        Assert.Null(store.Resolve(fileName));
    }

    [Fact]
    public void ToleratesAMissingOrBrokenManifest()
    {
        var store = CreateStore("not json");
        Assert.Null(store.FindPhoto("kit"));

        File.Delete(Path.Combine(Folder, ContactPhotoStore.ManifestFileName));
        Assert.Null(store.FindPhoto("kit"));
    }

    [Fact]
    public void PicksUpManifestChangesWithoutARestart()
    {
        var store = CreateStore("{}");
        Assert.Null(store.FindPhoto("kit"));

        var manifest = Path.Combine(Folder, ContactPhotoStore.ManifestFileName);
        File.WriteAllText(manifest, """{ "kit ♡": "kit.png" }""");
        File.SetLastWriteTimeUtc(manifest, DateTime.UtcNow.AddSeconds(5));

        Assert.Equal("kit.png", store.FindPhoto("kit"));
    }

    [Theory]
    [InlineData("kit ♡", "kit")]
    [InlineData("Ｍａａ", "maa")]
    [InlineData("José 2", "josé2")]
    public void NormalizesNames(string name, string expected)
    {
        Assert.Equal(expected, ContactPhotoStore.NormalizeName(name));
    }
}
