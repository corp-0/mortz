using Godot;

namespace Mortz.Client.Views;

public partial class SpriteMirror : Node2D
{
    private static readonly StringName _frameGrid = "frame_grid";

    [Export] private ShaderMaterial _material = null!;
    [Export] private PlayerRigLayers _layers = PlayerRigLayers.ALL;

    private readonly List<Sprite2D> _sources = [];
    private readonly List<Sprite2D> _copies = [];

    public void Attach(PlayerRig rig)
    {
        foreach (Sprite2D source in rig.GetLayers(_layers))
        {
            ShaderMaterial material = (ShaderMaterial)_material.Duplicate();
            material.SetShaderParameter(_frameGrid, new Vector2(source.Hframes, source.Vframes));
            Sprite2D copy = new()
            {
                Material = material,
                TextureFilter = source.TextureFilter,
            };
            AddChild(copy);
            _sources.Add(source);
            _copies.Add(copy);
        }
    }

    public void Follow()
    {
        for (int i = 0; i < _copies.Count; i++)
        {
            Sprite2D source = _sources[i];
            Sprite2D copy = _copies[i];
            copy.Texture = source.Texture;
            copy.Hframes = source.Hframes;
            copy.Vframes = source.Vframes;
            copy.Frame = source.Frame;
            copy.FlipH = source.FlipH;
            copy.FlipV = source.FlipV;
            copy.Visible = source.IsVisibleInTree();
            copy.GlobalTransform = source.GlobalTransform;
        }
    }

    public void SetShaderParameter(StringName parameter, Variant value)
    {
        foreach (Sprite2D copy in _copies)
        {
            ((ShaderMaterial)copy.Material).SetShaderParameter(parameter, value);
        }
    }
}
