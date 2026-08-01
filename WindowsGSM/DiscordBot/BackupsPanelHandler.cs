using Discord;
using Discord.WebSocket;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using WindowsGSM.Functions;

namespace WindowsGSM.DiscordBot
{
    // Port C# de src/interactions/buttons.js + selectMenus.js (flow backups) du bot de
    // référence : Gérer → choisir une carte → choisir un backup (date/taille) → confirmer →
    // arrêt du serveur → restauration du fichier → log → redémarrage.
    // Les boutons confirm/cancel encodent l'état supplémentaire (carte/backup) dans le 4e
    // segment du CustomId, séparé par "|" (les ":" du format wgsm:<panel>:<action>:<payload>
    // restent réservés au routage dans Bot.cs).
    internal static class BackupsPanelHandler
    {
        public static async Task HandleButton(DiscordSocketClient client, SocketMessageComponent component, string action, string payload)
        {
            switch (action)
            {
                case "open":
                case "refresh":
                    await HandleOpen(component, payload);
                    break;
                case "confirm":
                    await HandleConfirm(client, component, payload);
                    break;
                case "cancel":
                    await component.UpdateAsync(msg =>
                    {
                        var styled = MessageStyle.Styled("❎ Annulé.", MessageStyle.Colors.Neutral);
                        msg.Components = styled.Components;
                        msg.Flags = styled.Flags;
                    });
                    break;
            }
        }

        public static async Task HandleSelectMenu(DiscordSocketClient client, SocketMessageComponent component)
        {
            string[] parts = component.Data.CustomId.Split(':');
            if (parts.Length != 4 || parts[0] != "wgsm" || parts[1] != "backups") { return; }

            string action = parts[2];
            string payload = parts[3];

            if (action == "mapselect")
            {
                await HandleMapSelect(component, serverId: payload);
            }
            else if (action == "backupselect")
            {
                string[] p = payload.Split('|');
                string serverId = p[0];
                string mapName = Uri.UnescapeDataString(p[1]);
                await HandleBackupSelect(component, serverId, mapName);
            }
        }

        private static async Task HandleOpen(SocketMessageComponent component, string serverId)
        {
            if (!PermissionHelper.HasPermission(component.User.Id, serverId))
            {
                await component.RespondAsync("Vous n'avez pas la permission d'agir sur ce serveur.", ephemeral: true);
                return;
            }

            string savesDirectory = GetSavesDirectory(serverId);
            if (string.IsNullOrWhiteSpace(savesDirectory))
            {
                await component.RespondAsync("⚠️ Le dossier des sauvegardes n'est pas configuré pour ce serveur (onglet Settings de l'app).", ephemeral: true);
                return;
            }

            var maps = IcarusSaveBackups.ListMaps(savesDirectory);
            if (maps.Count == 0)
            {
                await component.RespondAsync("⚠️ Aucune carte trouvée dans le dossier des sauvegardes.", ephemeral: true);
                return;
            }

            var select = new SelectMenuBuilder()
                .WithCustomId($"wgsm:backups:mapselect:{serverId}")
                .WithPlaceholder("Choisir une carte...");

            foreach (var map in maps.Take(25))
            {
                select.AddOption(map.MapName, map.MapName, description: FmtDate(map.ModifiedAt));
            }

            var styled = MessageStyle.Styled(
                "Sélectionne une **carte** pour voir ses backups (avec date).",
                MessageStyle.Colors.Brand,
                new[] { new List<IMessageComponentBuilder> { select } },
                ephemeral: true);

            await component.RespondAsync(components: styled.Components, flags: styled.Flags);
        }

        private static async Task HandleMapSelect(SocketMessageComponent component, string serverId)
        {
            string mapName = component.Data.Values.First();
            string savesDirectory = GetSavesDirectory(serverId);

            var backups = IcarusSaveBackups.ListBackupsForMap(savesDirectory, mapName).Where(b => !b.IsActive).ToList();
            if (backups.Count == 0)
            {
                await component.UpdateAsync(msg =>
                {
                    var styled = MessageStyle.Styled($"⚠️ Aucun backup trouvé pour **{mapName}**.", MessageStyle.Colors.Danger);
                    msg.Components = styled.Components;
                    msg.Flags = styled.Flags;
                });
                return;
            }

            var select = new SelectMenuBuilder()
                .WithCustomId($"wgsm:backups:backupselect:{serverId}|{Uri.EscapeDataString(mapName)}")
                .WithPlaceholder("Choisir un backup à restaurer...");

            foreach (var backup in backups.Take(25))
            {
                select.AddOption(backup.FileName, backup.FileName, description: $"{FmtDate(backup.ModifiedAt)} • {FmtSize(backup.SizeBytes)}");
            }

            await component.UpdateAsync(msg =>
            {
                var styled = MessageStyle.Styled(
                    $"Carte : **{mapName}**\n\nChoisis un **backup** (date + taille).",
                    MessageStyle.Colors.Brand,
                    new[] { new List<IMessageComponentBuilder> { select } });
                msg.Components = styled.Components;
                msg.Flags = styled.Flags;
            });
        }

        private static async Task HandleBackupSelect(SocketMessageComponent component, string serverId, string mapName)
        {
            string backupFileName = component.Data.Values.First();

            var confirmButtons = new List<IMessageComponentBuilder>
            {
                new ButtonBuilder()
                    .WithLabel("Confirmer la restauration")
                    .WithCustomId($"wgsm:backups:confirm:{serverId}|{Uri.EscapeDataString(mapName)}|{Uri.EscapeDataString(backupFileName)}")
                    .WithStyle(ButtonStyle.Danger),
                new ButtonBuilder()
                    .WithLabel("Annuler")
                    .WithCustomId($"wgsm:backups:cancel:{serverId}")
                    .WithStyle(ButtonStyle.Secondary),
            };

            await component.UpdateAsync(msg =>
            {
                var styled = MessageStyle.Styled(
                    $"# ⚠️ Confirmation\n\n🗺️ Carte : **{mapName}**\n💾 Backup choisi : `{backupFileName}`\n\n⏹️ Le serveur va d'abord être **arrêté**, puis l'actuel `{mapName}.json` sera renommé en `.pre_restore_...` avant d'activer ce backup.\n\n▶️ Le serveur sera ensuite **redémarré automatiquement**.",
                    MessageStyle.Colors.Warning,
                    new[] { confirmButtons });
                msg.Components = styled.Components;
                msg.Flags = styled.Flags;
            });
        }

        private static async Task HandleConfirm(DiscordSocketClient client, SocketMessageComponent component, string payload)
        {
            string[] p = payload.Split('|');
            string serverId = p[0];
            string mapName = Uri.UnescapeDataString(p[1]);
            string backupFileName = Uri.UnescapeDataString(p[2]);

            if (!PermissionHelper.HasPermission(component.User.Id, serverId))
            {
                await component.RespondAsync("Vous n'avez pas la permission d'agir sur ce serveur.", ephemeral: true);
                return;
            }

            await component.DeferAsync(ephemeral: true);
            var pending = await component.FollowupAsync("⏹️ Arrêt du serveur avant restauration...", ephemeral: true);

            string adminId = component.User.Id.ToString();
            string adminName = component.User.Username;

            bool stopped = await RunOnUI(w => w.StopServerById(serverId, adminId, adminName));
            if (!stopped)
            {
                await pending.ModifyAsync(msg => msg.Content = "❌ Échec de l'arrêt du serveur, restauration annulée.");
                return;
            }

            string savesDirectory = GetSavesDirectory(serverId);
            string result;
            try
            {
                var (activePath, preRestorePath) = IcarusSaveBackups.Restore(savesDirectory, mapName, backupFileName);
                result = preRestorePath == null
                    ? $"✅ Backup restauré : `{backupFileName}` → `{mapName}.json`"
                    : $"✅ Backup restauré : `{backupFileName}` → `{mapName}.json` (ancienne active conservée : `{System.IO.Path.GetFileName(preRestorePath)}`)";
            }
            catch (Exception e)
            {
                await pending.ModifyAsync(msg => msg.Content = $"❌ Restauration impossible : {e.Message}\n\n👉 Le serveur reste arrêté, pense à le redémarrer manuellement depuis le panel.");
                await ExecutionLogger.Log(client, serverId, adminName, $"Backups — restauration {mapName}", $"❌ Échec : {e.Message}");
                return;
            }

            await pending.ModifyAsync(msg => msg.Content = $"{result}\n\n▶️ Redémarrage du serveur...");

            bool restarted = await RunOnUI(w => w.StartServerById(serverId, adminId, adminName));
            string finalResult = restarted ? $"{result}\n▶️ Serveur redémarré." : $"{result}\n⚠️ Échec du redémarrage automatique — pense à démarrer le serveur manuellement.";

            await pending.ModifyAsync(msg => msg.Content = finalResult);
            await ExecutionLogger.Log(client, serverId, adminName, $"Backups — restauration {mapName}", finalResult);
        }

        private static string FmtDate(DateTime d) => d.ToString("dd/MM/yyyy HH:mm");

        private static string FmtSize(long bytes)
        {
            double kb = bytes / 1024.0;
            if (kb < 1024) { return $"{Math.Round(kb)} Ko"; }
            return $"{(kb / 1024.0):0.0} Mo";
        }

        private static string GetSavesDirectory(string serverId)
        {
            return Application.Current.Dispatcher.Invoke(() => ((MainWindow)Application.Current.MainWindow).GetServerSavesDirectory(serverId));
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
