using March7thHoney.Database.Avatar;
using March7thHoney.Internationalization;

namespace March7thHoney.Command.Command.Cmd;

[CommandInfo("build", "Game.Command.Build.Desc", "Game.Command.Build.Usage", permission: CommandPermissions.Relic)]
public class CommandBuild : ICommand
{
    [CommandDefault]
    public async ValueTask Build(CommandArg arg)
    {
        var player = arg.Target?.Player;
        if (player == null)
        {
            await arg.SendMsg(I18NManager.Translate("Game.Command.Notice.PlayerNotFound"));
            return;
        }

        var manager = player.AvatarManager!;
        var targets = new List<(FormalAvatarInfo Avatar, int PathId)>();
        switch (arg.Args.FirstOrDefault(x => !x.StartsWith('@'))?.ToLowerInvariant())
        {
            case "all":
                foreach (var avatar in manager.GetOwnedAvatars())
                    targets.AddRange(avatar.PathInfos.Keys.Select(pathId => (avatar, pathId)));
                break;
            case "team":
                // Trial and support avatars keep their own relics.
                foreach (var slot in player.LineupManager!.GetCurLineup()?.BaseAvatars ?? [])
                    if (slot is { AssistUid: 0, SpecialAvatarId: 0 } &&
                        manager.GetFormalAvatar(slot.BaseAvatarId) is { } member)
                        targets.Add((member, member.AvatarId));
                break;
            case { } text when int.TryParse(text, out var avatarId):
                if (manager.GetFormalAvatar(avatarId) is not { } single)
                {
                    await arg.SendMsg(I18NManager.Translate("Game.Command.Avatar.AvatarNotFound"));
                    return;
                }

                targets.Add((single, avatarId));
                break;
            default:
                await arg.SendMsg(I18NManager.Translate("Game.Command.Build.Usage"));
                return;
        }

        var (built, incomplete, unknown) = await manager.BuildRelics(targets);
        await arg.SendMsg(I18NManager.Translate("Game.Command.Build.Built", built.ToString()));
        if (incomplete.Count > 0)
            await arg.SendMsg(I18NManager.Translate("Game.Command.Build.Incomplete", string.Join(", ", incomplete)));
        if (unknown.Count > 0)
            await arg.SendMsg(I18NManager.Translate("Game.Command.Build.NoRecommendation", string.Join(", ", unknown)));
    }
}
