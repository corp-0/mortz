namespace Mortz.Protocol.Net.Roster;

[NetRow]
public readonly partial record struct PlayerAppearance(byte Helmet, byte Body, ArmorColor ArmorColor)
{
    public const int HELMET_COUNT = 25;
    public const int BODY_COUNT = 25;
    public static readonly int ARMOR_COLOR_COUNT = Enum.GetValues<ArmorColor>().Length;

    public bool IsValid() =>
        Helmet < HELMET_COUNT && Body < BODY_COUNT && Enum.IsDefined(ArmorColor);
}
