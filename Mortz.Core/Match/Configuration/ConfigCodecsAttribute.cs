using Mortz.Core.Match.Configuration;

[assembly: ConfigCodecs(typeof(MatchConfig))]

namespace Mortz.Core.Match.Configuration;

[AttributeUsage(AttributeTargets.Assembly)]
public class ConfigCodecsAttribute(Type root) : Attribute
{
    public Type Root { get; } = root;
}
