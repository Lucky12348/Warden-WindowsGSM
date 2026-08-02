using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace WindowsGSM.GameServer
{
    // Portage natif du plugin communautaire BizakDaTroll/WindowsGSM.Icarus (externe, plus
    // vraiment maintenu) : on assume désormais le maintien nous-mêmes, suivi par git comme
    // les autres jeux supportés nativement.
    class ICARUS : Engine.UnrealEngine
    {
        [DllImport("kernel32.dll", EntryPoint = "WritePrivateProfileString")]
        private static extern bool WritePrivateProfileString(string strSection, string strKeyName, string strValue, string strFilePath);

        private readonly Functions.ServerConfig _serverData;

        public string Error;
        public string Notice;

        public const string FullName = "Icarus Dedicated Server";
        public string StartPath = @"Icarus\Binaries\Win64\IcarusServer-Win64-Shipping.exe";
        public bool AllowsEmbedConsole = true;
        public int PortIncrements = 10;
        // Essai : Icarus documente son QueryPort comme "Steam server queries" (donc A2S), même
        // protocole que ARKSE.cs. Incertain si -NOSTEAM (plus bas dans Start()) bloque la réponse
        // A2S — à valider en F5 : si le nombre de joueurs n'apparaît jamais dans le tableau de bord
        // après quelques secondes de jeu démarré, ça ne fonctionne pas et il faudra revenir à null.
        public dynamic QueryMethod = new Query.A2S();

        public string Port = "17777";
        public string QueryPort = "27015";
        public string Defaultmap = string.Empty;
        public string Maxplayers = "8";
        public string Additional = string.Empty;

        public string AppId = "2089300";
        public bool loginAnonymous = true;

        public ICARUS(Functions.ServerConfig serverData)
        {
            _serverData = serverData;
        }

        public async void CreateServerCFG()
        {
            string configPath = Functions.ServerPath.GetServersServerFiles(_serverData.ServerID, @"Icarus\Saved\Config\WindowsServer\ServerSettings.ini");
            const string icarusCFGURL = "https://raw.githubusercontent.com/RocketWerkz/IcarusDedicatedServer/main/ServerSettings.ini";

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(configPath));
                using (WebClient icarusCFG = new WebClient())
                {
                    await icarusCFG.DownloadFileTaskAsync(icarusCFGURL, configPath);
                }
                WritePrivateProfileString("/Script/Icarus.DedicatedServerSettings", "MaxPlayers", Maxplayers, configPath);
            }
            catch (Exception e)
            {
                Error = "CFG Error " + e.Message;
            }
        }

        public async Task<Process> Start()
        {
            string shipExePath = Functions.ServerPath.GetServersServerFiles(_serverData.ServerID, StartPath);
            if (!File.Exists(shipExePath))
            {
                Error = $"{Path.GetFileName(shipExePath)} not found ({shipExePath})";
                return null;
            }

            string param = $"{_serverData.ServerParam}";
            param += " -NOSTEAM -log";
            param += string.IsNullOrWhiteSpace(_serverData.ServerPort) ? string.Empty : $" -PORT={_serverData.ServerPort}";
            param += string.IsNullOrWhiteSpace(_serverData.ServerQueryPort) ? string.Empty : $" -QueryPort={_serverData.ServerQueryPort}";
            param += string.IsNullOrWhiteSpace(_serverData.ServerName) ? string.Empty : $" -SteamServerName=\"{_serverData.ServerName}\"";

            var p = new Process
            {
                StartInfo =
                {
                    WorkingDirectory = Functions.ServerPath.GetServersServerFiles(_serverData.ServerID),
                    FileName = shipExePath,
                    Arguments = param,
                    WindowStyle = ProcessWindowStyle.Minimized,
                    UseShellExecute = false
                },
                EnableRaisingEvents = true
            };

            if (AllowsEmbedConsole)
            {
                p.StartInfo.CreateNoWindow = true;
                p.StartInfo.RedirectStandardInput = true;
                p.StartInfo.RedirectStandardOutput = true;
                p.StartInfo.RedirectStandardError = true;
                var serverConsole = new Functions.ServerConsole(_serverData.ServerID);
                p.OutputDataReceived += serverConsole.AddOutput;
                p.ErrorDataReceived += serverConsole.AddOutput;
            }

            try
            {
                p.Start();
                if (AllowsEmbedConsole)
                {
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                }
                return p;
            }
            catch (Exception e)
            {
                Error = e.Message;
                return null;
            }
        }

        // Signale l'arrêt (Ctrl+C) et retourne aussitôt : MainWindow.Server_BeginStop sonde déjà
        // p.HasExited pendant 10s avant de forcer l'arrêt (Kill), donc pas besoin d'attendre ici.
        // Le plugin d'origine attendait 20s fixes à chaque fois, même quand le serveur avait déjà
        // quitté après 2 secondes — ralentissait inutilement chaque arrêt/redémarrage/update.
        public async Task Stop(Process p)
        {
            await Task.Run(() =>
            {
                Functions.ServerConsole.SetMainWindow(p.MainWindowHandle);
                Functions.ServerConsole.SendWaitToMainWindow("^c");
            });
        }

        public async Task<Process> Install()
        {
            var steamCMD = new Installer.SteamCMD();
            Process p = await steamCMD.Install(_serverData.ServerID, string.Empty, AppId, true, loginAnonymous);
            Error = steamCMD.Error;
            return p;
        }

        // Contourne un bug connu de SteamCMD/WindowsGSM pour Icarus (cf.
        // BizakDaTroll/WindowsGSM.Icarus#4) : sans ce WaitForExit explicite, l'update se termine
        // alors que steamcmd.exe tourne encore, WindowsGSM le considère à tort comme terminé.
        public async Task<Process> Update(bool validate = false, string custom = null)
        {
            var (p, error) = await Installer.SteamCMD.UpdateEx(_serverData.ServerID, AppId, validate, custom: custom, loginAnonymous: loginAnonymous);
            Error = error;

            if (p != null)
            {
                await Task.Run(() => p.WaitForExit());
            }

            return p;
        }

        public bool IsInstallValid()
        {
            string installPath = Functions.ServerPath.GetServersServerFiles(_serverData.ServerID, StartPath);
            Error = $"Fail to find {installPath}";
            return File.Exists(installPath);
        }

        public bool IsImportValid(string path)
        {
            string importPath = Path.Combine(path, StartPath);
            Error = $"Invalid Path! Fail to find {Path.GetFileName(StartPath)}";
            return File.Exists(importPath);
        }

        public string GetLocalBuild()
        {
            var steamCMD = new Installer.SteamCMD();
            return steamCMD.GetLocalBuild(_serverData.ServerID, AppId);
        }

        public async Task<string> GetRemoteBuild()
        {
            var steamCMD = new Installer.SteamCMD();
            return await steamCMD.GetRemoteBuild(AppId);
        }
    }
}
