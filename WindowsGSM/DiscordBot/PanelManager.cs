using Discord;
using Discord.WebSocket;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace WindowsGSM.DiscordBot
{
    // Équivalent C# de src/panels.js du bot de référence : (re)poste les panels persistants
    // d'un serveur dans ses salons configurés, en purgeant chaque salon avant de reposter
    // (mirroring clearChannel dans panels.js).
    internal static class PanelManager
    {
        public static async Task SetupAllPanels(DiscordSocketClient client)
        {
            foreach (string serverId in GetAllServerIds())
            {
                await SetupPanelsForServer(client, serverId);
            }
        }

        public static async Task SetupPanelsForServer(DiscordSocketClient client, string serverId)
        {
            await SetupServerPanel(client, serverId);
            await SetupBackupsPanel(client, serverId);
            await SetupSettingsPanel(client, serverId);
        }

        private static async Task SetupServerPanel(DiscordSocketClient client, string serverId)
        {
            var channels = GetChannels(serverId);
            ISocketMessageChannel channel = GetChannel(client, channels.PanelChannel);
            if (channel == null) { return; }

            await ClearChannel(channel);

            var buttons = new List<IMessageComponentBuilder>
            {
                new ButtonBuilder().WithLabel("Démarrer").WithCustomId($"wgsm:panel:start:{serverId}").WithStyle(ButtonStyle.Success),
                new ButtonBuilder().WithLabel("Arrêter").WithCustomId($"wgsm:panel:stop:{serverId}").WithStyle(ButtonStyle.Danger),
                new ButtonBuilder().WithLabel("Redémarrer").WithCustomId($"wgsm:panel:restart:{serverId}").WithStyle(ButtonStyle.Primary),
                new ButtonBuilder().WithLabel("Mettre à jour").WithCustomId($"wgsm:panel:update:{serverId}").WithStyle(ButtonStyle.Secondary),
                new ButtonBuilder().WithLabel("Infos").WithCustomId($"wgsm:panel:info:{serverId}").WithStyle(ButtonStyle.Secondary),
            };

            var styled = MessageStyle.Styled(
                "# 🎮 Panel serveur\n\nGère le serveur avec les boutons ci-dessous. Le résultat de chaque action s'affiche uniquement pour toi.",
                MessageStyle.Colors.Brand,
                new[] { buttons });

            await channel.SendMessageAsync(components: styled.Components, flags: styled.Flags);
        }

        private static async Task SetupBackupsPanel(DiscordSocketClient client, string serverId)
        {
            var channels = GetChannels(serverId);
            ISocketMessageChannel channel = GetChannel(client, channels.BackupsChannel);
            if (channel == null) { return; }

            await ClearChannel(channel);

            var buttons = new List<IMessageComponentBuilder>
            {
                new ButtonBuilder().WithLabel("Gérer les sauvegardes").WithCustomId($"wgsm:backups:open:{serverId}").WithStyle(ButtonStyle.Primary),
                new ButtonBuilder().WithLabel("Actualiser").WithCustomId($"wgsm:backups:refresh:{serverId}").WithStyle(ButtonStyle.Secondary),
            };

            var styled = MessageStyle.Styled(
                "# 📦 Backups\n\nGère les sauvegardes du serveur avec les boutons ci-dessous.",
                MessageStyle.Colors.Brand,
                new[] { buttons });

            await channel.SendMessageAsync(components: styled.Components, flags: styled.Flags);
        }

        private static async Task SetupSettingsPanel(DiscordSocketClient client, string serverId)
        {
            var channels = GetChannels(serverId);
            ISocketMessageChannel channel = GetChannel(client, channels.SettingsChannel);
            if (channel == null) { return; }

            await ClearChannel(channel);

            MessageStyle.StyledMessage styled = SettingsPanelHandler.BuildPanel(serverId);
            await channel.SendMessageAsync(components: styled.Components, flags: styled.Flags);
        }

        private static async Task ClearChannel(ISocketMessageChannel channel)
        {
            List<IMessage> fetched;
            do
            {
                fetched = (await channel.GetMessagesAsync(100).FlattenAsync()).ToList();
                if (fetched.Count == 0) { break; }

                foreach (IMessage msg in fetched)
                {
                    try { await msg.DeleteAsync(); } catch { /* ignore */ }
                }
            }
            while (fetched.Count >= 2);
        }

        private static ISocketMessageChannel GetChannel(DiscordSocketClient client, string channelId)
        {
            if (string.IsNullOrWhiteSpace(channelId) || !ulong.TryParse(channelId, out ulong id)) { return null; }
            return client.GetChannel(id) as ISocketMessageChannel;
        }

        private static (string PanelChannel, string BackupsChannel, string SettingsChannel, string LogsChannel) GetChannels(string serverId)
        {
            return Application.Current.Dispatcher.Invoke(() => ((MainWindow)Application.Current.MainWindow).GetServerDiscordChannels(serverId));
        }

        private static List<string> GetAllServerIds()
        {
            return Application.Current.Dispatcher.Invoke(() => ((MainWindow)Application.Current.MainWindow).GetAllServerIds());
        }
    }
}
