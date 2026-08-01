using Discord.WebSocket;
using System;
using System.Threading.Tasks;
using System.Windows;

namespace WindowsGSM.DiscordBot
{
    // Traçabilité explicitement demandée par l'utilisateur : poste dans le salon Logs
    // du serveur concerné qui a fait quoi, distinct du log local (Bot.Log/DiscordBotLog).
    internal static class ExecutionLogger
    {
        public static async Task Log(DiscordSocketClient client, string serverId, string userName, string action, string result)
        {
            string channelId = Application.Current.Dispatcher.Invoke(() =>
                ((MainWindow)Application.Current.MainWindow).GetServerDiscordChannels(serverId).LogsChannel);

            if (string.IsNullOrWhiteSpace(channelId) || !ulong.TryParse(channelId, out ulong id)) { return; }
            if (!(client.GetChannel(id) is ISocketMessageChannel channel)) { return; }

            var styled = MessageStyle.Styled(
                $"👤 **{userName}** — {action}\n\n{result}",
                MessageStyle.Colors.Neutral);

            try
            {
                await channel.SendMessageAsync(components: styled.Components, flags: styled.Flags);
            }
            catch (Exception e)
            {
                System.Diagnostics.Debug.WriteLine($"ExecutionLogger: {e.Message}");
            }
        }
    }
}
