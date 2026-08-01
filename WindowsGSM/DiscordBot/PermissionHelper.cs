namespace WindowsGSM.DiscordBot
{
    internal static class PermissionHelper
    {
        public static bool HasPermission(ulong userId, string serverId)
        {
            string id = userId.ToString();
            var adminIds = Configs.GetBotAdminIds();
            if (!adminIds.Contains(id)) { return false; }

            var serverIds = Configs.GetServerIdsByAdminId(id);
            return serverIds.Contains("0") || serverIds.Contains(serverId);
        }

        // Réservé aux admins à accès complet ("0" dans adminIDs.txt) : même restriction que "list"/"stats" dans l'ancien bot texte (Commands.cs).
        public static bool HasFullAccess(ulong userId)
        {
            string id = userId.ToString();
            if (!Configs.GetBotAdminIds().Contains(id)) { return false; }

            return Configs.GetServerIdsByAdminId(id).Contains("0");
        }
    }
}
