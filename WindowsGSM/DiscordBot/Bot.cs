using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Discord;
using Discord.Rest;
using Discord.WebSocket;

namespace WindowsGSM.DiscordBot
{
	class Bot
	{
		private DiscordSocketClient _client;
		private string _donorType;
		private SocketTextChannel _dashboardTextChannel;
		private RestUserMessage _dashboardMessage;
		private CancellationTokenSource _cancellationTokenSource;

		public Bot()
		{
			Configs.CreateConfigs();
		}

		public async Task<bool> Start()
		{
			_client = new DiscordSocketClient(new DiscordSocketConfig
			{
				// Discord.Net 3.x exige de déclarer explicitement les intents, dont MessageContent
				// (intent privilégié à activer aussi dans le Developer Portal) pour recevoir le texte des messages.
				GatewayIntents = GatewayIntents.Guilds | GatewayIntents.GuildMessages | GatewayIntents.DirectMessages | GatewayIntents.MessageContent
			});
			_client.Ready += On_Bot_Ready;

			try
			{
				await _client.LoginAsync(TokenType.Bot, Configs.GetBotToken());
				await _client.StartAsync();
			}
			catch
			{
				return false;
			}

			// Listen Commands
			new Commands(_client);

			// Panels persistants (Phase 4) : boutons/menus bruts, pas de slash commands
			_client.ButtonExecuted += On_Button_Executed;
			_client.SelectMenuExecuted += On_SelectMenu_Executed;

			return true;
		}

		// Format des CustomId : "wgsm:<panel>:<action>:<serverId>", ex. "wgsm:panel:start:1".
		private async Task On_Button_Executed(SocketMessageComponent component)
		{
			try
			{
				string[] parts = component.Data.CustomId.Split(':');
				if (parts.Length != 4 || parts[0] != "wgsm") { return; }

				string panel = parts[1];
				string action = parts[2];
				string serverId = parts[3];

				switch (panel)
				{
					case "panel":
						await ServerPanelHandler.Handle(_client, component, action, serverId);
						break;
					case "settings":
						await SettingsPanelHandler.Handle(_client, component, action, serverId);
						break;
					case "backups":
						await BackupsPanelHandler.HandleButton(_client, component, action, serverId);
						break;
				}
			}
			catch (Exception e)
			{
				Log($"Échec de traitement du bouton {component.Data.CustomId} : {e.Message}");
			}
		}

		private async Task On_SelectMenu_Executed(SocketMessageComponent component)
		{
			try
			{
				await BackupsPanelHandler.HandleSelectMenu(_client, component);
			}
			catch (Exception e)
			{
				Log($"Échec de traitement du menu {component.Data.CustomId} : {e.Message}");
			}
		}

		private async Task On_Bot_Ready()
		{
			try
			{
				await PanelManager.SetupAllPanels(_client);
			}
			catch (Exception e)
			{
				Log($"Échec de mise en place des panels Discord : {e.Message}");
			}

			List<Task> tasks = new List<Task>
			{
				StartDiscordPresenceUpdate(),
				StartServerPanelStatusRefresh(),
			};

			_cancellationTokenSource = new CancellationTokenSource();

			await Task.Run(() =>
			{
				try
				{
					Task.WaitAny(tasks.ToArray(), _cancellationTokenSource.Token);
				}
				catch (AggregateException e)
				{
					System.Diagnostics.Debug.WriteLine($"{e.Message}");
				}
			});
		}

		private async Task StartDiscordPresenceUpdate()
		{
			while (_client != null && _client.CurrentUser != null)
			{
				if (Application.Current != null)
				{
					await Application.Current.Dispatcher.Invoke(async () =>
					{
						MainWindow WindowsGSM = (MainWindow)Application.Current.MainWindow;
						int serverCount = WindowsGSM.ServerGrid.Items.Count;
						await _client.SetGameAsync($"{serverCount} game server{(serverCount > 1 ? "s" : string.Empty)}");
					});
				}

				await Task.Delay(900000);
			}
		}

		// Rafraîchit le statut affiché sur le panel Serveur de chaque serveur configuré, pour
		// qu'il reste à jour en direct (crash, action lancée depuis l'app plutôt que Discord, etc.).
		private async Task StartServerPanelStatusRefresh()
		{
			while (_client != null && _client.CurrentUser != null)
			{
				if (Application.Current != null)
				{
					foreach (string serverId in Application.Current.Dispatcher.Invoke(() => ((MainWindow)Application.Current.MainWindow).GetAllServerIds()))
					{
						await PanelManager.RefreshServerPanelStatus(_client, serverId);
					}
				}

				await Task.Delay(10000);
			}
		}


		public void SetDonorType(string donorType)
		{
			_donorType = donorType;
		}

		public async Task Stop()
		{
			if (_client != null)
			{
				try
				{
					_cancellationTokenSource?.Cancel();
				}
				catch (Exception e)
                {
                    System.Diagnostics.Debug.WriteLine($"{e.Message}");
                }

				await _client.StopAsync();

				// Delete the message after the bot stop
				try
				{
					if (_dashboardTextChannel != null)
					{
                        await _dashboardTextChannel.DeleteMessageAsync(_dashboardMessage);
                        _dashboardMessage = null;
                    }
				}
				catch
				{
					// ignore
				}
			}
		}

		// Reposte les panels persistants de ce serveur (appelé quand un salon ou un réglage change,
		// pour refléter le changement immédiatement sans attendre un redémarrage du bot).
		public async void RefreshPanelsForServer(string serverId)
		{
			if (_client == null) { return; }

			try
			{
				await PanelManager.SetupPanelsForServer(_client, serverId);
			}
			catch (Exception e)
			{
				Log($"Échec de rafraîchissement des panels Discord pour le serveur {serverId} : {e.Message}");
			}
		}

		public string GetInviteLink()
		{
			return (_client == null || _client.CurrentUser == null) ? string.Empty : $"https://discordapp.com/api/oauth2/authorize?client_id={_client.CurrentUser.Id}&permissions=67497024&scope=bot";
		}

		// Relais des alertes (crash/auto-restart/auto-update/restart crontab) en DM aux admins autorisés sur ce serveur,
		// en plus du webhook existant (Functions/DiscordWebhook.cs) qui reste géré séparément.
		public async Task NotifyAdmins(string serverId, string serverName, string status, Color color)
		{
			if (_client == null) { return; }

			List<string> adminIds = Configs.GetBotAdminIds();
			Log($"NotifyAdmins: {adminIds.Count} admin(s) configuré(s) dans adminIDs.txt, recherche des destinataires pour le serveur {serverId} ({status}).");

			int sent = 0;
			foreach (string adminId in adminIds)
			{
				List<string> allowedServerIds = Configs.GetServerIdsByAdminId(adminId);
				if (!allowedServerIds.Contains("0") && !allowedServerIds.Contains(serverId))
				{
					Log($"NotifyAdmins: admin {adminId} n'a pas la permission sur le serveur {serverId} (autorisé sur : {string.Join(",", allowedServerIds)}).");
					continue;
				}

				if (!ulong.TryParse(adminId, out ulong userId))
				{
					Log($"NotifyAdmins: ID admin invalide dans adminIDs.txt : \"{adminId}\".");
					continue;
				}

				try
				{
					IUser user = await _client.Rest.GetUserAsync(userId);
					if (user == null)
					{
						Log($"NotifyAdmins: utilisateur Discord introuvable pour l'ID {adminId} (l'ID est-il correct ?).");
						continue;
					}

					var embed = new EmbedBuilder { Title = "Alerte serveur", Color = color };
					embed.AddField("ID", serverId, inline: true);
					embed.AddField("Serveur", string.IsNullOrWhiteSpace(serverName) ? "-" : serverName, inline: true);
					embed.AddField("Statut", status, inline: true);
					embed.WithCurrentTimestamp();

					IDMChannel dmChannel = await user.CreateDMChannelAsync();
					await dmChannel.SendMessageAsync(embed: embed.Build());
					sent++;
					Log($"NotifyAdmins: DM envoyé à {user.Username} ({adminId}).");
				}
				catch (Exception e)
				{
					Log($"NotifyAdmins: échec d'envoi du DM à {adminId} - {e.Message}");
				}
			}

			if (sent == 0)
			{
				Log("NotifyAdmins: aucun DM envoyé au final (voir les lignes ci-dessus pour la raison).");
			}
		}

		private void Log(string message)
		{
			if (Application.Current == null) { return; }

			Application.Current.Dispatcher.Invoke(() =>
			{
				(Application.Current.MainWindow as MainWindow)?.DiscordBotLog(message);
			});
		}
	}
}
