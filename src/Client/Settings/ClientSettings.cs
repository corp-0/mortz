using Mortz.Client.Logging;
using Mortz.Client.Servers;
using Mortz.Content;
using Mortz.Core.Components;
using Mortz.Core.Identity;
using Mortz.Protocol.Net.Names;
using Serilog;

namespace Mortz.Client.Settings;

/// <summary>Player identity and saved servers.</summary>
public sealed class ClientSettings(string userDataDirectory)
{
    private static readonly ILogger _log = MortzLog.For("client");

    private const string FILE_NAME = "profile.toml";

    private readonly string _path = Path.Combine(userDataDirectory, FILE_NAME);

    public string PlayerName { get; set; } = "";
    public Appearance? SelectedAppearance { get; set; }
    public List<FavoriteServer> Favorites { get; private set; } = [];

    public bool HasIdentity =>
        PlayerNameSanitizer.Sanitize(PlayerName).Length > 0 &&
        SelectedAppearance is { } selected && AppearanceLimits.Allows(selected);

    public Appearance Appearance =>
        SelectedAppearance is { } selected && AppearanceLimits.Allows(selected) ? selected : default;

    public ClientSettings() : this(MortzUserData.Resolve()) { }

    public static ClientSettings Load() => Load(MortzUserData.Resolve());

    public static ClientSettings Load(string userDataDirectory, string? initialName = null)
    {
        ClientSettings settings = new(userDataDirectory);
        if (!File.Exists(settings._path))
        {
            settings.PlayerName = PlayerNameSanitizer.Sanitize(initialName ?? "");
            return settings;
        }
        try
        {
            settings.Read(File.ReadAllText(settings._path));
            return settings;
        }
        catch (Exception exception)
        {
            _log.Error(exception, "unreadable {Path}, starting fresh", settings._path);
            return new ClientSettings(userDataDirectory)
            {
                PlayerName = PlayerNameSanitizer.Sanitize(initialName ?? ""),
            };
        }
    }

    public void Save()
    {
        try
        {
            string? directory = Path.GetDirectoryName(_path);
            if (directory != null)
                Directory.CreateDirectory(directory);
            string temporaryPath = _path + ".tmp";
            File.WriteAllText(temporaryPath, Write());
            File.Move(temporaryPath, _path, true);
        }
        catch (Exception exception)
        {
            _log.Error(exception, "failed to write {Path}", _path);
        }
    }

    public void SetIdentity(string name, Appearance appearance)
    {
        PlayerName = PlayerNameSanitizer.Sanitize(name);
        SelectedAppearance = AppearanceLimits.Allows(appearance) ? appearance : null;
        Save();
    }

    public void SetFavorites(IEnumerable<FavoriteServer> favorites)
    {
        Favorites = favorites.ToList();
        Save();
    }

    private void Read(string text)
    {
        ContentReadResult<ClientProfile> result = TomlModel.Read<ClientProfile>(text, _path);
        if (result.Value is not ClientProfile profile)
            throw new InvalidDataException(string.Join("; ", result.Diagnostics.Select(x => x.Message)));

        foreach (ContentDiagnostic diagnostic in result.Diagnostics)
        {
            _log.Warning("{Diagnostic}", diagnostic);
        }

        PlayerName = profile.PlayerName;
        SelectedAppearance = ReadAppearance(profile.SelectedAppearance);
        Favorites = [.. profile.Favorites];
    }

    private string Write() => TomlModel.Write(new ClientProfile
    {
        PlayerName = PlayerName,
        SelectedAppearance = WriteAppearance(SelectedAppearance),
        Favorites = [.. Favorites],
    });

    private static Appearance? ReadAppearance(ProfileAppearance? saved)
    {
        if (saved == null)
            return null;
        if (!IsByte(saved.Helmet) || !IsByte(saved.Body) || !IsByte(saved.ArmorColor))
            return null;
        return new Appearance((byte)saved.Helmet, (byte)saved.Body, (ArmorColor)saved.ArmorColor);
    }

    private static ProfileAppearance? WriteAppearance(Appearance? appearance)
    {
        if (appearance is not Appearance chosen)
            return null;
        return new ProfileAppearance
        {
            Helmet = chosen.Helmet,
            Body = chosen.Body,
            ArmorColor = (int)chosen.ArmorColor,
        };
    }

    private static bool IsByte(int value) => value is >= 0 and <= byte.MaxValue;
}

[TomlModel]
internal sealed class ClientProfile
{
    public string PlayerName { get; set; } = "";
    public ProfileAppearance? SelectedAppearance { get; set; }
    public FavoriteServer[] Favorites { get; set; } = [];
}

[TomlModel]
internal sealed class ProfileAppearance
{
    public int Helmet { get; set; }
    public int Body { get; set; }
    public int ArmorColor { get; set; }
}
