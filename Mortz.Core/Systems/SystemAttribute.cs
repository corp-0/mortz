namespace Mortz.Core.Systems;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
internal sealed class SystemAttribute(Stage stage, params Type[] dependsOn) : Attribute
{
    public Stage Stage { get; } = stage;
    public Type[] DependsOn { get; } = dependsOn;
    public bool Predicted { get; init; }
    public bool FedOnClient { get; init; }
}
