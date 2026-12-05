using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SpotifyController.Core.Configuration;
using SpotifyController.Core.Exceptions;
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

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private string ManifestText() => File.ReadAllText(Path.Combine(Folder, ContactPhotoStore.ManifestFileName));

    [Fact]
    public void ListsContactsInManifestOrder()
    {
        var store = CreateStore("""{ "kit ♡": "kit.png", "Alex": "alex.png" }""");

        Assert.Equal(["kit ♡", "Alex"], store.List().Select(c => c.Name));
    }

    [Fact]
    public void AddsAPhotoAndFindsItBySender()
    {
        var store = CreateStore("""{ "kit ♡": "kit.png" }""");

        var added = store.Add("  Alex ✨ ", Png);

        Assert.Equal("Alex ✨", added.Name);
        Assert.Matches("^contact-[0-9a-f]{8}\\.png$", added.FileName);
        Assert.Equal(added.FileName, store.FindPhoto("alex"));
        Assert.NotNull(store.Resolve(added.FileName));
        Assert.Contains("Alex ✨", ManifestText());
        Assert.Equal(["kit ♡", "Alex ✨"], store.List().Select(c => c.Name));
    }

    [Fact]
    public void AddingAMatchingNameReplacesThePhotoAndDeletesTheOldFile()
    {
        var store = CreateStore("""{ "kit ♡": "kit.png" }""");

        var added = store.Add("Kit ❤️", Png);

        Assert.Single(store.List());
        Assert.Equal("Kit ❤️", store.List()[0].Name);
        Assert.Equal(added.FileName, store.FindPhoto("kit ♡"));
        Assert.False(File.Exists(Path.Combine(Folder, "kit.png")));
    }

    [Theory]
    [InlineData("♡ ♡")]
    [InlineData("   ")]
    public void RefusesANameWithoutLetters(string name)
    {
        var store = CreateStore("{}");

        Assert.Throws<ContactPhotoException>(() => store.Add(name, Png));
    }

    [Fact]
    public void RefusesSomethingThatIsNotAPicture()
    {
        var store = CreateStore("{}");

        Assert.Throws<ContactPhotoException>(() => store.Add("Alex", "<svg></svg>"u8.ToArray()));
    }

    [Fact]
    public void RenamesKeepingThePhoto()
    {
        var store = CreateStore("""{ "kit ♡": "kit.png", "Alex": "alex.png" }""");

        Assert.True(store.Rename("kit ♡", "Kitty"));

        Assert.Equal("kit.png", store.FindPhoto("kitty"));
        Assert.Null(store.FindPhoto("kit"));
        Assert.False(store.Rename("nobody", "Someone"));
        Assert.Throws<ContactPhotoException>(() => store.Rename("Kitty", "alex"));
    }

    [Fact]
    public void RemovesAContactAndItsPhoto()
    {
        var store = CreateStore("""{ "kit ♡": "kit.png" }""");

        Assert.True(store.Remove("kit ♡"));

        Assert.Empty(store.List());
        Assert.False(File.Exists(Path.Combine(Folder, "kit.png")));
        Assert.False(store.Remove("kit ♡"));
    }

    [Fact]
    public void RecognizesPicturesByTheirFirstBytes()
    {
        Assert.Equal(".png", ContactPhotoStore.ImageExtension(Png));
        Assert.Equal(".jpg", ContactPhotoStore.ImageExtension(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }));
        Assert.Equal(".webp", ContactPhotoStore.ImageExtension("RIFF\0\0\0\0WEBPVP8 "u8));
        Assert.Null(ContactPhotoStore.ImageExtension("GIF89a"u8));
    }
}
