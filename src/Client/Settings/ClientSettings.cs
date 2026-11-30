using Mortz.Client.Logging;
using Mortz.Client.Servers;
using Mortz.Content;
using Mortz.Core.Sim;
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
    public int? SelectedHelmetStyle { get; set; }
    public int? SelectedBodyStyle { get; set; }
    public int? SelectedArmorColor { get; set; }
    public List<FavoriteServer> Favorites { get; private set; } = [];

    public bool HasIdentity =>
        PlayerNameSanitizer.Sanitize(PlayerName).Length > 0 && IsValidAppearanceStyle(SelectedHelmetStyle);

    public int HelmetStyle => ValidChoice(SelectedHelmetStyle, SimConfig.APPEARANCE_STYLE_COUNT);
    public int BodyStyle => ValidChoice(SelectedBodyStyle, SimConfig.APPEARANCE_STYLE_COUNT);
    public int ArmorColor => ValidChoice(SelectedArmorColor, ArmorColorStates.Count);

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

    public void SetAppearance(string name, int helmetStyle, int bodyStyle, int armorColor)
    {
        PlayerName = PlayerNameSanitizer.Sanitize(name);
        SelectedHelmetStyle = IsValidChoice(helmetStyle, SimConfig.APPEARANCE_STYLE_COUNT) ? helmetStyle : null;
        SelectedBodyStyle = IsValidChoice(bodyStyle, SimConfig.APPEARANCE_STYLE_COUNT) ? bodyStyle : 0;
        SelectedArmorColor = IsValidChoice(armorColor, ArmorColorStates.Count) ? armorColor : 0;
        Save();
    }

    public static bool IsValidAppearanceStyle(int? style) =>
        style is >= 0 and < SimConfig.APPEARANCE_STYLE_COUNT;

    private static int ValidChoice(int? choice, int count) =>
        choice.HasValue && choice.Value >= 0 && choice.Value < count ? choice.Value : 0;

    private static bool IsValidChoice(int choice, int count) => choice >= 0 && choice < count;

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
        SelectedHelmetStyle = profile.SelectedHelmetStyle;
        SelectedBodyStyle = profile.SelectedBodyStyle;
        SelectedArmorColor = profile.SelectedArmorColor;
        Favorites = [.. profile.Favorites];
    }

    private string Write() => TomlModel.Write(new ClientProfile
    {
        PlayerName = PlayerName,
        SelectedHelmetStyle = SelectedHelmetStyle,
        SelectedBodyStyle = SelectedBodyStyle,
        SelectedArmorColor = SelectedArmorColor,
        Favorites = [.. Favorites],
    });
}

[TomlModel]
internal sealed class ClientProfile
{
    public string PlayerName { get; set; } = "";
    public int? SelectedHelmetStyle { get; set; }
    public int? SelectedBodyStyle { get; set; }
    public int? SelectedArmorColor { get; set; }
    public FavoriteServer[] Favorites { get; set; } = [];
}
