using Discord.WebSocket;
using System;
using System.Threading.Tasks;
using System.Windows;

namespace WindowsGSM.DiscordBot
{
    // Équivalent C# de src/interactions/buttons.js (handleWgsmButton/handleUpdate) du bot de
    // référence : pas de repost du panel après chaque action (le panel reste statique), juste
    // un retour éphémère — même UX que la référence.
    internal static class ServerPanelHandler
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

            await component.DeferAsync(ephemeral: true);

            string pendingText = action switch
            {
                "start" => "⏳ Commande envoyée — démarrage en cours...",
                "stop" => "⏳ Commande envoyée — arrêt en cours...",
                "restart" => "⏳ Commande envoyée — redémarrage en cours...",
                "update" => "⏳ Commande envoyée — mise à jour en cours...",
                "info" => "⏳ Récupération des informations...",
                _ => "⏳ Commande envoyée, traitement en cours...",
            };
            var pending = await component.FollowupAsync(pendingText, ephemeral: true);

            string adminId = component.User.Id.ToString();
            string adminName = component.User.Username;

            string result = action switch
            {
                "start" => await HandleStart(serverId, adminId, adminName),
                "stop" => await HandleStop(serverId, adminId, adminName),
                "restart" => await HandleRestart(serverId, adminId, adminName),
                "update" => await HandleUpdate(serverId, adminId, adminName),
                "info" => HandleInfo(serverId),
                _ => "Action inconnue.",
            };

            await pending.ModifyAsync(msg => msg.Content = result);
            await ExecutionLogger.Log(client, serverId, adminName, $"Panel serveur — {action}", result);
            await PanelManager.RefreshServerPanelStatus(client, serverId);
        }

        private static async Task<string> HandleStart(string serverId, string adminId, string adminName)
        {
            MainWindow.ServerStatus status = GetStatus(serverId);
            if (status == MainWindow.ServerStatus.Stopped)
            {
                bool started = await RunOnUI(w => w.StartServerById(serverId, adminId, adminName));
                return started ? "✅ Serveur démarré." : "❌ Échec du démarrage.";
            }
            if (status == MainWindow.ServerStatus.Started)
            {
                return "ℹ️ Le serveur est déjà démarré.";
            }
            return $"⚠️ Le serveur est actuellement en état **{status}**, impossible de démarrer.";
        }

        private static async Task<string> HandleStop(string serverId, string adminId, string adminName)
        {
            MainWindow.ServerStatus status = GetStatus(serverId);
            if (status == MainWindow.ServerStatus.Started)
            {
                bool stopped = await RunOnUI(w => w.StopServerById(serverId, adminId, adminName));
                return stopped ? "✅ Serveur arrêté." : "❌ Échec de l'arrêt.";
            }
            if (status == MainWindow.ServerStatus.Stopped)
            {
                return "ℹ️ Le serveur est déjà arrêté.";
            }
            return $"⚠️ Le serveur est actuellement en état **{status}**, impossible d'arrêter.";
        }

        private static async Task<string> HandleRestart(string serverId, string adminId, string adminName)
        {
            MainWindow.ServerStatus status = GetStatus(serverId);
            if (status == MainWindow.ServerStatus.Started)
            {
                bool restarted = await RunOnUI(w => w.RestartServerById(serverId, adminId, adminName));
                return restarted ? "✅ Serveur redémarré." : "❌ Échec du redémarrage.";
            }
            return $"⚠️ Le serveur est actuellement en état **{status}**, impossible de redémarrer.";
        }

        // WindowsGSM refuse de mettre à jour un serveur en marche (GameServer_Update no-op si
        // pas Stopped) : on reproduit la danse arrêt → update → redémarrage du bot de référence,
        // mais via des appels directs typés plutôt qu'un parsing de réponse texte.
        private static async Task<string> HandleUpdate(string serverId, string adminId, string adminName)
        {
            MainWindow.ServerStatus status = GetStatus(serverId);

            if (status == MainWindow.ServerStatus.Stopped)
            {
                bool updated = await RunOnUI(w => w.UpdateServerById(serverId, adminId, adminName));
                return updated ? "✅ Mise à jour terminée." : "❌ Échec de la mise à jour.";
            }

            if (status != MainWindow.ServerStatus.Started)
            {
                return $"⚠️ Le serveur est actuellement en état **{status}**, impossible de mettre à jour.";
            }

            bool stopped = await RunOnUI(w => w.StopServerById(serverId, adminId, adminName));
            if (!stopped)
            {
                return "❌ Échec de l'arrêt du serveur avant la mise à jour.";
            }

            bool updatedAfterStop = await RunOnUI(w => w.UpdateServerById(serverId, adminId, adminName));
            if (!updatedAfterStop)
            {
                return "❌ Échec de la mise à jour après l'arrêt du serveur. Le serveur reste arrêté, pense à le redémarrer manuellement.";
            }

            bool restarted = await RunOnUI(w => w.StartServerById(serverId, adminId, adminName));
            return restarted
                ? "✅ Mise à jour terminée, serveur redémarré."
                : "✅ Mise à jour terminée, mais échec du redémarrage automatique — pense à démarrer le serveur manuellement.";
        }

        private static string HandleInfo(string serverId)
        {
            return Application.Current.Dispatcher.Invoke(() =>
            {
                MainWindow WindowsGSM = (MainWindow)Application.Current.MainWindow;
                var info = WindowsGSM.GetServerInfo(serverId);
                string name = WindowsGSM.GetServerName(serverId);
                MainWindow.ServerStatus status = WindowsGSM.GetServerStatus(serverId);

                return $"**{name}** (ID: {serverId})\n**Statut** : {status}\n**Jeu** : {info.Game}\n**Adresse** : {info.IP}:{info.Port}\n**Joueurs max** : {info.Maxplayers}\n**Uptime** : {(string.IsNullOrWhiteSpace(info.Uptime) ? "-" : info.Uptime)}";
            });
        }

        private static bool ServerExists(string serverId)
        {
            return Application.Current.Dispatcher.Invoke(() => ((MainWindow)Application.Current.MainWindow).IsServerExist(serverId));
        }

        private static MainWindow.ServerStatus GetStatus(string serverId)
        {
            return Application.Current.Dispatcher.Invoke(() => ((MainWindow)Application.Current.MainWindow).GetServerStatus(serverId));
        }

        private static async Task<bool> RunOnUI(Func<MainWindow, Task<bool>> action)
        {
            return await Application.Current.Dispatcher.Invoke(async () =>
            {
                MainWindow WindowsGSM = (MainWindow)Application.Current.MainWindow;
                return await action(WindowsGSM);
            });
        }
    }
}
