using System.Collections.Immutable;
using Mortz.Core.Components;
using Mortz.Core.Ecs;
using Mortz.Core.Sim;

namespace Mortz.Core.Systems.Server.Input;

[System(Stage.INPUT, FedOnClient = true)]
internal sealed class InputDrainSystem : ISystem
{
    private const InputButtons CARRIED_BUTTONS =
        InputButtons.LEFT | InputButtons.RIGHT | InputButtons.JUMP | InputButtons.DASH |
        InputButtons.ROPE | InputButtons.UP | InputButtons.DOWN | InputButtons.PARRY;

    public void Run(StageContext stage)
    {
        foreach ((Entity body, Entity _) in stage.World.Relations<Owner>())
        {
            if (body.TryGet(out InputInbox inbox))
                Admit(body, inbox);
            if (body.Has<SpawnRequested>())
                continue;
            RefillToken(body);
            Drain(body);
        }
    }

    private static void Admit(Entity body, InputInbox inbox)
    {
        int floor = body.Find<InputAck>()?.Seq ?? -1;
        int tokens = body.Find<InputTokens>()?.Count ?? SimConfig.INPUT_BURST_SEQS;
        ImmutableArray<ConsumedInput> backlog = body.Find<InputBacklog>()?.Pending ?? [];
        List<ConsumedInput> pending = [.. backlog];
        foreach (ConsumedInput arrived in inbox.Inputs)
        {
            if (arrived.Seq <= floor)
                continue;
            int slot = FindSlot(pending, arrived.Seq);
            if (slot < pending.Count && pending[slot].Seq == arrived.Seq)
            {
                pending[slot] = arrived;
                continue;
            }

            if (tokens == 0)
                continue;
            tokens--;
            pending.Insert(slot, arrived);
        }

        body.Remove<InputInbox>();
        body.Set(new InputTokens(tokens));
        body.Set(new InputBacklog([.. pending]));
    }

    private static int FindSlot(List<ConsumedInput> pending, int seq)
    {
        int slot = 0;
        while (slot < pending.Count && pending[slot].Seq < seq)
        {
            slot++;
        }

        return slot;
    }

    private static void RefillToken(Entity body)
    {
        int tokens = body.Find<InputTokens>()?.Count ?? SimConfig.INPUT_BURST_SEQS;
        body.Set(new InputTokens(Math.Min(SimConfig.INPUT_BURST_SEQS, tokens + 1)));
    }

    private static void Drain(Entity body)
    {
        ImmutableArray<ConsumedInput> pending = body.Find<InputBacklog>()?.Pending ?? [];
        PlayerInput previous = body.Find<InputFrame>()?.Raw ?? default;
        if (pending.IsEmpty)
        {
            int ack = body.Find<InputAck>()?.Seq ?? -1;
            body.Set(new InputFrame(previous, previous, InputButtons.NONE, ack, []));
            body.RemoveIfPresent<InputBacklog>();
            return;
        }

        ImmutableArray<ConsumedInput>.Builder consumed = ImmutableArray.CreateBuilder<ConsumedInput>();
        InputButtons before = previous.Buttons;
        InputButtons pressed = InputButtons.NONE;
        InputButtons carried = InputButtons.NONE;
        byte? carriedRopeAim = null;
        int next = 0;
        if (pending.Length > SimConfig.MAX_INPUTS_PER_TICK)
        {
            PlayerInput skipped = pending[0].Input;
            if (skipped.Rope && !before.HasFlag(InputButtons.ROPE))
                carriedRopeAim = skipped.Aim;
            carried = skipped.Buttons.Only(CARRIED_BUTTONS);
            pressed |= skipped.Buttons.Except(before);
            before = skipped.Buttons;
            consumed.Add(pending[0]);
            next = 1;
        }

        ConsumedInput applied = pending[next];
        pressed |= applied.Input.Buttons.Except(before);
        consumed.Add(applied);
        PlayerInput merged = new(applied.Input.Buttons | carried, carriedRopeAim ?? applied.Input.Aim);
        body.Set(new InputFrame(merged, applied.Input, pressed, applied.Seq, consumed.ToImmutable()));

        ImmutableArray<ConsumedInput> rest = pending.RemoveRange(0, next + 1);
        if (rest.IsEmpty)
            body.RemoveIfPresent<InputBacklog>();
        else
            body.Set(new InputBacklog(rest));
    }
}
