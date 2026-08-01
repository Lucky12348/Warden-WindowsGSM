# Contexte du projet — Warden (fork WindowsGSM)

Ce document existe pour qu'un autre modèle IA (ou une autre session) puisse reprendre ce projet sans qu'on ait à tout ré-expliquer. Tiens-le à jour à chaque changement significatif : quand une phase avance, coche-la et documente les décisions/pièges rencontrés.

## Le projet, en une phrase

Fork de [WindowsGSM](https://github.com/WindowsGSM/WindowsGSM) (gestionnaire de serveurs de jeu Windows, WPF/.NET) qu'on migre vers .NET 8 pour y intégrer directement un bot Discord moderne (slash commands, boutons, embeds), afin de remplacer une architecture à deux bots (WindowsGSM + un bot panel Node.js séparé qui relayait des commandes texte via un salon Discord partagé) par une seule application.

## Pourquoi cette migration

- Le bot Discord natif de WindowsGSM (`DiscordBot/Bot.cs` + `Commands.cs`) tourne sur **Discord.Net 2.2.0**, parsing de texte brut (`!wgsm start ...`), pas de slash commands/boutons.
- **Discord.Net a abandonné le support de .NET Framework à partir de la version 3.19** (vérifié via l'API NuGet — dernière version compatible net472 : 3.18.0).
- Plutôt que de figer le projet sur une vieille version de Discord.Net, l'utilisateur a choisi de migrer tout le projet vers **.NET 8 (net8.0-windows)** — socle pérenne, futures updates Discord.Net possibles, et de meilleures perfs (l'utilisateur veut aussi travailler l'optimisation serveur plus tard).
- Contrainte importante : l'utilisateur est **débutant**, teste exclusivement via **F5 (Debug) dans Visual Studio**. Ne jamais lui faire tester un build Release avant validation complète.

## Repo / branches

- Remote GitHub : `Lucky12348/Warden-WindowsGSM` (fork du repo upstream `WindowsGSM/WindowsGSM`).
- `main` = branche par défaut, stable, reflète l'état du fork avant la migration .NET 8 (identique à l'upstream au moment du fork).
- `migrate/net8` = branche de travail active pour toute la migration + le futur bot. **C'est ici que tout se passe.**
- `master` a été supprimée (locale + remote) après renommage vers `main`.
- Deux projets dans la solution : `WindowsGSM` (l'app) et `WindowsGSM-Plugin-Development` (petit outil dev annexe pour tester des plugins localement, sans rapport avec le bot).

## Où on en est — État des phases

### ✅ Phase 0 — Filet de sécurité
Branche `migrate/net8` créée à partir de `main`.

### ✅ Phase 1 — Migration runtime .NET Framework 4.7.2 → net8.0-windows
**Build validé avec le vrai MSBuild de Visual Studio** (pas juste `dotnet build`, qui échoue sur la résolution COM — voir Pièges ci-dessous). 0 erreur.

Fichiers modifiés :
- `WindowsGSM/WindowsGSM.csproj` + `WindowsGSM-Plugin-Development/WindowsGSM-Plugin-Development.csproj` : réécrits en SDK-style, `TargetFramework=net8.0-windows`, `UseWPF`+`UseWindowsForms=true`. Tous les vieux packages de compatibilité BCL (System.Buffers, System.Memory, System.Collections.Immutable, Microsoft.Bcl.AsyncInterfaces, NETStandard.Library, System.Linq.Async, System.Interactive.Async, etc.) supprimés — obsolètes sous net8.
- `packages.config` supprimés des deux projets (remplacés par `<PackageReference>`).
- `Program.cs` : tout le bloc d'extraction runtime (MahApps.Metro.dll, roslyn.zip, Newtonsoft.Json.dll depuis des ressources embarquées) + le handler `AssemblyResolve` **supprimés**. Obsolètes — SDK-style copie nativement les dépendances dans le dossier de sortie.
- `App.config` : sections `<system.codedom>` et `<system.web>` retirées (vestiges Framework). Gardé `<appSettings key="SendKeys" value="SendInput">` (toujours lu par `System.Windows.Forms.SendKeys` sous net8).
- `Functions/JavaHelper.cs` : `UseShellExecute = true` ajouté explicitement sur le `ProcessStartInfo` de l'installeur JRE (le défaut change entre Framework et .NET Core+).
- **LiveCharts → LiveCharts2** (`LiveChartsCore.SkiaSharpView.WPF`) : `MainWindow.xaml` (contrôle `lvc:CartesianChart`) et `MainWindow.xaml.cs` (`Refresh_DashBoard_LiveChart()`) réécrits contre la nouvelle API (`ColumnSeries<int>`, `Axis`, `ObservableCollection<ISeries>`). L'ancien package (0.9.7) est abandonné, aucune build net8.
- **`Functions/PluginManagement.cs` — compilateur de plugins réécrit en Roslyn natif** (`Microsoft.CodeAnalysis.CSharp` + `Basic.Reference.Assemblies.Net80`), remplaçant `CSharpCodeProvider`/`Microsoft.CodeDom.Providers.DotNetCompilerPlatform` (package Framework-only, aucune build net8). **Cette étape a dû être fusionnée dans la Phase 1** (plutôt que faite séparément comme prévu initialement) parce que le code ne compilait pas du tout tant que ce remplacement n'était pas fait — ce n'était pas optionnel.
- COM interop (pare-feu Windows, `WindowsFirewall.cs`) : fonctionne tel quel sous SDK-style, validé par le build complet.

Packages retenus (versions vérifiées compatibles entre elles et avec net8.0-windows via l'API NuGet, pas devinées) :
```
Discord.Net.{Commands,Core,Rest,Webhook,WebSocket}  2.2.0   (upgrade prévu Phase 3)
ControlzEx                                          5.0.2   (contrainte par MahApps.Metro 2.4.11 : [4.4.0, 6.0.0))
MahApps.Metro                                       2.4.11
Microsoft.Xaml.Behaviors.Wpf                        1.1.142
LiveChartsCore.SkiaSharpView.WPF                    2.0.5
SharpZipLib                                         1.4.2
NCrontab.Signed                                     3.4.0
Newtonsoft.Json                                     13.0.4
System.Management                                   10.0.10
Microsoft.CodeAnalysis.CSharp                       4.14.0
Basic.Reference.Assemblies.Net80                    1.8.10
```

Commit : `37403d5` sur `migrate/net8` ("Migrate WindowsGSM to .NET 8 (net8.0-windows)").

### ✅ Phase 3 — Upgrade Discord.Net 2.2.0 → 3.x
**Build validé (vrai MSBuild, 0 erreur) + F5 validé par l'utilisateur** : `!wgsm check` répond correctement. Les autres commandes (`list`/`start`/etc.) n'ont pas encore été testées faute de serveur configuré (0 serveur créé pour l'instant, notamment pas encore de serveur Icarus) — c'est attendu, pas un problème de cette phase.

Changements :
- `WindowsGSM.csproj` : les 5 packages `Discord.Net.*` passés de `2.2.0` à `3.20.1` (dernière stable au moment du check, vérifiée via l'API NuGet — toutes alignées entre elles, chacune avec un `lib/net8.0` officiel).
- `DiscordBot/Bot.cs` : ajout d'un `DiscordSocketConfig` explicite sur `new DiscordSocketClient(...)` avec `GatewayIntents = Guilds | GuildMessages | DirectMessages | MessageContent` — c'était le point d'attention majeur (voir ancien texte de cette section), Discord.Net 3.x n'assume plus des intents par défaut permissifs comme en 2.2.0. Volontairement pas `GatewayIntents.All` : ça aurait exigé d'activer aussi `GuildMembers`/`GuildPresences` (intents privilégiés) côté Developer Portal, inutiles ici.
- `DiscordBot/Commands.cs` : **aucun changement nécessaire**, l'API utilisée (`SocketMessage`, `EmbedBuilder`, `Color`, `SendMessageAsync`, etc.) est restée stable entre 2.x et 3.x.

Commit : pas encore committé (à faire).

### ⏳ Phase 4 — Panels Discord persistants (en cours, le vrai objectif)

**Première tentative (abandonnée) : slash commands.** `/ping`, `/panel <id>` (embed + boutons Start/Stop/Restart/Update/Info/Backup), `/alerts <id>` (toggles), `/list`/`/send`/`/stats` — tout construit sur `Discord.Net.Interactions`. Fonctionnel, mais l'utilisateur a recadré : ça s'éloignait du vrai besoin (usage quotidien par des amis non-devs, pas des commandes à la demande avec ID serveur à taper) et le formatage embed classique restait peu soigné.

**Pivot (plan approuvé) : transférer la logique du bot Node.js de référence** `C:\Users\lucky_FAST\Desktop\bot_discord\wgsmd-panel-bot` — panels **persistants** dans des salons dédiés (boutons/menus, pas de slash commands), mise en forme Components V2 (barre de couleur + texte espacé, que Discord.Net 3.20.1 supporte nativement — vérifié en pratique). Plan détaillé : `C:\Users\lucky_FAST\.claude\plans\dazzling-bubbling-octopus.md`.

Décisions actées avec l'utilisateur pour ce pivot :
- Garder `adminIDs.txt` comme modèle de permission (pas de bascule vers les permissions de salon Discord comme le fait la référence).
- Backups Discord : répliquer la logique **par carte** du bot de référence (manipulation directe des fichiers de sauvegarde Icarus `.json`/`.json.backup*`), pas le système générique de zip déjà existant dans l'app (`GameServer_Backup`/`GameServer_RestoreBackup`, qui reste utilisé tel quel ailleurs dans l'UI).
- 4 salons configurables **par serveur** (comme le webhook Discord existant) : Panel, Backups, Settings, Logs — plus un champ "Dossier des sauvegardes" (chemin Icarus).
- Salon Settings = uniquement les 5 toggles d'alerte (portée volontairement limitée).
- Pas de i18n (tout en français, un seul déploiement pour des amis francophones).
- L'ancien bot texte (`!wgsm`, `Commands.cs`, `Discord.Net.Commands`) **pas retiré** pour l'instant — mis en pause tant que les panels ne sont pas validés.

Sous-étapes du pivot (chacune vérifiée en F5 avant la suivante) :
1. ✅ Retrait des 4 modules slash (`PingModule`/`ServerPanelModule`/`AlertSettingsModule`/`UtilityModule`) et du package `Discord.Net.Interactions`. `Bot.cs` écoute désormais les événements bruts `_client.ButtonExecuted`/`SelectMenuExecuted` (plus besoin de `InteractionService`/enregistrement de commandes — élimine au passage toute la classe de bugs liée à l'enregistrement, ex. le bug de description >100 caractères rencontré puis corrigé pendant la 1ère tentative). `PermissionHelper.cs` déplacé de `DiscordBot/Interactions/` vers `DiscordBot/` (namespace `WindowsGSM.DiscordBot`).
2. ✅ **Validé en F5** — `MessageStyle.cs` (équivalent C# de `ui.js` du bot de référence : `ContainerBuilder` + `WithTextDisplay`/`WithSeparator`/`WithAccentColor`, `ComponentBuilderV2`, flag `MessageFlags.ComponentsV2`) compile et fonctionne du premier coup contre l'API réelle. Nouveaux réglages par serveur (`ServerConfig.cs` + `MainWindow.ServerMetadata`) : `DiscordPanelChannel`/`DiscordBackupsChannel`/`DiscordSettingsChannel`/`DiscordLogsChannel` (IDs de salon) + `DiscordSavesDirectory` (chemin). UI : le flyout existant `MahAppFlyout_DiscordAlert` (bouton "Settings" à côté de "Discord Alert") a gagné une section "Panels Discord" avec un champ + bouton "Modifier" par salon (pattern `ShowInputAsync` déjà utilisé pour le webhook) et un "Parcourir" pour le dossier (pattern `FolderBrowserDialog`). Accesseurs `MainWindow.GetServerDiscordChannels`/`SetServerDiscordChannel`/`GetServerSavesDirectory`/`SetServerSavesDirectory`/`GetAllServerIds`.
3. ✅ **Validé en F5** — Panel Serveur : `DiscordBot/PanelManager.cs` (poste/purge les panels par salon, mirroring `clearChannel` de `panels.js`), `DiscordBot/ServerPanelHandler.cs` (Start/Stop/Restart/Info + Update avec la danse automatique arrêt→update→redémarrage si le serveur tournait, `GameServer_Update` refusant sinon silencieusement — reproduit `handleUpdate` de `buttons.js` mais via des appels typés directs, pas de parsing de texte), `DiscordBot/ExecutionLogger.cs` (poste dans le salon Logs à chaque action). Le panel reste un message statique (pas de repost après chaque clic) : seul un retour éphémère informe du résultat, comme dans la référence.
   - **Retour utilisateur** : voulait un indicateur de chargement visible au clic (pas juste le "..." discret de Discord). Ajouté : chaque clic poste d'abord un message éphémère "⏳ Commande envoyée — ... en cours" (`FollowupAsync`), puis ce **même** message est édité (`ModifyAsync`) avec le résultat final une fois l'action terminée — pas de nouveau message, juste une mise à jour en place.
   - Confirmé par l'utilisateur : panel affiché automatiquement, boutons fonctionnels, salon Logs alimenté correctement.
4. ✅ **Validé en F5** — Panel Settings : `DiscordBot/SettingsPanelHandler.cs`, les 5 toggles d'alerte déjà validés lors de la 1ère tentative (`GetServerAlertSettings`/`SetServerAlertSetting`), réutilisés tels quels. Contrairement au panel Serveur, ce panel se met à jour **en place** (`UpdateAsync`, pas éphémère) après chaque clic — l'état vert/gris des boutons doit être visible par tous ceux qui regardent le salon. Confirmé par l'utilisateur : le bouton change de couleur et le réglage est bien répercuté dans l'onglet Settings de l'app.
5. ✅ **Validé partiellement en F5** — Panel Backups : `DiscordBot/BackupsPanelHandler.cs` + `Functions/IcarusSaveBackups.cs` (port de `backups.js` : liste les cartes/backups par date+taille, restaure en renommant `.json`→`.pre_restore_<horodatage>` puis le backup choisi→`.json`). Flow complet : bouton "Gérer"/"Actualiser" → menu déroulant carte → menu déroulant backup (date+taille) → confirmation → arrêt serveur → restauration fichier → log salon Logs → redémarrage serveur. Détail technique : les boutons confirmer/annuler encodent carte+backup dans le 4e segment du CustomId séparé par `|` (les `:` restent réservés au routage `wgsm:<panel>:<action>:<payload>` dans `Bot.cs`). Confirmé par l'utilisateur : le bouton "Gérer les sauvegardes" répond correctement. **Reste à tester** : le flow complet jusqu'à une vraie restauration — pas possible pour l'instant, le serveur Icarus actuel est un serveur de test sans vrai fichier `.json.backup*` à restaurer.

Fichiers du nouveau système (tous dans `DiscordBot/`, plat, plus de sous-dossier `Interactions/`) : `MessageStyle.cs`, `PermissionHelper.cs`, `PanelManager.cs`, `ServerPanelHandler.cs`, `SettingsPanelHandler.cs`, `BackupsPanelHandler.cs`, `ExecutionLogger.cs` + `Functions/IcarusSaveBackups.cs`.

## Pièges déjà rencontrés (pour ne pas se refaire avoir)

- **`dotnet build` échoue sur ce projet** (`MSB4803: ResolveComReference n'est pas supporté dans la version .NET Core de MSBuild`) à cause de la `<COMReference>` (pare-feu Windows). C'est normal et n'affecte PAS Visual Studio (qui utilise le vrai MSBuild.exe). Pour valider un build depuis un terminal/CLI, utiliser le MSBuild complet, pas `dotnet build` :
  `"C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe" WindowsGSM.csproj -v:q`
- **`Basic.Reference.Assemblies.Net80`** : l'API réelle est `Basic.Reference.Assemblies.Net80.References.All` (une collection), PAS `ReferenceAssemblies.Net80` (exemple trouvé en ligne qui s'est avéré faux pour cette version du package).
- **Ambiguïté LINQ `.Append()`** : Discord.Net 2.2.0 tire `System.Linq.Async`/`System.Interactive.Async` en dépendance transitive, qui injecte `AsyncEnumerable.Append` dans le même namespace `System.Linq` que `Enumerable.Append` — ça casse la résolution d'extension method sur de simples `IEnumerable<T>.Append(...)`. Contournement : construire la liste avec `new List<T>(source) { item1, item2 }` plutôt que des `.Append()` chaînés.
- **MahApps.Metro 2.4.11 ne déclare officiellement que net472/.NETCoreApp3.1** dans son nuspec (pas de groupe net8.0-windows explicite), mais fonctionne très bien en pratique sous net8.0-windows — c'est un cas connu/répandu dans l'écosystème WPF, pas un bug.
- **Ne pas deviner les versions de packages** : à chaque fois qu'un doute existe, interroger l'API NuGet (`https://api.nuget.org/v3/registration5-gz-semver2/<id>/<version>.json` → suivre `catalogEntry` → lire `dependencyGroups`) plutôt que de supposer une version "logique". Ça a évité plusieurs allers-retours inutiles pendant cette migration.

## Plugin Icarus

Le jeu ICARUS n'est **pas** un jeu supporté nativement par WindowsGSM (absent de `GameServer/`). Le support vient d'un plugin communautaire externe : [BizakDaTroll/WindowsGSM.Icarus](https://github.com/BizakDaTroll/WindowsGSM.Icarus), déjà packagé au bon format (dossier `Icarus.cs/` avec `Icarus.cs` + `Icarus.png` + `author.png`). Copié dans `WindowsGSM/bin/Debug/net8.0-windows/plugins/Icarus.cs/` (dossier de build, pas suivi par git — à recopier après un `Clean Solution`). **Décision : ne pas le porter dans `GameServer/` en natif** — il est activement maintenu en amont, autant garder le bénéfice des futurs correctifs via le système de plugin (qu'on vient justement de moderniser en Phase 1/2).

## Comment tester (rappel pour toute IA qui reprend)

1. Utilisateur débutant → toujours guider pas à pas, jamais de build Release avant validation F5 complète.
2. Un bot Discord de **test** est déjà configuré (token séparé de la prod), invité sur un serveur Discord de test, avec **Message Content Intent** activé côté Developer Portal (obligatoire, sinon le bot texte reçoit des messages vides).
3. Configuration du bot dans l'app : onglet Settings de WindowsGSM (pas besoin d'éditer les fichiers `configs/discordbot/*.txt` à la main).
4. F5 dans Visual Studio pour tout tester, breakpoints fonctionnels, pas besoin de compiler un exe.
