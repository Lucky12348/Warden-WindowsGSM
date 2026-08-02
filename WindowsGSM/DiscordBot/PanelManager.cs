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
        // Suivi du message du panel Serveur par serveur, pour pouvoir le rafraîchir en place
        // (statut en direct) sans le reposter à chaque fois.
        private static readonly Dictionary<string, (ulong ChannelId, ulong MessageId)> _serverPanelMessages = new Dictionary<string, (ulong, ulong)>();
        private static readonly Dictionary<string, MainWindow.ServerStatus> _lastKnownStatus = new Dictionary<string, MainWindow.ServerStatus>();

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

        // Appelé après chaque action du panel Serveur, et toutes les quelques secondes par la
        // boucle dans Bot.cs, pour que le statut affiché reste à jour sans reposter le message.
        public static async Task RefreshServerPanelStatus(DiscordSocketClient client, string serverId)
        {
            if (!_serverPanelMessages.TryGetValue(serverId, out var tracked)) { return; }

            MainWindow.ServerStatus status = GetStatus(serverId);
            if (_lastKnownStatus.TryGetValue(serverId, out var last) && last == status) { return; }

            try
            {
                if (!(client.GetChannel(tracked.ChannelId) is ISocketMessageChannel channel)) { return; }
                if (!(await channel.GetMessageAsync(tracked.MessageId) is IUserMessage message)) { return; }

                var styled = BuildServerPanelMessage(serverId, status);
                await message.ModifyAsync(msg =>
                {
                    msg.Components = styled.Components;
                    msg.Flags = styled.Flags;
                });

                _lastKnownStatus[serverId] = status;
            }
            catch
            {
                // ignore — sera retenté au prochain cycle
            }
        }

        private static async Task SetupServerPanel(DiscordSocketClient client, string serverId)
        {
            var channels = GetChannels(serverId);
            ISocketMessageChannel channel = GetChannel(client, channels.PanelChannel);
            if (channel == null) { return; }

            await ClearChannel(channel);

            MainWindow.ServerStatus status = GetStatus(serverId);
            var styled = BuildServerPanelMessage(serverId, status);
            var message = await channel.SendMessageAsync(components: styled.Components, flags: styled.Flags);

            _serverPanelMessages[serverId] = (channel.Id, message.Id);
            _lastKnownStatus[serverId] = status;
        }

        private static MessageStyle.StyledMessage BuildServerPanelMessage(string serverId, MainWindow.ServerStatus status)
        {
            var buttons = new List<IMessageComponentBuilder>
            {
                new ButtonBuilder().WithLabel("Démarrer").WithCustomId($"wgsm:panel:start:{serverId}").WithStyle(ButtonStyle.Success),
                new ButtonBuilder().WithLabel("Arrêter").WithCustomId($"wgsm:panel:stop:{serverId}").WithStyle(ButtonStyle.Danger),
                new ButtonBuilder().WithLabel("Redémarrer").WithCustomId($"wgsm:panel:restart:{serverId}").WithStyle(ButtonStyle.Primary),
                new ButtonBuilder().WithLabel("Mettre à jour").WithCustomId($"wgsm:panel:update:{serverId}").WithStyle(ButtonStyle.Secondary),
                new ButtonBuilder().WithLabel("Infos").WithCustomId($"wgsm:panel:info:{serverId}").WithStyle(ButtonStyle.Secondary),
            };

            var (emoji, label) = StatusDisplay(status);

            return MessageStyle.Styled(
                $"# 🎮 Panel serveur\n\n**Statut** : {emoji} {label}",
                StatusColor(status),
                new[] { buttons });
        }

        private static (string Emoji, string Label) StatusDisplay(MainWindow.ServerStatus status) => status switch
        {
            MainWindow.ServerStatus.Started => ("🟢", "En ligne"),
            MainWindow.ServerStatus.Starting => ("🟡", "Démarrage en cours..."),
            MainWindow.ServerStatus.Stopped => ("⚪", "Arrêté"),
            MainWindow.ServerStatus.Stopping => ("🟡", "Arrêt en cours..."),
            MainWindow.ServerStatus.Restarted => ("🟢", "En ligne (redémarré)"),
            MainWindow.ServerStatus.Restarting => ("🟡", "Redémarrage en cours..."),
            MainWindow.ServerStatus.Updated => ("🟢", "En ligne (mis à jour)"),
            MainWindow.ServerStatus.Updating => ("🔄", "Mise à jour en cours..."),
            MainWindow.ServerStatus.Backuped => ("⚪", "Arrêté (sauvegarde terminée)"),
            MainWindow.ServerStatus.Backuping => ("🔄", "Sauvegarde en cours..."),
            MainWindow.ServerStatus.Restored => ("⚪", "Arrêté (backup restauré)"),
            MainWindow.ServerStatus.Restoring => ("🔄", "Restauration en cours..."),
            MainWindow.ServerStatus.Deleting => ("🔴", "Suppression en cours..."),
            _ => ("⚪", status.ToString()),
        };

        private static Color StatusColor(MainWindow.ServerStatus status) => status switch
        {
            MainWindow.ServerStatus.Started => MessageStyle.Colors.Success,
            MainWindow.ServerStatus.Restarted => MessageStyle.Colors.Success,
            MainWindow.ServerStatus.Updated => MessageStyle.Colors.Success,
            MainWindow.ServerStatus.Starting => MessageStyle.Colors.Warning,
            MainWindow.ServerStatus.Stopping => MessageStyle.Colors.Warning,
            MainWindow.ServerStatus.Restarting => MessageStyle.Colors.Warning,
            MainWindow.ServerStatus.Updating => MessageStyle.Colors.Warning,
            MainWindow.ServerStatus.Backuping => MessageStyle.Colors.Warning,
            MainWindow.ServerStatus.Restoring => MessageStyle.Colors.Warning,
            MainWindow.ServerStatus.Deleting => MessageStyle.Colors.Danger,
            _ => MessageStyle.Colors.Neutral,
        };

        private static MainWindow.ServerStatus GetStatus(string serverId)
        {
            return Application.Current.Dispatcher.Invoke(() => ((MainWindow)Application.Current.MainWindow).GetServerStatus(serverId));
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
