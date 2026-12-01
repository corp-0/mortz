using Godot;

namespace Mortz.Client.Views;

[GlobalClass]
public partial class KillingSpreeTier : Resource
{
    [Export(PropertyHint.Range, "1,8,1")]
    public int MaxAfterimages { get; set; } = 3;

    [Export(PropertyHint.Range, "0.02,0.2,0.005")]
    public float TrailInterval { get; set; } = 0.07f;

    [Export(PropertyHint.Range, "0.05,1.0,0.01")]
    public float TrailLifetime { get; set; } = 0.25f;

    [Export(PropertyHint.Range, "0.0,1.0,0.01")]
    public float TrailOpacity { get; set; } = 0.68f;

    [Export(PropertyHint.Range, "0.1,0.6,0.01")]
    public float GlintDuration { get; set; } = 0.32f;

    [Export(PropertyHint.Range, "0.2,3.0,0.05")]
    public float GlintPause { get; set; } = 0.75f;

    [Export(PropertyHint.Range, "0.01,0.5,0.01")]
    public float GlintSize { get; set; } = 0.14f;
}
