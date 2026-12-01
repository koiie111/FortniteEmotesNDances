using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Menu;
using CounterStrikeSharp.API.Core.Translations;
using Microsoft.Extensions.Logging;
using Menu;
using Menu.Enums;
using FortniteEmotes.API;

namespace FortniteEmotes;
public partial class Plugin
{
    public KitsuneMenu Menu { get; private set; } = null!;

    private void Menu_OnLoad()
    {
        Menu = new KitsuneMenu(this);
    }

    private void ShowKitsuneMenu(CCSPlayerController player, bool isDance)
    {
        if (Menu == null)
        {
            Logger.LogError($"Menu object is null. Cannot show fortnite menu to {player.PlayerName}.");
            return;
        }

        string title = isDance ? Localizer.ForPlayer(player, "emote.dancemenutitle") : Localizer.ForPlayer(player, "emote.emotemenutitle");

        List<MenuItem> items = [];
        var emoteMap = new Dictionary<int, string>();
        int i = 0;

        var purchased = GetPurchasedModels(player.SteamID);
        foreach (var emote in Config.EmoteDances)
        {
            if (isDance && emote.IsEmote)
                continue;
            else if (!isDance && !emote.IsEmote)
                continue;

            if (purchased?.Contains(emote.Name) != true)
                continue;

            string label = Localizer.ForPlayer(player, emote.Name);
            items.Add(new MenuItem(MenuItemType.Button, [new MenuValue(label)]));
            emoteMap[i++] = label;
        }

        if (items.Count == 0)
        {
            player.PrintToChat($" {Localizer.ForPlayer(player, "emote.prefix")} No {(isDance ? "dances" : "emotes")} found.");
            return;
        }

        Menu?.ShowScrollableMenu(player, title, items, (buttons, menu, selected) =>
        {
            if (selected == null) return;

            if (buttons == MenuButtons.Select && emoteMap.TryGetValue(menu.Option, out var emoteSelected))
            {
                var emote = GetEmoteByName(emoteSelected, !isDance);

                if (emote == null)
                    return;

                string error = "";
                if (!PlayEmote(player, emote, ref error))
                {
                    if (!string.IsNullOrEmpty(error))
                        player.PrintToChat(error);
                }
            }
        }, false, freezePlayer: true, disableDeveloper: !Config.KitsuneMenuDeveloperDisplay);
    }

    private void ShowChatMenu(CCSPlayerController player, bool isDance)
    {
        string title = isDance ? Localizer.ForPlayer(player, "emote.dancemenutitle") : Localizer.ForPlayer(player, "emote.emotemenutitle");

        var menu = new ChatMenu(title);

        var OnEmoteSelect = (CCSPlayerController player, ChatMenuOption option) =>
        {
            MenuManager.CloseActiveMenu(player);

            string emoteName = option.Text;

            var emote = GetEmoteByName(emoteName, !isDance);

            if (emote == null)
                return;

            string error = "";
            if (!PlayEmote(player, emote, ref error))
            {
                if (!string.IsNullOrEmpty(error))
                    player.PrintToChat(error);
            }
        };

        var purchased = GetPurchasedModels(player.SteamID);
        foreach (var emote in Config.EmoteDances)
        {
            if (isDance && emote.IsEmote)
                continue;
            else if (!isDance && !emote.IsEmote)
                continue;

            if (purchased?.Contains(emote.Name) != true)
                continue;

            string emoteName = $"{Localizer.ForPlayer(player, $"{emote.Name}")}";

            menu.AddMenuOption(emoteName, OnEmoteSelect);
        }

        MenuManager.OpenChatMenu(player, menu);
    }

    private void ShowCenterMenu(CCSPlayerController player, bool isDance)
    {
        string title = isDance ? Localizer.ForPlayer(player, "emote.dancemenutitle") : Localizer.ForPlayer(player, "emote.emotemenutitle");

        var menu = new CenterHtmlMenu(title, this);

        var OnEmoteSelect = (CCSPlayerController player, ChatMenuOption option) =>
        {
            MenuManager.CloseActiveMenu(player);

            string emoteName = option.Text;

            var emote = GetEmoteByName(emoteName, !isDance);

            if (emote == null)
                return;

            string error = "";
            if (!PlayEmote(player, emote, ref error))
            {
                player.PrintToChat(error);
            }
        };

        var purchased = GetPurchasedModels(player.SteamID);
        foreach (var emote in Config.EmoteDances)
        {
            if (isDance && emote.IsEmote)
                continue;
            else if (!isDance && !emote.IsEmote)
                continue;

            if (purchased?.Contains(emote.Name) != true)
                continue;

            string emoteName = $"{Localizer.ForPlayer(player, $"{emote.Name}")}";

            menu.AddMenuOption(emoteName, OnEmoteSelect);
        }

        MenuManager.OpenCenterHtmlMenu(this, player, menu);
    }

    public string GetEmoteTranslation(string name)
    {
        return g_EmoteTransMap.GetValueOrDefault(name, name);
    }

    public Emote? GetEmoteBySelector(CCSPlayerController player, string selector, bool emote)
    {
        if (int.TryParse(selector, out var number))
        {
            if (number < 1)
                return null;

            var purchased = GetPurchasedModels(player.SteamID);
            if (purchased == null)
                return null;

            foreach (var item in Config.EmoteDances)
            {
                if (item.IsEmote == emote && purchased.Contains(item.Name) && --number == 0)
                    return item;
            }

            return null;
        }

        return GetEmoteByName(selector, emote, true);
    }

    public Emote? GetEmoteByName(string name, bool emote, bool partial = false)
    {
        if (partial)
        {
            return CatalogSearch.FindByToken(Config.EmoteDances, name, emote, GetEmoteTranslation);
        }
        return Config.EmoteDances.FirstOrDefault(x => GetEmoteTranslation(x.Name).Equals(name) && x.IsEmote == emote);
    }
}
