using Discord;
using Discord.WebSocket;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;

namespace WindowsGSM.DiscordBot
{
    // Panel persistant des 5 toggles d'alerte (Discord Alert général, Crash, Auto-Restart,
    // Auto-Update, Restart Crontab). Réutilise MainWindow.GetServerAlertSettings/SetServerAlertSetting
    // déjà construits et validés lors de la 1ère tentative (slash command /alerts).
    // Contrairement au panel Serveur, ce panel se met à jour en place (UpdateAsync) après
    // chaque clic — l'état des boutons (vert/gris) doit être visible par tous, pas éphémère.
    internal static class SettingsPanelHandler
    {
        public static async Task Handle(DiscordSocketClient client, SocketMessageComponent component, string action, string serverId)
        {
            if (!PermissionHelper.HasPermission(component.User.Id, serverId))
            {
                await component.RespondAsync("Vous n'avez pas la permission d'agir sur ce serveur.", ephemeral: true);
                return;
            }

            if (!ServerExists(serverId))
            {
                await component.RespondAsync($"Le serveur (ID: {serverId}) n'existe plus.", ephemeral: true);
                return;
            }

            bool newValue = ToggleSetting(serverId, action);

            MessageStyle.StyledMessage styled = BuildPanel(serverId);
            await component.UpdateAsync(msg =>
            {
                msg.Components = styled.Components;
                msg.Flags = styled.Flags;
            });

            await ExecutionLogger.Log(client, serverId, component.User.Username, $"Panel settings — {Label(action)}", newValue ? "✅ Activé" : "❌ Désactivé");
        }

        public static MessageStyle.StyledMessage BuildPanel(string serverId)
        {
            var s = GetSettings(serverId);

            var buttons = new List<IMessageComponentBuilder>
            {
                Button("Discord Alert", "discord", s.DiscordAlert, serverId),
                Button("Crash", "crash", s.CrashAlert, serverId),
                Button("Auto-Restart", "autorestart", s.AutoRestartAlert, serverId),
                Button("Auto-Update", "autoupdate", s.AutoUpdateAlert, serverId),
                Button("Restart Crontab", "restartcrontab", s.RestartCrontabAlert, serverId),
            };

            return MessageStyle.Styled(
                "# ⚙️ Réglages des alertes\n\nActive ou désactive les alertes (webhook + message privé) pour ce serveur. Vert = activé.",
                MessageStyle.Colors.Brand,
                new[] { buttons });
        }

        private static ButtonBuilder Button(string label, string type, bool isOn, string serverId)
        {
            return new ButtonBuilder()
                .WithLabel(label)
                .WithCustomId($"wgsm:settings:{type}:{serverId}")
                .WithStyle(isOn ? ButtonStyle.Success : ButtonStyle.Secondary);
        }

        private static string Label(string action) => action switch
        {
            "discord" => "Discord Alert",
            "crash" => "Crash",
            "autorestart" => "Auto-Restart",
            "autoupdate" => "Auto-Update",
            "restartcrontab" => "Restart Crontab",
            _ => action,
        };

        private static bool ToggleSetting(string serverId, string type)
        {
            return Application.Current.Dispatcher.Invoke(() =>
            {
                MainWindow WindowsGSM = (MainWindow)Application.Current.MainWindow;
                var current = WindowsGSM.GetServerAlertSettings(serverId);
                bool newValue = type switch
                {
                    "discord" => !current.DiscordAlert,
                    "crash" => !current.CrashAlert,
                    "autorestart" => !current.AutoRestartAlert,
                    "autoupdate" => !current.AutoUpdateAlert,
                    "restartcrontab" => !current.RestartCrontabAlert,
                    _ => false,
                };
                WindowsGSM.SetServerAlertSetting(serverId, type, newValue);
                return newValue;
            });
        }

        private static (bool DiscordAlert, bool CrashAlert, bool AutoRestartAlert, bool AutoUpdateAlert, bool RestartCrontabAlert) GetSettings(string serverId)
        {
            return Application.Current.Dispatcher.Invoke(() => ((MainWindow)Application.Current.MainWindow).GetServerAlertSettings(serverId));
        }

        private static bool ServerExists(string serverId)
        {
            return Application.Current.Dispatcher.Invoke(() => ((MainWindow)Application.Current.MainWindow).IsServerExist(serverId));
        }
    }
}
