using Mortz.Core.Chat;
using Mortz.Core.Commands;
using Mortz.Core.Components;
using Mortz.Core.Ecs;

namespace Mortz.Core.Systems.Server.Chat;

[System(Stage.COMMAND)]
internal sealed class ChatSystem : ISystem
{
    public void Run(StageContext stage)
    {
        foreach ((Entity command, SetTyping typing) in stage.World.Query<SetTyping>())
        {
            command.GetTarget<Issuer>().Toggle<Typing>(typing.IsTyping);
        }

        foreach ((Entity command, SendChat chat) in stage.World.Query<SendChat>())
        {
            if (!ChatTextSanitizer.TrySanitize(chat.Text, out string text, out ChatRejectReason reason))
            {
                command.Set(new Refused(DescribeRejection(reason)));
                continue;
            }

            Entity line = stage.World.Spawn();
            line.Set(new Transient());
            line.Set(new Said(text));
            line.Relate<Speaker>(command.GetTarget<Issuer>());
        }

        foreach ((Entity command, RollDice _) in stage.World.Query<RollDice>())
        {
            Entity session = stage.World.GetSingle<Session>().Entity;
            ulong state = session.Find<DiceState>()?.Value ?? 0;
            (int value, ulong next) = DiceRoll.Roll(state);
            session.Set(new DiceState(next));
            Entity roll = stage.World.Spawn();
            roll.Set(new Transient());
            roll.Set(new Rolled(value));
            roll.Relate<Speaker>(command.GetTarget<Issuer>());
        }
    }

    private static string DescribeRejection(ChatRejectReason reason) => reason switch
    {
        ChatRejectReason.COMMAND => "Unknown or invalid command.",
        ChatRejectReason.TOO_LONG => $"Messages are limited to {ChatLimits.MAX_BYTES} UTF-8 bytes.",
        _ => "Message is empty.",
    };
}
