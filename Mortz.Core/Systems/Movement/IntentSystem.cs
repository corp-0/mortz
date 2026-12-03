using System.Collections.Immutable;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;
using Mortz.Core.Systems.Server.Input;

namespace Mortz.Core.Systems.Movement;

[System(Stage.INPUT, typeof(InputDrainSystem), Predicted = true)]
internal sealed class IntentSystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity body, InputFrame frame) in stage.World.Query<InputFrame>())
        {
            if (!stage.IsSubject(body))
                continue;
            body.Set(new InputAck(frame.LastSeq));
            if (body.Has<Dead>())
            {
                ClearIntents(body);
                continue;
            }

            InputButtons held = body.Get<HeldButtons>().Value;
            InputButtons edgeBase = held.Except(frame.Pressed);
            body.Set(new MoveIntent(frame.Applied.MoveDir));
            body.Set(new HeldDirection(frame.Applied.HeldDir));
            body.Toggle<JumpPressed>(IsPressed(frame.Applied, edgeBase, InputButtons.JUMP));
            body.Toggle<DashPressed>(IsPressed(frame.Applied, edgeBase, InputButtons.DASH));
            body.Toggle<ParryPressed>(IsPressed(frame.Applied, edgeBase, InputButtons.PARRY));
            if (IsPressed(frame.Applied, edgeBase, InputButtons.ROPE))
                body.Set(new RopePressed(frame.Applied.Aim));
            else
                body.RemoveIfPresent<RopePressed>();
            SetWeaponOrders(body, frame, held);
            body.Set(new HeldButtons(frame.Raw.Buttons));
            body.Set(new Aim(frame.Raw.Aim));
        }
    }

    private static bool IsPressed(PlayerInput input, InputButtons edgeBase, InputButtons button) =>
        input.Buttons.HasFlag(button) && !edgeBase.HasFlag(button);

    private static void SetWeaponOrders(Entity body, InputFrame frame, InputButtons held)
    {
        ImmutableArray<WeaponOrder>.Builder? orders = null;
        InputButtons previous = held;
        foreach (ConsumedInput consumed in frame.Consumed)
        {
            InputButtons pressed = consumed.Input.Buttons.Only(InputButtons.FIRE | InputButtons.RELOAD).Except(previous);
            if (pressed != InputButtons.NONE)
            {
                orders ??= ImmutableArray.CreateBuilder<WeaponOrder>();
                orders.Add(new WeaponOrder(consumed.Seq, consumed.Input.Aim, pressed));
            }

            previous = consumed.Input.Buttons;
        }

        if (orders is null)
        {
            body.RemoveIfPresent<WeaponOrders>();
            return;
        }

        body.Set(new WeaponOrders(orders.ToImmutable()));
    }

    private static void ClearIntents(Entity body)
    {
        body.RemoveIfPresent<MoveIntent>();
        body.RemoveIfPresent<HeldDirection>();
        body.RemoveIfPresent<JumpPressed>();
        body.RemoveIfPresent<DashPressed>();
        body.RemoveIfPresent<ParryPressed>();
        body.RemoveIfPresent<RopePressed>();
        body.RemoveIfPresent<WeaponOrders>();
    }
}
