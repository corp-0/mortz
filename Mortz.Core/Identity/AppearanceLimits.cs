using Mortz.Core.Components;

namespace Mortz.Core.Identity;

public static class AppearanceLimits
{
    public const int HELMET_COUNT = 25;
    public const int BODY_COUNT = 25;
    public static readonly int ArmorColorCount = Enum.GetValues<ArmorColor>().Length;

    public static bool Allows(Appearance appearance) =>
        appearance is { Helmet: < HELMET_COUNT, Body: < BODY_COUNT } && Enum.IsDefined(appearance.ArmorColor);
}
