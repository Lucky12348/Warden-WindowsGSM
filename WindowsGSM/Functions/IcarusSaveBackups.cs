using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WindowsGSM.Functions
{
    // Port direct de src/backups.js du bot de référence (wgsmd-panel-bot) : manipulation
    // directe des fichiers de sauvegarde Icarus (MAP.json = active, MAP.json.backup* = backups),
    // au lieu du système générique de zip déjà présent ailleurs dans l'app (GameServer_Backup) —
    // permet de restaurer UNE carte précise sans toucher aux autres.
    public static class IcarusSaveBackups
    {
        public class MapSave
        {
            public string MapName;
            public string FileName;
            public string FullPath;
            public DateTime ModifiedAt;
        }

        public class BackupFile
        {
            public bool IsActive;
            public string FileName;
            public string FullPath;
            public DateTime ModifiedAt;
            public long SizeBytes;
        }

        public static List<MapSave> ListMaps(string savesDirectory)
        {
            var maps = new List<MapSave>();
            if (string.IsNullOrWhiteSpace(savesDirectory) || !Directory.Exists(savesDirectory)) { return maps; }

            foreach (string file in Directory.GetFiles(savesDirectory, "*.json"))
            {
                string name = Path.GetFileName(file);
                if (name.Contains(".json.backup")) { continue; }

                var info = new FileInfo(file);
                maps.Add(new MapSave
                {
                    MapName = name.Substring(0, name.Length - ".json".Length),
                    FileName = name,
                    FullPath = file,
                    ModifiedAt = info.LastWriteTime,
                });
            }

            return maps.OrderByDescending(m => m.ModifiedAt).ToList();
        }

        public static List<BackupFile> ListBackupsForMap(string savesDirectory, string mapName)
        {
            var backups = new List<BackupFile>();
            if (string.IsNullOrWhiteSpace(savesDirectory) || !Directory.Exists(savesDirectory)) { return backups; }

            string activeName = $"{mapName}.json";
            string activePath = Path.Combine(savesDirectory, activeName);
            if (File.Exists(activePath))
            {
                var info = new FileInfo(activePath);
                backups.Add(new BackupFile { IsActive = true, FileName = activeName, FullPath = activePath, ModifiedAt = info.LastWriteTime, SizeBytes = info.Length });
            }

            string prefix = $"{mapName}.json.backup";
            foreach (string file in Directory.GetFiles(savesDirectory))
            {
                string name = Path.GetFileName(file);
                if (!name.StartsWith(prefix, StringComparison.Ordinal)) { continue; }

                var info = new FileInfo(file);
                backups.Add(new BackupFile { IsActive = false, FileName = name, FullPath = file, ModifiedAt = info.LastWriteTime, SizeBytes = info.Length });
            }

            return backups.OrderByDescending(b => b.ModifiedAt).ToList();
        }

        // Déplace l'active en `.pre_restore_<horodatage>` (si elle existe) puis active le backup choisi.
        public static (string ActivePath, string PreRestorePath) Restore(string savesDirectory, string mapName, string backupFileName)
        {
            string activePath = Path.Combine(savesDirectory, $"{mapName}.json");
            string backupPath = Path.Combine(savesDirectory, backupFileName);

            if (!File.Exists(backupPath)) { throw new FileNotFoundException("Backup introuvable.", backupPath); }

            string preRestorePath = null;
            if (File.Exists(activePath))
            {
                preRestorePath = $"{activePath}.pre_restore_{DateTime.Now:yyyyMMdd-HHmmss}";
                File.Move(activePath, preRestorePath);
            }

            File.Move(backupPath, activePath);

            return (activePath, preRestorePath);
        }
    }
}
